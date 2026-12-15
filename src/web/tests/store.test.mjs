import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import test from "node:test";
import { createRequire } from "node:module";
import ts from "typescript";

function harness(terminals = {}) {
  let receive;
  const sent = [];
  const appearances = [];
  const outputs = [];
  const modules = {
    "react": { useSyncExternalStore: (_, snapshot) => snapshot() },
    "./i18n": { setLanguage() {} },
    "./bridge": { onHostMessage: callback => { receive = callback; }, send: message => sent.push(message), command: message => sent.push(message) },
    "./appearance": { applyChrome() {} },
    "./pages": { setPageZoom() {} },
    "./switcher": {},
    "./terminals": {
      applyTerminalAppearance: state => appearances.push(state),
      paneKey: (id, pane) => `${id}:${pane}`,
      writeOutput: (key, data) => outputs.push({ key, data }),
      ...terminals,
    },
  };
  const source = fs.readFileSync(new URL("../src/store.ts", import.meta.url), "utf8");
  const compiled = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS } }).outputText;
  const scope = { exports: {}, require: name => modules[name] };
  vm.runInNewContext(compiled, scope);
  scope.exports.startHostConnection();
  receive({ type: "outputFlow", version: 1 });
  return { store: scope.exports, receive, sent, appearances, outputs };
}

test("quick state without a workspace reaches subscribers and keeps receiving shell output", () => {
  const h = harness();
  const states = [];
  h.store.subscribe(() => states.push(h.store.currentState()));
  assert.equal(h.sent[0].type, "ready");
  const state = {
    quickPage: true, settings: { uiLanguage: "en", terminalFontSize: 22 }, theme: {}, keymap: {},
    windowsBuild: 26100, clipboardPrompt: null,
    quick: { shown: true, pinned: true, running: false, fontSize: null },
  };
  h.receive({ type: "state", state });
  assert.equal(states.at(-1), state);
  assert.equal(h.appearances.at(-1), state);
  for (const shown of [false, true]) {
    const next = { ...state, quick: { ...state.quick, shown, running: true } };
    h.receive({ type: "state", state: next });
    assert.equal(states.at(-1), next);
  }
  h.receive({ type: "output", sessionId: "quick-id", pane: "quick", data: "shell output\r\n" });
  assert.equal(h.outputs[0].key, "quick-id:quick");
  assert.equal(h.outputs[0].data, "shell output\r\n");
});

test("settings state without a workspace and regular window state still publish", () => {
  const h = harness();
  const settings = { settingsPage: true, settings: {}, theme: {} };
  h.receive({ type: "state", state: settings });
  assert.equal(h.store.currentState(), settings);
  const windowState = {
    settings: {}, theme: {}, workspaces: [], selectedSessionId: null,
    zoomedPane: null, dashboard: null,
  };
  h.receive({ type: "state", state: windowState });
  assert.equal(h.store.currentState(), windowState);
});


test("hiding a running scratch ends the real addon search while preserving its buffer and parser", async () => {
  const require = createRequire(import.meta.url);
  const { Terminal } = require("@xterm/xterm");
  const { SearchAddon } = require("@xterm/addon-search");
  const terminal = new Terminal({ allowProposedApi: true });
  const search = new SearchAddon();
  terminal.loadAddon(search);
  const entry = { term: terminal, search, results: { index: 0, count: 1 } };
  const entries = new Map([["session:scratch", entry]]);
  const source = fs.readFileSync(new URL("../src/terminals.ts", import.meta.url), "utf8");
  const ast = ts.createSourceFile("terminals.ts", source, ts.ScriptTarget.Latest, true);
  const clear = ast.statements.find(node => node.name?.text === "clearSearch").getText(ast);
  const scope = { exports: {}, entries };
  vm.runInNewContext(ts.transpileModule(clear, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  }).outputText, scope);
  const h = harness(scope.exports);
  const state = shown => ({
    settings: {}, theme: {}, selectedSessionId: "session", zoomedPane: null, dashboard: null,
    workspaces: [{ sessions: [{ id: "session", scratchShown: shown, scratchRunning: true, hasSplit: false }] }],
  });
  const write = data => new Promise(resolve => terminal.write(data, resolve));
  const settle = () => new Promise(resolve => setTimeout(resolve, 280));
  const options = { decorations: { matchBackground: "#fff", activeMatchBackground: "#fff" } };
  let rescans = 0;
  let visits = 0;
  const previous = search.findPrevious.bind(search);
  search.findPrevious = (...args) => { rescans++; return previous(...args); };
  const find = search._engine._findInLine.bind(search._engine);
  search._engine._findInLine = (...args) => { visits++; return find(...args); };
  try {
    await write("ordinary row\r\n".repeat(256));
    h.receive({ type: "state", state: state(true) });
    h.store.openSearch("session:scratch");
    h.store.setSearchNeedle("absent-token");
    assert.equal(search.findNext("absent-token", options), false);
    await write("visible output\r\n");
    await settle();
    assert.equal(rescans, 1, "positive control: an active search really rescans on output");
    assert.ok(visits > 0);
    h.receive({ type: "state", state: state(false) });
    assert.equal(h.store.useStore().search, null);
    assert.ok(h.sent.some(message => message.command === "searchShown" && message.key === "session:scratch" && message.shown === false));
    const beforeVisits = visits;
    for (let i = 0; i < 3; i++) {
      await write("hidden output\r\n");
      await settle();
    }
    assert.equal(rescans, 1, "no rescans after prune");
    assert.equal(visits, beforeVisits, "no hidden buffer search traversal");
    assert.equal(entry.results.index, -1);
    assert.equal(entry.results.count, 0);
    assert.match(terminal.buffer.active.getLine(0).translateToString(), /ordinary row/);
    assert.match(terminal.buffer.active.getLine(259).translateToString(), /hidden output/);
    let reply = false;
    terminal.parser.registerOscHandler(5522, () => { reply = true; return true; });
    await write("\x1b]5522;still parsing\x07");
    assert.equal(reply, true);
    h.receive({ type: "state", state: state(true) });
    h.store.openSearch("session:scratch");
    assert.equal(h.store.useStore().search.needle, "");
    assert.equal(search.findNext("new-absent-token", options), false);
    await write("new search output\r\n");
    await settle();
    assert.equal(rescans, 2, "search works again after reopening");
    h.store.closeSearch("session");
  } finally {
    terminal.dispose();
  }
});

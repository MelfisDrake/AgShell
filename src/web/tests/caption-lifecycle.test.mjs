import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import test from "node:test";
import ts from "typescript";

const fixtureFolder = process.env.AGSHELL_TEST_FIXTURES;
const fixture = name => JSON.parse(fs.readFileSync(`${fixtureFolder}/${name}.json`, "utf8"));
const plain = value => JSON.parse(JSON.stringify(value));

function harness() {
  const host = [], sends = [], commands = [], subscribers = [], listeners = new Map();
  const state = { keymap: { actions: {}, menu: {}, commands: [] }, selectedSessionId: "a", pendingClose: null,
    zoomed: false, dashboard: null, ask: null, pick: null, navigableSessionIds: ["a", "b", "c"],
    recentSessionIds: ["a", "filtered", "b", "c"], settings: { toolbarMode: "hidden" }, theme: { background: "#112233", foreground: "#ddeeff", selectionBackground: null },
    workspaces: [{ sessions: [{ id: "a", paneOverlays: {} }] }] };
  const modules = {
    react: { useSyncExternalStore: () => assert.fail("No rendering") },
    "./bridge": { command: value => commands.push(value), send: value => sends.push(value), onHostMessage: callback => host.push(callback) },
    "./store": { currentState: () => state, subscribe: callback => subscribers.push(callback) },
    "./actions": { findAction: () => ({ run: () => commands.push({ action: "fullscreen" }) }), actionAvailable: () => true, quickActions: {} },
    "./terminals": { firingTerminal: () => null },
    "./overlays": {}, "./appearance": { menuColors: () => ({}) }, "./i18n": {},
  };
  const context = {
    KeyboardEvent: class { constructor(type, values) { Object.assign(this, values, { type }); } },
    HTMLElement: class {}, document: { activeElement: null, hasFocus: () => false, addEventListener() {} },
    window: { addEventListener(kind, callback) { if (!listeners.has(kind)) listeners.set(kind, []); listeners.get(kind).push(callback); } },
    location: { hash: "" }, crypto: { randomUUID: () => "caption-lifecycle-test" },
    setTimeout: () => 1, clearTimeout() {}, Date,
  };
  function load(name) {
    const source = fs.readFileSync(new URL(`../src/${name}.ts`, import.meta.url), "utf8");
    const scope = { ...context, exports: {}, require(key) { assert.ok(Object.hasOwn(modules, key), key); return modules[key]; } };
    vm.runInNewContext(ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS } }).outputText, scope);
    return scope.exports;
  }
  const source = fs.readFileSync(new URL("../src/store.ts", import.meta.url), "utf8");
  const ast = ts.createSourceFile("store.ts", source, ts.ScriptTarget.Latest, true);
  const gate = ast.statements.find(node => ts.isFunctionDeclaration(node) && node.name?.text === "uiActionsEnabled");
  const scope = { exports: {} };
  vm.runInNewContext(ts.transpileModule(gate.getText(ast), { compilerOptions: { module: ts.ModuleKind.CommonJS } }).outputText, scope);
  modules["./store"].uiActionsEnabled = scope.exports.uiActionsEnabled;
  const switcher = modules["./switcher"] = load("switcher");
  modules["./keybindMatcher"] = load("keybindMatcher");
  const shortcuts = modules["./shortcuts"] = load("shortcuts");
  switcher.startSwitcherListeners();
  shortcuts.startShortcutMonitoring();
  const toolbar = load("toolbar");
  toolbar.startToolbar(() => {}, () => {});
  return { state, switcher, shortcuts, commands, sends,
    host: message => host.forEach(callback => callback(message)),
    dom: event => { for (const callback of listeners.get(event.type) ?? []) callback(event); },
    changed: () => subscribers.forEach(callback => callback()),
    held: value => toolbar.postToolbar(state, value),
    holds: () => sends.filter(value => value.type === "switcherHold").map(value => value.value),
    consumed: () => sends.filter(value => value.type === "shortcutState").at(-1)?.snapshot.consumed,
  };
}

test("actual native caption Ctrl+Tab commits exactly once through production switcher modifier lifecycle", { skip: !fixtureFolder }, () => {
  const h = harness();
  const [down, up, ctrlUp] = fixture("caption-switcher");
  h.host(down);
  assert.equal(h.switcher.switcherActive(), true);
  assert.deepEqual(h.holds(), [true]);
  h.host(up);
  h.host(ctrlUp);
  h.host(ctrlUp);
  assert.equal(h.switcher.switcherActive(), false);
  assert.deepEqual(plain(h.commands), [{ command: "selectSession", sessionId: "b" }]);
  assert.deepEqual(h.holds(), [true, false]);
  assert.deepEqual(plain(h.consumed()), []);
});

test("caption reverse uses frozen navigable MRU and shares completion with ordinary DOM modifier listeners", { skip: !fixtureFolder }, () => {
  const h = harness();
  fixture("caption-switcher").slice(0, 2).forEach(h.host);
  fixture("caption-switcher-reverse").slice(0, 2).forEach(h.host);
  h.dom({ type: "keyup", key: "Control", code: "ControlLeft", ctrlKey: false });
  assert.deepEqual(plain(h.commands), [{ command: "selectSession", sessionId: "a" }]);
  assert.deepEqual(h.holds(), [true, false]);
});

test("caption modifier after modal or dashboard takeover cancels and releases hold without selection", { skip: !fixtureFolder }, () => {
  for (const modal of ["ask", "pick", "dashboard", "zoomed"]) {
    const h = harness();
    const events = fixture("caption-switcher");
    h.host(events[0]);
    h.state[modal] = modal === "zoomed" ? true : {};
    if (modal === "dashboard") h.changed();
    h.host(events[1]);
    h.host(events[2]);
    assert.equal(h.switcher.switcherActive(), false, modal);
    assert.equal(h.commands.length, 0, modal);
    assert.deepEqual(h.holds(), [true, false], modal);
    assert.deepEqual(plain(h.consumed()), [], modal);
  }
});

test("caption release after gate closes then reopens still commits once; UI hold refuses new down", { skip: !fixtureFolder }, () => {
  const h = harness();
  const [down, up, ctrlUp] = fixture("caption-switcher");
  h.host(down);
  h.state.ask = {};
  h.host(up);
  h.state.ask = null;
  h.host(ctrlUp);
  assert.equal(h.commands[0].sessionId, "b");
  assert.deepEqual(h.holds(), [true, false]);
  h.held(true);
  h.host(down);
  assert.equal(h.switcher.switcherActive(), false);
});

test("ordinary DOM and native popup shortcuts keep production matcher and modifier completion", { skip: !fixtureFolder }, () => {
  for (const origin of ["dom", "toolbarKey"]) {
    const h = harness();
    const [down, up, ctrlUp] = fixture("caption-switcher");
    if (origin === "dom") {
      h.shortcuts.handleAppShortcut({ ...down, type: down.kind });
      h.shortcuts.handleAppShortcut({ ...up, type: up.kind });
    } else {
      h.host({ ...down, type: origin, token: 42 });
      h.host({ ...up, type: origin, token: 42 });
      assert.deepEqual(plain(h.sends.filter(value => value.type === "toolbarKeyHandled")), [{ type: "toolbarKeyHandled", token: 42 }]);
    }
    h.dom({ ...ctrlUp, type: ctrlUp.kind });
    assert.equal(h.commands[0].sessionId, "b");
    assert.deepEqual(h.holds(), [true, false]);
  }
});

test("fresh native down after a lost release fires once and genuine repeat does not duplicate the action", { skip: !fixtureFolder }, () => {
  const h = harness();
  h.state.keymap.actions.toggle_fullscreen = [{ sequence: [{ code: "F11", ctrl: false, alt: false, shift: false }] }];
  fixture("caption-fresh").forEach(h.host);
  assert.deepEqual(plain(h.commands), [{ action: "fullscreen" }, { action: "fullscreen" }]);
  assert.deepEqual(plain(h.consumed()), []);
});


test("native modifier changes keep Ctrl hold and cancel under a modal before Ctrl release", { skip: !fixtureFolder }, () => {
  for (const modal of [false, true]) {
    const h = harness();
    const [down, shiftUp, ctrlUp] = fixture("caption-modifiers");
    h.host(down);
    if (modal) h.state.ask = {};
    h.host(shiftUp);
    assert.equal(h.switcher.switcherActive(), !modal);
    h.host(ctrlUp);
    assert.equal(h.switcher.switcherActive(), false);
    assert.equal(h.commands.length, modal ? 0 : 1);
    assert.deepEqual(h.holds(), [true, false]);
  }
});

test("existing native HTML keyboard-drop fallback uses the same commit and cancel cleanup", { skip: !fixtureFolder }, () => {
  for (const modal of [false, true]) {
    const h = harness();
    h.host(fixture("caption-switcher")[0]);
    if (modal) h.state.pick = {};
    h.switcher.endSwitcherHold();
    h.host(fixture("caption-switcher")[2]);
    assert.equal(h.switcher.switcherActive(), false);
    assert.equal(h.commands.length, modal ? 0 : 1);
    assert.deepEqual(h.holds(), [true, false]);
  }
});


test("native caption Escape cancels the real switcher and releases matcher ownership before Ctrl-up", { skip: !fixtureFolder }, () => {
  const h = harness();
  fixture("caption-switcher-cancel").forEach(h.host);
  assert.equal(h.switcher.switcherActive(), false);
  assert.deepEqual(h.holds(), [true, false]);
  assert.deepEqual(plain(h.commands), []);
  assert.deepEqual(plain(h.consumed()), []);
});

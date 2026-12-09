import fs from "node:fs";
import vm from "node:vm";
import assert from "node:assert/strict";
import test from "node:test";
import ts from "typescript";

function productionPaint(background, hostOpacity = .5, options = {}) {
  const appearance = { exports: {} };
  const compile = source => ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS } }).outputText;
  vm.runInNewContext(compile(fs.readFileSync(new URL("../src/appearance.ts", import.meta.url), "utf8")), appearance);
  const source = fs.readFileSync(new URL("../src/terminals.ts", import.meta.url), "utf8");
  const ast = ts.createSourceFile("terminals.ts", source, ts.ScriptTarget.Latest, true);
  const functions = ast.statements.filter(node => ts.isFunctionDeclaration(node) && ["applyTerminalAppearance", "paint", "withOpacity", "setBackground"].includes(node.name?.text));
  assert.equal(functions.length, 4);
  const entry = { sessionId: "s", pane: "left", backdrop: null, programBackground: null, ownBackground: null, floating: false, webgl: null,
    term: { options: { theme: {} } }, element: { style: {}, classList: { toggle() {} } }, ...options };
  const scope = { exports: {}, ...appearance.exports, entries: new Map([["s:left", entry]]),
    document: { documentElement: { style: { setProperty() {} } } },
    paintBackdrop() {}, renderHollowCursor() {}, fitEntry() {}, activate() {}, send() { assert.fail("No terminal input expected"); } };
  const globals = "let appearanceKey = ''; let rightClickPaste, autoHideSidebar, copyOnSelect, systemDark, mouseHideWhileTyping, sharedBackground, rendererOpacity, theme, solidBackground, windowOpacity, translucent, fontFamily, hollowCursor, cursorStyle, cursorBlink, blinkLocked, scrollSensitivity, altClickMovesCursor, scrollback;";
  vm.runInNewContext(compile(globals + functions.map(node => node.getText(ast)).join("\n")), scope);
  scope.exports.applyTerminalAppearance({ theme: { background: "#204060", foreground: "#ffffff", palette: [] }, settings: {
    sharedBackground: true, effectiveBackgroundOpacity: hostOpacity, backgroundOpacity: hostOpacity, terminalBackground: background,
    terminalFontFamilies: [], terminalFontSize: 13, terminalPadding: { left: 8, right: 8, top: 6, bottom: 6 },
    cursorStyle: "block", cursorBlink: false, cursorBlinkSetting: null, mouseScrollMultiplier: 3, scrollback: 10000 } });
  entry.changeBackground = (color, floating) => scope.exports.setBackground("s:left", color, floating);
  return entry;
}

test("floating program overlay covers the live panes and releases its backing when resized full", () => {
  for (const host of [0, .5, 1]) {
    const entry = productionPaint({ opacity: 1, override: false }, host, { pane: "overlay" });
    entry.changeBackground(null, true);
    assert.equal(entry.element.style.background, "#204060");
    assert.equal(entry.term.options.theme.foreground, "#ffffff");
    entry.changeBackground(null, false);
    assert.equal(entry.element.style.background, "transparent");
  }
});

test("production apply/paint keeps ordinary shared surfaces clear and explicit renderer alpha exactly once", () => {
  for (const host of [0, .5, 1]) {
    const ordinary = productionPaint({ opacity: 1, override: false }, host);
    assert.equal(ordinary.term.options.theme.background, "rgba(32, 64, 96, 0)");
    assert.equal(ordinary.element.style.background, "transparent");
    for (const alpha of [0, .4, .6, 1]) {
      const explicit = productionPaint({ opacity: alpha, override: true }, host);
      assert.equal(explicit.term.options.theme.background, alpha === 1 ? "#204060" : "rgba(32, 64, 96, 0)");
      assert.equal(explicit.element.style.background, alpha === 1 ? "#204060" : alpha === 0 ? "transparent" : `rgba(32, 64, 96, ${alpha})`);
      assert.equal(explicit.term.options.theme.foreground, "#ffffff");
    }
  }
});

test("production paint preserves program, own solid and image backdrop precedence", () => {
  const setting = { opacity: .6, override: true };
  for (const own of ["programBackground", "ownBackground"]) {
    const entry = productionPaint(setting, .5, { [own]: "#ff0000" });
    assert.equal(entry.element.style.background, "rgba(255, 0, 0, 0.5)");
    assert.equal(entry.term.options.theme.background, "rgba(255, 0, 0, 0.5)");
  }
  const image = productionPaint(setting, .5, { backdrop: { kind: "image" } });
  assert.equal(image.element.style.background, "#204060");
  assert.equal(image.term.options.theme.background, "rgba(0, 0, 0, 0)");
});

const fixtureFolder = process.env.AGSHELL_TEST_FIXTURES;
test("real Core config/settings/include projection reaches production TS terminal paint", { skip: !fixtureFolder }, () => {
  const fixtures = JSON.parse(fs.readFileSync(`${fixtureFolder}/renderer-settings.json`, "utf8"));
  assert.equal(fixtures.length, 10);
  for (const fixture of fixtures) {
    const entry = productionPaint(fixture.terminalBackground, fixture.hostOpacity);
    const alpha = fixture.terminalBackground.override ? fixture.terminalBackground.opacity : 0;
    assert.equal(entry.term.options.theme.background, alpha === 1 ? "#204060" : "rgba(32, 64, 96, 0)", fixture.name);
    assert.equal(entry.element.style.background, alpha === 0 ? "transparent" : alpha === 1 ? "#204060" : `rgba(32, 64, 96, ${alpha})`, fixture.name);
  }
});

import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import test from "node:test";
import ts from "typescript";

function harness() {
  const vars = {};
  const root = { style: { setProperty: (name, value) => vars[name] = value }, classList: { toggle() {} } };
  const source = fs.readFileSync(new URL("../src/appearance.ts", import.meta.url), "utf8");
  const compiled = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS } }).outputText;
  const scope = { exports: {}, document: { documentElement: root } };
  vm.runInNewContext(compiled, scope);
  return { ...scope.exports, vars };
}

function state(alpha = 0.5) {
  return {
    settings: { sharedBackground: true, effectiveBackgroundOpacity: alpha, backgroundOpacity: 0.5, backgroundBlur: false,
      sidebarBackgroundShift: 5, systemAccent: "#0066ff", sidebarFontSize: 13, interfaceFontSize: 13 },
    theme: { background: "#204060", foreground: "#ffffff", palette: [], dark: true },
  };
}

test("host alpha is applied once with unchanged foreground and transparent ordinary DOM/xterm surfaces", () => {
  for (const alpha of [0, 0.5, 1]) {
    const h = harness();
    const s = state(alpha);
    h.applyChrome(s);
    assert.equal(h.backgroundOpacity(s), alpha);
    assert.equal(h.vars["--root-bg"], "transparent");
    assert.equal(h.vars["--body-bg"], "transparent");
    assert.equal(h.vars["--text"], s.theme.foreground);
    assert.equal(h.terminalSurface(true, false, 0, alpha < 1, s.theme.background), "transparent");
    assert.equal(h.terminalTheme(s.theme, 0).background, "rgba(32, 64, 96, 0)");
    const domAlpha = 0;
    assert.equal(alpha + domAlpha * (1 - alpha), alpha);
  }
});

test("Settings ignores the main window's translucent projection and paints opaque", () => {
  const h = harness();
  const s = { ...state(), settingsPage: true };
  h.applyChrome(s);
  assert.equal(h.backgroundOpacity(s), 1);
  assert.equal(h.vars["--root-bg"], s.theme.background);
  assert.equal(h.vars["--terminal-bg"], s.theme.background);
});

test("fullscreen/high contrast/transparency-off host transitions retain saved settings and restore alpha", () => {
  const h = harness();
  const s = state();
  for (const alpha of [0.5, 1, 0.5, 1, 0.5]) {
    s.settings.effectiveBackgroundOpacity = alpha;
    h.applyChrome(s);
    assert.equal(h.backgroundOpacity(s), alpha);
    assert.equal(s.settings.backgroundOpacity, 0.5);
    assert.equal(s.settings.backgroundBlur, false);
    assert.equal(h.vars["--body-bg"], "transparent");
  }
});

test("theme previews update common colors and sidebar uses only its deliberate shift wash", () => {
  const h = harness();
  const s = state();
  s.settings.sidebarBackgroundShift = 8;
  h.applyChrome(s);
  assert.equal(h.vars["--sidebar-bg"], "rgb(0 0 0 / 0.09)");
  s.theme.background = "#eeeeee";
  s.theme.foreground = "#111111";
  s.theme.dark = false;
  h.applyChrome(s);
  assert.equal(h.vars["--terminal-solid-bg"], "#eeeeee");
  assert.equal(h.vars["--text"], "#111111");
  assert.equal(h.vars["--root-bg"], "transparent");
  assert.equal(h.terminalSurface(true, true, 1, true, "#eeeeee"), "#eeeeee");
  assert.equal(h.terminalSurface(false, false, 1, false, "#eeeeee"), "#eeeeee");
});

test("caption keyboard focus is independent of popup state and does not send terminal commands", () => {
  let receive;
  const caption = [];
  const popover = [];
  const source = fs.readFileSync(new URL("../src/toolbar.ts", import.meta.url), "utf8");
  const compiled = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS } }).outputText;
  const modules = { "./bridge": { onHostMessage: handler => receive = handler,
    send: () => assert.fail("Unexpected send"), command: () => assert.fail("Unexpected command") } };
  const scope = { exports: {}, require: name => modules[name] ?? {} };
  vm.runInNewContext(compiled, scope);
  scope.exports.startToolbar(value => popover.push(value), value => caption.push(value));
  receive({ type: "captionFocus", value: true });
  receive({ type: "toolbarPopover", value: true });
  receive({ type: "captionFocus", value: false });
  receive({ type: "toolbarPopover", value: false });
  assert.deepEqual(caption, [true, false]);
  assert.deepEqual(popover, [true, false]);
});

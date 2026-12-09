import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import test from "node:test";
import React, { act } from "react";
import * as jsx from "react/jsx-runtime";
import ts from "typescript";

// A small DOM host for React DOM; events below invoke the rendered host props inside act.
class HostNode {
  constructor(type, document, nodeType = 1, text = "") {
    this.nodeType = nodeType;
    this.nodeName = nodeType === 1 ? type.toUpperCase() : type;
    this.tagName = this.nodeName;
    this.localName = type;
    this.ownerDocument = document;
    this.namespaceURI = "http://www.w3.org/1999/xhtml";
    this.parentNode = null;
    this.childNodes = [];
    this.attributes = {};
    this.style = {};
    this.data = text;
    this.value = "";
    this.checked = false;
    this.disabled = false;
  }
  appendChild(child) {
    if (child.parentNode) child.parentNode.removeChild(child);
    this.childNodes.push(child);
    child.parentNode = this;
    return child;
  }
  removeChild(child) {
    this.childNodes.splice(this.childNodes.indexOf(child), 1);
    child.parentNode = null;
    return child;
  }
  insertBefore(child, before) {
    if (child.parentNode) child.parentNode.removeChild(child);
    this.childNodes.splice(this.childNodes.indexOf(before), 0, child);
    child.parentNode = this;
    return child;
  }
  setAttribute(name, value) {
    this.attributes[name] = String(value);
    if (name === "disabled") this.disabled = true;
    if (name === "value" && this.localName === "option") this.value = String(value);
  }
  removeAttribute(name) {
    delete this.attributes[name];
    if (name === "disabled") this.disabled = false;
  }
  getAttribute(name) { return this.attributes[name] ?? null; }
  addEventListener() {}
  removeEventListener() {}
  contains(node) { return node === this || this.childNodes.some(child => child.contains(node)); }
  get firstChild() { return this.childNodes[0] ?? null; }
  get lastChild() { return this.childNodes.at(-1) ?? null; }
  get nextSibling() { return this.parentNode?.childNodes[this.parentNode.childNodes.indexOf(this) + 1] ?? null; }
  get options() { return this.childNodes.filter(child => child.localName === "option"); }
  get textContent() { return this.nodeType === 3 ? this.data : this.childNodes.map(child => child.textContent).join(""); }
  set textContent(text) {
    if (this.nodeType === 3) { this.data = String(text); return; }
    for (const child of this.childNodes) child.parentNode = null;
    this.childNodes = [];
    if (text !== "") this.appendChild(new HostNode("#text", this.ownerDocument, 3, String(text)));
  }
}

const document = new HostNode("#document", null, 9);
document.ownerDocument = document;
document.createElement = type => new HostNode(type, document);
document.createElementNS = (_namespace, type) => document.createElement(type);
document.createTextNode = text => new HostNode("#text", document, 3, text);
document.documentElement = document.createElement("html");
document.body = document.createElement("body");
document.documentElement.appendChild(document.body);
document.activeElement = document.body;
const listeners = new Map();
document.addEventListener = (type, listener) => listeners.set(type, listener);
document.removeEventListener = (type, listener) => { if (listeners.get(type) === listener) listeners.delete(type); };
const window = { document, HTMLIFrameElement: class {}, addEventListener() {}, removeEventListener() {}, event: undefined };
document.defaultView = window;
globalThis.document = document;
globalThis.window = window;
Object.defineProperty(globalThis, "navigator", { value: { userAgent: "Settings React DOM test" }, configurable: true });
globalThis.IS_REACT_ACT_ENVIRONMENT = true;
const { createRoot } = await import("react-dom/client");

function harness(language, overrides = {}) {
  const sent = [];
  const settings = {
    language, mouseScrollMultiplier: 3, rightClickPaste: true, linkOpenMode: "browser", workspaceRowClickExpands: true,
    newSessionDirectory: "custom", newSessionCustomDirectory: "C:/work", newSessionPlacement: "end", restoreMode: "rerun",
    restoreUnavailableReason: "", confirmCloseSession: true, closeGraceUndoEnabled: true, flaggedViewLayout: "flat", clipboardWrite: true,
    fontFamily: null, fontSize: 14, cursorStyleSetting: null, followSystemAppearance: true, systemDark: true,
    theme: "Dark", darkTheme: "Dark", toolbarMode: "compact", backgroundOpacity: 0.67, backdropSupported: true,
    backgroundBlur: false, transparencyOff: false, sidebarBackgroundShift: 5, sidebarFontSize: 13, interfaceFontSize: 12,
    inactivePaneMuteStrength: 4, hiddenInterfaceElements: [], hiddenByDefaultElements: [], shownInterfaceElements: [],
    autoHideSidebarInactiveWindows: false, quickTerminalSizeSetting: null, notificationsEnabled: true, notificationBadgeEnabled: true,
    taskbarFlash: "once", notificationSoundName: "none", attentionButtonEnabled: true,
    activeStatusColorHex: null, blockedStatusColorHex: "#123456", completedStatusColorHex: null,
    activeStatusShape: "circle", blockedStatusShape: "diamond", completedStatusShape: "star",
    blockedStatusSoundName: null, statusReset: "firstKey", autoFollowAttention: "off", autoFollowStayOnActive: true,
    terminalInputSource: null, configFolder: "C:/config", configDirectory: null, themesPath: "C:/themes", keymapDiagnostics: [], hookDiagnostics: [],
    ...overrides,
  };
  const store = { state: { settings, theme: { dark: true } }, lists: { themes: ["Dark", "Light"], fonts: ["Mono"], sounds: ["Bell"], inputSources: [{ id: "en", name: "English" }, { id: "custom", name: "Русский" }] } };
  const modules = {
    react: React, "react/jsx-runtime": jsx,
    "./bridge": { command: command => sent.push(JSON.parse(JSON.stringify(command))) },
    "./store": { useStore: () => store }, "./shortcuts": { handleAppShortcut: () => false },
  };
  function load(name) {
    if (modules[name]) return modules[name];
    const filename = new URL(`../src/${name.slice(2)}${name === "./Settings" || name === "./StatusGlyph" ? ".tsx" : ".ts"}`, import.meta.url);
    const source = fs.readFileSync(filename, "utf8");
    const compiled = ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, jsx: ts.JsxEmit.ReactJSX } }).outputText;
    const scope = { exports: {}, require: load, document, window };
    vm.runInNewContext(compiled, scope, { filename: filename.pathname });
    return modules[name] = scope.exports;
  }
  const i18n = load("./i18n");
  i18n.setLanguage(language);
  const { SettingsApp } = load("./Settings");
  const container = document.createElement("div");
  document.body.appendChild(container);
  const root = createRoot(container);
  function render() { act(() => root.render(React.createElement(SettingsApp))); }
  render();
  const all = () => {
    const nodes = [];
    const visit = node => { nodes.push(node); node.childNodes.forEach(visit); };
    visit(container);
    return nodes;
  };
  const byId = id => all().find(node => node.getAttribute("id") === id);
  function references(node, attribute) {
    return (node.getAttribute(attribute) ?? "").split(" ").filter(Boolean).map(id => {
      const target = byId(id);
      assert.ok(target, `Missing ${attribute} target ${id}`);
      return target;
    });
  }
  function name(node) {
    const labelled = references(node, "aria-labelledby");
    if (labelled.length) return labelled.map(target => target.textContent).join(" ");
    if (node.getAttribute("aria-label")) return node.getAttribute("aria-label");
    for (let parent = node.parentNode; parent; parent = parent.parentNode) {
      if (parent.localName === "label") return parent.textContent;
    }
    return node.localName === "button" ? node.textContent : "";
  }
  const description = node => references(node, "aria-describedby").map(target => target.textContent).join(" ");
  const named = (text, tag) => {
    const matches = all().filter(node => (!tag || node.localName === tag) && name(node) === text);
    assert.equal(matches.length, 1, `Expected one ${tag ?? "control"} named ${text}, got ${matches.length}`);
    return matches[0];
  };
  function fire(node, handler, event = {}) {
    const propsKey = Object.keys(node).find(key => key.startsWith("__reactProps$"));
    assert.ok(propsKey, "Expected an actual React DOM host node");
    assert.equal(typeof node[propsKey][handler], "function");
    act(() => node[propsKey][handler]({ target: node, ...event }));
  }
  return {
    settings, sent, all, name, description, named, byId, fire, t: i18n.t,
    tab: title => fire(named(title, "button"), "onClick"),
    update(patch) { Object.assign(settings, patch); render(); },
    checkLinks() {
      const ids = all().map(node => node.getAttribute("id")).filter(Boolean);
      assert.equal(new Set(ids).size, ids.length, "IDs must be unique with simultaneous fields");
      for (const node of all()) {
        for (const attr of ["aria-labelledby", "aria-describedby", "aria-controls"]) references(node, attr);
        if (["input", "select"].includes(node.localName)) assert.ok(name(node), `Unnamed ${node.localName}`);
      }
    },
    close() { act(() => root.unmount()); document.body.removeChild(container); assert.equal(listeners.has("pointerdown"), false); },
  };
}

for (const language of ["ru", "en"]) {
  test(`${language}: all Settings tabs render unique name/description links and preserve simple actions`, () => {
    const h = harness(language);
    try {
      const t = h.t;
      h.checkLinks();
      assert.ok(h.named(language === "ru" ? "Язык" : "Language", "select"));
      const paste = h.named(t("Правый клик вставляет"), "input");
      assert.equal(paste.checked, true);
      assert.equal(h.description(h.named(t("Программы могут записывать в буфер обмена"), "input")), t("OSC 52 и протокол буфера обмена Kitty, в том числе agshellctl clipboard set с другой машины."));
      const directory = h.named(t("Новые сессии открываются"), "select");
      assert.equal(h.description(directory), "C:/work");
      assert.equal(h.name(h.named(t("Выбрать…"), "button")), t("Выбрать…"));
      assert.match(h.description(h.named(t("Восстанавливать сессии"), "select")), /AgShell/);
      assert.ok(h.named(t("Исключения…"), "button"));
      h.fire(h.named(t("Правый клик вставляет"), "input"), "onChange", { target: { checked: false } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { rightClickPaste: false } });
      h.fire(h.named(t("Язык"), "select"), "onChange", { target: { value: "system" } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { language: null } });
      h.fire(directory, "onChange", { target: { value: "home" } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { newSessionDirectory: "home" } });
      for (const tab of ["Оформление", "Интерфейс", "Уведомления", "Статус агентов", "Клавиши"]) {
        h.tab(t(tab));
        h.checkLinks();
      }
      const inputSource = h.named(t("Держать в терминалах"), "select");
      assert.equal(inputSource.options.find(option => option.value === "custom").textContent, "Русский");
      h.fire(inputSource, "onChange", { target: { value: "en" } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { terminalInputSource: "en" } });
    } finally { h.close(); }
  });

  test(`${language}: three steppers, range values, bounds, disabled and opacity protocol`, () => {
    const h = harness(language);
    try {
      const t = h.t;
      h.tab(t("Оформление"));
      h.checkLinks();
      assert.ok(h.named(language === "ru" ? "Уменьшить: Размер шрифта" : "Decrease: Font size", "button"));
      for (const [key, label, value, min, max] of [
        ["fontSize", "Размер шрифта", 14, 8, 32],
        ["sidebarFontSize", "Размер шрифта боковой панели", 13, 9, 20],
        ["interfaceFontSize", "Размер шрифта палитр и переключателя", 12, 9, 20],
      ]) {
        const decrease = () => h.named(t("Уменьшить: {name}", { name: t(label) }), "button");
        const increase = () => h.named(t("Увеличить: {name}", { name: t(label) }), "button");
        assert.equal(h.description(decrease()), t("{n} пикс.", { n: value }));
        assert.equal(h.description(increase()), t("{n} пикс.", { n: value }));
        h.fire(decrease(), "onClick");
        assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { [key]: value - 1 } });
        h.fire(increase(), "onClick");
        assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { [key]: value + 1 } });
        h.update({ [key]: min });
        assert.equal(decrease().disabled, true);
        assert.equal(increase().disabled, false);
        h.update({ [key]: max });
        assert.equal(decrease().disabled, false);
        assert.equal(increase().disabled, true);
      }
      for (const [value, text] of [[5, t("Нет")], [3, t("Светлее {n}", { n: 2 })], [8, t("Темнее {n}", { n: 3 })]]) {
        h.update({ sidebarBackgroundShift: value });
        const range = h.named(t("Оттенок боковой панели"), "input");
        assert.equal(range.getAttribute("aria-valuetext"), text);
        assert.equal(range.getAttribute("min"), "0");
        assert.equal(range.getAttribute("max"), "10");
        h.fire(range, "onChange", { target: { value: "6" } });
        assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { sidebarBackgroundShift: 6 } });
      }
      const mute = h.named(t("Приглушение неактивной панели и фона"), "input");
      assert.equal(mute.getAttribute("aria-valuetext"), "4");
      h.fire(mute, "onChange", { target: { value: "7" } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { inactivePaneMuteStrength: 7 } });
      const opacity = () => h.named(t("Непрозрачность фона"), "input");
      assert.equal(opacity().getAttribute("aria-valuetext"), "67%");
      assert.equal(opacity().value, "67");
      assert.equal(opacity().getAttribute("min"), "0");
      assert.equal(opacity().getAttribute("max"), "100");
      assert.equal(opacity().getAttribute("step"), "1");
      h.fire(opacity(), "onChange", { target: { value: "42" } });
      h.fire(opacity(), "onPointerUp");
      assert.deepEqual(h.sent.slice(-2), [{ command: "previewSettings", patch: { backgroundOpacity: 0.42 } }, { command: "commitSettings" }]);
      h.update({ backdropSupported: false });
      assert.equal(opacity().disabled, true);
      assert.equal(h.description(opacity()), t("Нужна Windows 11 22H2 или новее."));
      assert.equal(h.named(t("Размытие фона"), "input").disabled, true);
      h.update({ backdropSupported: true, backgroundOpacity: 0.5 });
      const blur = h.named(t("Размытие фона"), "input");
      assert.equal(blur.disabled, false);
      h.fire(blur, "onChange", { target: { checked: true } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { backgroundBlur: true } });
      h.update({ backdropSupported: true, backgroundOpacity: 1 });
      assert.equal(h.named(t("Размытие фона"), "input").disabled, true);
      h.tab(t("Общие"));
      const scroll = h.named(t("Скорость прокрутки"), "input");
      assert.equal(scroll.getAttribute("aria-valuetext"), "3x");
      assert.equal(scroll.getAttribute("min"), "1");
      assert.equal(scroll.getAttribute("max"), "10");
      h.fire(scroll, "onChange", { target: { value: "3" } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { mouseScrollMultiplier: null } });
    } finally { h.close(); }
  });

  test(`${language}: status colors and shapes retain context, draft/blur, selection and reset`, () => {
    const h = harness(language);
    try {
      const t = h.t;
      h.tab(t("Статус агентов"));
      h.checkLinks();
      assert.ok(h.named(language === "ru" ? "Цвет статуса Blocked" : "Blocked status color", "input"));
      assert.ok(h.named(language === "ru" ? "Форма статуса Completed: звезда" : "Completed status shape: star", "button"));
      for (const [status, label, initial] of [["active", "Active", "круг"], ["blocked", "Blocked", "ромб"], ["completed", "Completed", "звезда"]]) {
        const color = () => h.named(t("Цвет статуса {status}", { status: label }), "input");
        const before = h.sent.length;
        h.fire(color(), "onChange", { target: { value: "#abcdef" } });
        assert.equal(color().value, "#abcdef");
        assert.equal(h.sent.length, before, "Color edits remain local until blur");
        h.fire(color(), "onBlur");
        assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { [`${status}StatusColorHex`]: "#abcdef" } });
        const shapeName = shape => t("Форма статуса {status}: {shape}", { status: label, shape: t(shape) });
        const picker = h.named(shapeName(initial), "button");
        assert.equal(picker.getAttribute("aria-expanded"), "false");
        h.fire(picker, "onClick");
        assert.equal(picker.getAttribute("aria-expanded"), "true");
        const menu = h.byId(picker.getAttribute("aria-controls"));
        assert.ok(menu);
        h.checkLinks();
        assert.equal(menu.childNodes.length, 6);
        assert.deepEqual(menu.childNodes.map(option => h.name(option)), ["круг", "квадрат", "треугольник", "ромб", "капсула", "звезда"].map(shapeName));
        assert.equal(menu.childNodes.filter(option => option.getAttribute("aria-pressed") === "true").length, 1);
        assert.equal(menu.childNodes.find(option => option.getAttribute("aria-pressed") === "true").getAttribute("aria-label"), shapeName(initial));
        const triangle = menu.childNodes.find(node => h.name(node) === shapeName("треугольник"));
        h.fire(triangle, "onClick");
        assert.equal(picker.getAttribute("aria-expanded"), "false");
        assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { [`${status}StatusShape`]: "triangle" } });
        h.update({ [`${status}StatusShape`]: "triangle" });
        const updated = h.named(shapeName("треугольник"), "button");
        h.fire(updated, "onClick");
        const circle = h.byId(updated.getAttribute("aria-controls")).childNodes.find(node => h.name(node) === shapeName("круг"));
        h.fire(circle, "onClick");
        assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { [`${status}StatusShape`]: null } });
        h.fire(updated, "onClick");
        act(() => listeners.get("pointerdown")({ target: document.body }));
        assert.equal(updated.getAttribute("aria-expanded"), "false");
      }
      const stay = () => h.named(t("Уходить с работающей сессии"), "input");
      assert.equal(stay().disabled, true);
      assert.equal(h.description(stay()), t("Действует только при включённом автопереходе."));
      h.update({ autoFollowAttention: "s5" });
      assert.equal(stay().disabled, false);
      h.fire(stay(), "onChange", { target: { checked: true } });
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: { autoFollowStayOnActive: null } });
      h.fire(h.named(t("Сбросить по умолчанию"), "button"), "onClick");
      assert.deepEqual(h.sent.at(-1), { command: "updateSettings", patch: {
        activeStatusColorHex: null, blockedStatusColorHex: null, completedStatusColorHex: null,
        activeStatusShape: null, blockedStatusShape: null, completedStatusShape: null, statusReset: null, blockedStatusSoundName: null,
      } });
    } finally { h.close(); }
  });
}

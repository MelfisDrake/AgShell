import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import test from "node:test";
import { createRequire } from "node:module";
import ts from "typescript";

const require = createRequire(import.meta.url);
const { Terminal } = require("@xterm/xterm");
const source = fs.readFileSync(new URL("../src/oscTerminators.ts", import.meta.url), "utf8");
const scope = { exports: {} };
vm.runInNewContext(ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText, scope);
const { OscTerminators } = scope.exports;
const osc = "\x1b]";
const st = "\x1b\\";

async function compare(chunks, expected) {
  const terminal = new Terminal({ allowProposedApi: true });
  const scanner = new OscTerminators(5522);
  const received = [];
  terminal.parser.registerOscHandler(5522, data => {
    received.push({ data, bel: scanner.take() });
    return true;
  });
  try {
    // Scan ahead of the asynchronous parser, exactly as writeOutput does.
    for (const chunk of chunks) {
      scanner.scan(chunk);
      terminal.write(chunk);
    }
    await new Promise(resolve => terminal.write("", resolve));
    assert.deepEqual(received, expected);
    assert.equal(scanner.queue.length, 0, "all markers consumed after the real parser drains");
    assert.equal(terminal._core._writeBuffer._pendingData, 0);
  } finally {
    terminal.dispose();
  }
}

const cases = [
  [`${osc}0\ufeff5522;a\ufeffb\x07`, [{ data: "ab", bel: true }]],
  [`${osc}5522;\ud800\ufeff\x07`, [{ data: "\ud800\ufeff", bel: true }]],
  [`${osc}5522;a\x07${osc}5522;b${st}`, [{ data: "a", bel: true }, { data: "b", bel: false }]],
  [`${osc}05522;a\x07\x9d0005522;b\x9c`, [{ data: "a", bel: true }, { data: "b", bel: false }]],
  [`${osc}5522;abandoned\x9d0;title\x07${osc}5522;ok${st}`, [{ data: "ok", bel: false }]],
  [`${osc}5522;abandoned\x9d05522;ok\x07`, [{ data: "ok", bel: true }]],
  [`${osc}5522\x07${osc}0005522${st}`, [{ data: "", bel: true }, { data: "", bel: false }]],
  [`${osc}55x22;bad\x07${osc}5522;yes\x07`, [{ data: "yes", bel: true }]],
  [`\x1b\x00\x7f]5522;a\x07\x1b ]5522;ignored\x07`, [{ data: "a", bel: true }]],
  [`${osc}55\x00\x7f22;invalid\x07${osc}55\x0122;a\x02b\x07`, [{ data: "ab", bel: true }]],
  [`${osc}5522;one\x1b]5522;two\x07`, [{ data: "one", bel: false }, { data: "two", bel: true }]],
];

for (let index = 0; index < cases.length; index++) {
  test(`OSC differential case ${index}: whole, every split, single code units`, async () => {
    const [data, expected] = cases[index];
    await compare([data], expected);
    for (let split = 1; split < data.length; split++) {
      await compare([data.slice(0, split), data.slice(split)], expected);
    }
    await compare(data.split(""), expected);
  });
}

test("all C1 interruptions and CAN/SUB agree with xterm, without orphan markers", async () => {
  for (const control of [0x18, 0x1a, ...Array.from({ length: 32 }, (_, i) => 0x80 + i)]) {
    if (control === 0x9c || control === 0x9d) continue;
    await compare([`${osc}5522;abandoned${String.fromCharCode(control)}0;title\x07${osc}5522;ok${st}`],
      [{ data: "ok", bel: false }]);
  }
});

test("repeated C1 restarts leave no retained queue and preserve the next ST reply", async () => {
  const abandoned = `${osc}5522;abandoned\x9d0;title\x07`;
  await compare([abandoned.repeat(1110), `${osc}5522;next${st}`], [{ data: "next", bel: false }]);
});

test("payload limit, astral text and overflowed identifiers agree with xterm", async () => {
  const limit = "a".repeat(10_000_000);
  await compare([`${osc}5522;${limit}\x07${osc}5522;${limit}x\x07${osc}5522;next${st}`],
    [{ data: limit, bel: true }, { data: "next", bel: false }]);
  await compare([`${osc}${"9".repeat(400)};ignored\x07${osc}0005522;🙂`, `\x07`], [{ data: "🙂", bel: true }]);
});

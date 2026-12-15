import assert from "node:assert/strict";
import fs from "node:fs";
import vm from "node:vm";
import test from "node:test";
import { createRequire } from "node:module";
import { createHash } from "node:crypto";
import ts from "typescript";

const require = createRequire(import.meta.url);
const { Terminal } = require("@xterm/xterm");
const source = fs.readFileSync(new URL("../src/outputFlow.ts", import.meta.url), "utf8");
const scope = { exports: {} };
vm.runInNewContext(ts.transpileModule(source, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText, scope);
const { OutputConsumer } = scope.exports;
const id = n => n.toString(16).padStart(32, "0");
const write = (term, data) => new Promise(resolve => term.write(data, resolve));
const state = term => ({ x: term.buffer.active.cursorX, y: term.buffer.active.cursorY, base: term.buffer.active.baseY, type: term.buffer.active.type, lines: Array.from({ length: term.buffer.active.length }, (_, i) => term.buffer.active.getLine(i).translateToString(true)) });

function gate() {
  const timeout = global.setTimeout;
  const scheduled = [];
  global.setTimeout = (fn, ms, ...args) => { scheduled.push(() => timeout(fn, ms, ...args)); return 0; };
  let released = false;
  return {
    wait: ms => new Promise(resolve => timeout(resolve, ms)),
    release() { if (released) return; released = true; global.setTimeout = timeout; for (const run of scheduled) run(); },
  };
}

test("real xterm consumption controls a sustained finite stream without accumulating the full burst", async () => {
  const term = new Terminal({ cols: 80, rows: 24, scrollback: 300 });
  const oracle = new Terminal({ cols: 80, rows: 24, scrollback: 300 });
  const chunk = "\x1b[32mПривет😀\x1b[0m\r\n" + "x".repeat(4096);
  const count = 256;
  const scheduler = gate();
  let submitted = 0, callbacks = 0, peakFrames = 0, peakChars = 0;
  const forwarded = [];
  let finish;
  const finished = new Promise(resolve => { finish = resolve; });
  const consumer = new OutputConsumer(term, (streamId, sequence) => {
    assert.equal(streamId, id(1));
    assert.equal(sequence, String(++callbacks));
    offer();
    if (callbacks === count) finish();
  });
  function offer() {
    while (submitted < count && submitted - callbacks < 16) {
      const sequence = String(++submitted);
      forwarded.push(chunk);
      consumer.write(chunk, id(1), sequence);
      peakFrames = Math.max(peakFrames, consumer.pendingFrames);
      peakChars = Math.max(peakChars, consumer.pendingChars);
    }
  }
  try {
    offer();
    const samples = [];
    for (let epoch = 0; epoch < 4; epoch++) {
      await scheduler.wait(50);
      samples.push({ submitted, callbacks, consumerFrames: consumer.pendingFrames, parserPendingChars: term._core._writeBuffer._pendingData });
      assert.equal(submitted, 16);
      assert.equal(callbacks, 0);
      assert.equal(term._core._writeBuffer._pendingData, 16 * chunk.length);
    }
    scheduler.release();
    await finished;
    await Promise.all([write(term, ""), write(oracle, chunk.repeat(count))]);
    assert.equal(callbacks, count);
    assert.equal(consumer.pendingChars, 0);
    assert.equal(consumer.pendingFrames, 0);
    assert.equal(term._core._writeBuffer._pendingData, 0);
    assert.deepEqual(state(term), state(oracle));
    const expectedHash = createHash("sha256").update(chunk.repeat(count)).digest("hex");
    assert.equal(createHash("sha256").update(forwarded.join("")).digest("hex"), expectedHash);
    console.log(JSON.stringify({ boundary: "production OutputConsumer with real xterm 6 parser; no WebView IPC", count, chunkUtf16Chars: chunk.length, totalUtf16Chars: count * chunk.length, samples, peakFrames, peakUtf16PayloadBytes: 2 * peakChars, finalFrames: consumer.pendingFrames, finalParserChars: term._core._writeBuffer._pendingData, callbacks, stateEqual: true, sha256: expectedHash }));
  } finally { scheduler.release(); consumer.close(); term.dispose(); oracle.dispose(); }
});

test("repeated generations cannot create unlimited parser work and canceled callbacks do not acknowledge the new stream", async () => {
  const term = new Terminal({ cols: 80, rows: 24, scrollback: 300 });
  const oracle = new Terminal({ cols: 80, rows: 24, scrollback: 300 });
  const scheduler = gate();
  const acks = [];
  const consumer = new OutputConsumer(term, (streamId, sequence) => acks.push({ streamId, sequence }));
  const chunk = "\x1b[36m😀строка\x1b[0m\r\n";
  let peakFrames = 0;
  try {
    for (let generation = 1; generation <= 100; generation++) {
      consumer.reset();
      for (let sequence = 1; sequence <= 16; sequence++) consumer.write(chunk, id(generation), String(sequence));
      peakFrames = Math.max(peakFrames, consumer.pendingFrames);
      assert.ok(consumer.pendingFrames <= 32);
      assert.equal(term._core._writeBuffer._pendingData, 16 * chunk.length);
    }
    assert.equal(acks.length, 0);
    scheduler.release();
    await write(term, "");
    await write(term, "");
    await write(oracle, chunk.repeat(32));
    assert.equal(acks.length, 16);
    assert.ok(acks.every(ack => ack.streamId === id(100)));
    assert.deepEqual(acks.map(ack => ack.sequence), Array.from({ length: 16 }, (_, i) => String(i + 1)));
    assert.equal(consumer.pendingFrames, 0);
    assert.deepEqual(state(term), state(oracle));
    console.log(JSON.stringify({ boundary: "real parser reset accounting", generations: 100, peakFrames, finalFrames: consumer.pendingFrames, acknowledgements: acks.length, staleAcknowledgements: 0, stateEqual: true }));
  } finally { scheduler.release(); consumer.close(); term.dispose(); oracle.dispose(); }
});

test("invalid frames and closing a stalled consumer cannot grant output credit", async () => {
  const term = new Terminal();
  const scheduler = gate();
  let acknowledgements = 0;
  const consumer = new OutputConsumer(term, () => acknowledgements++);
  try {
    consumer.write("\x1b[31mUnicode😀\x1b[0m", id(1), "1");
    assert.throws(() => consumer.write("x", id(1), "1"), /credit/);
    assert.throws(() => consumer.write("x", id(1), "3"), /credit/);
    assert.throws(() => consumer.write("x".repeat(16385), id(1), "2"), /Invalid/);
    assert.throws(() => consumer.write("x", id(1), "01"), /Invalid/);
    consumer.close();
    scheduler.release();
    await write(term, "");
    assert.equal(acknowledgements, 0);
    assert.equal(consumer.pendingFrames, 0);
  } finally { scheduler.release(); term.dispose(); }
});

test("the production pane exchange keeps consumption attached to the same terminal", async () => {
  const ast = ts.createSourceFile("terminals.ts", fs.readFileSync(new URL("../src/terminals.ts", import.meta.url), "utf8"), ts.ScriptTarget.Latest, true);
  const functions = ["writeOutput", "exchange"].map(name => ast.statements.find(node => node.name?.text === name).getText(ast)).join("\n");
  const first = new Terminal(), second = new Terminal();
  const acknowledgements = [];
  const consumer = new OutputConsumer(first, (streamId, sequence) => acknowledgements.push({ streamId, sequence }));
  const entries = new Map([["session:left", { pane: "left", term: first, output: consumer, kittyClipboardEnds: { scan() {} } }], ["session:right", { pane: "right", term: second, output: new OutputConsumer(second, () => {}), kittyClipboardEnds: { scan() {} } }]]);
  const context = { exports: {}, entries, pendingOutput: new Map(), paneKey: (session, pane) => `${session}:${pane}` };
  vm.runInNewContext(ts.transpileModule(functions + ";exports.exchange=exchange;", { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText, context);
  try {
    context.exports.writeOutput("session:left", "before😀", id(7), "1");
    context.exports.exchange("session", "left", "right");
    context.exports.writeOutput("session:right", "after", id(7), "2");
    await write(first, "");
    assert.equal(first.buffer.active.getLine(0).translateToString(true), "before😀after");
    assert.equal(second.buffer.active.getLine(0).translateToString(true), "");
    assert.deepEqual(acknowledgements, [{ streamId: id(7), sequence: "1" }, { streamId: id(7), sequence: "2" }]);
  } finally { consumer.close(); first.dispose(); second.dispose(); }
});


test("reset before terminal attachment replaces canceled frames without blocking the new generation", async () => {
  const ast = ts.createSourceFile("terminals.ts", fs.readFileSync(new URL("../src/terminals.ts", import.meta.url), "utf8"), ts.ScriptTarget.Latest, true);
  const functions = ["writeOutput", "drainPendingOutput"].map(name => ast.statements.find(node => node.name?.text === name).getText(ast)).join("\n");
  const term = new Terminal();
  const acknowledgements = [];
  const consumer = new OutputConsumer(term, (streamId, sequence) => acknowledgements.push({ streamId, sequence }));
  const entries = new Map(), pendingOutput = new Map();
  const context = { exports: {}, entries, pendingOutput };
  vm.runInNewContext(ts.transpileModule(functions + ";exports.drain=drainPendingOutput;", { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText, context);
  try {
    context.exports.writeOutput("pane", "notice:");
    for (let generation = 1; generation <= 100; generation++) {
      for (let sequence = 1; sequence <= 16; sequence++) context.exports.writeOutput("pane", "😀x", id(generation), String(sequence));
      assert.equal(pendingOutput.get("pane").length, 17);
    }
    entries.set("pane", { term, output: consumer, kittyClipboardEnds: { scan() {} } });
    context.exports.drain("pane");
    await write(term, "");
    assert.equal(pendingOutput.size, 0);
    assert.equal(acknowledgements.length, 16);
    assert.ok(acknowledgements.every(ack => ack.streamId === id(100)));
    assert.equal(term.buffer.active.getLine(0).translateToString(true), "notice:" + "😀x".repeat(16));
    assert.equal(consumer.pendingFrames, 0);
  } finally { consumer.close(); term.dispose(); }
});

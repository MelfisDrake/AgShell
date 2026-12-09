/**
 * Ghostty answers an OSC request with the terminator the request came with, BEL or ST, and xterm.js does not tell its
 * handlers which one it was. This reads the output before xterm.js does and queues, in order, the terminators of the
 * requests of one OSC number, so its handler can take the one its own request ended with.
 */
export class OscTerminators {
  /** xterm.js's OSC payload limit: a longer request never reaches the handler, so it leaves nothing in the queue. */
  private static readonly payloadLimit = 10_000_000;

  private readonly ident: number;
  private readonly queue: boolean[] = [];
  private state: "ground" | "escape" | "ident" | "body" = "ground";
  private number = -1;
  private matches = false;
  private length = 0;
  private highSurrogate = false;

  constructor(ident: number) {
    this.ident = ident;
  }

  /** Reads one chunk of output, in the order xterm.js gets them. */
  scan(data: string): void {
    for (let i = 0; i < data.length; i++) {
      const code = data.charCodeAt(i);
      const second = this.highSurrogate;
      this.highSurrogate = !second && code >= 0xd800 && code <= 0xdbff;
      if (code === 0xfeff && !second) continue;
      if (this.state === "ident" || this.state === "body") {
        this.step(code);
      } else if (code === 0x9d) {
        this.begin();
      } else if (code === 0x1b) {
        this.state = "escape";
      } else if (code === 0x18 || code === 0x1a || (code >= 0x80 && code <= 0x9f)) {
        this.state = "ground";
      } else if (this.state === "escape" && code === 0x5d) {
        this.begin();
      } else if (code >= 0x20 && code !== 0x7f) {
        this.state = "ground";
      }
    }
  }

  /** Whether the oldest request not yet taken ended with BEL; false (ST) when none is queued. */
  take(): boolean {
    return this.queue.shift() ?? false;
  }

  private begin(): void {
    this.state = "ident";
    this.number = -1;
    this.matches = false;
    this.length = 0;
  }

  private step(code: number): void {
    if (code === 0x07) {
      this.end(true);
    } else if (code === 0x9c) {
      this.end(false);
    } else if (code === 0x1b) {
      // ESC ends the string as xterm.js ends it; the backslash of ST, if it follows, is read as an escape.
      this.end(false);
      this.state = "escape";
    } else if (code === 0x9d) {
      this.begin();
    } else if (code === 0x18 || code === 0x1a || (code >= 0x80 && code <= 0x9f)) {
      this.state = "ground";
    } else if (code < 0x20) {
      // C0 controls inside the string are ignored, as xterm.js ignores them.
    } else if (this.state === "ident") {
      if (code >= 0x30 && code <= 0x39) {
        this.number = Math.max(0, this.number) * 10 + code - 0x30;
      } else {
        this.matches = code === 0x3b && this.number === this.ident;
        if (code !== 0x3b) this.number = NaN;
        this.state = "body";
      }
    } else {
      this.length++;
    }
  }

  private end(bel: boolean): void {
    if ((this.state === "body" ? this.matches : this.number === this.ident) && this.length <= OscTerminators.payloadLimit) {
      this.queue.push(bel);
    }

    this.state = "ground";
  }
}

export interface OutputWriter {
  write(data: string, callback: () => void): void;
}

interface Packet { data: string; streamId: string; sequence: string; generation: number }

export class OutputConsumer {
  private streamId: string | null = null;
  private next = 1n;
  private generation = 0;
  private closed = false;
  private queue: Packet[] = [];
  private inFlight = 0;
  private inFlightChars = 0;
  private remaining = 0;
  private remainingChars = 0;

  constructor(private readonly writer: OutputWriter, private readonly consumed: (streamId: string, sequence: string) => void) {}

  get pendingFrames(): number { return this.queue.length + this.inFlight; }
  get pendingChars(): number { return this.queue.reduce((sum, packet) => sum + packet.data.length, this.inFlightChars); }

  write(data: string, streamId: string, sequence: string): void {
    if (this.closed) return;
    if (!/^[0-9a-f]{32}$/.test(streamId) || !/^[1-9][0-9]{0,18}$/.test(sequence) || BigInt(sequence) > 9223372036854775807n || data.length > 16384) {
      throw new Error("Invalid terminal output frame");
    }
    if (streamId !== this.streamId) {
      if (sequence !== "1") throw new Error("Invalid terminal output generation");
      this.reset();
      this.streamId = streamId;
    }
    if (BigInt(sequence) !== this.next || this.remaining >= 16 || this.remainingChars + data.length > 262144) {
      throw new Error("Terminal output credit exceeded");
    }
    this.next++;
    this.remaining++;
    this.remainingChars += data.length;
    this.queue.push({ data, streamId, sequence, generation: this.generation });
    this.pump();
  }

  reset(): void {
    this.generation++;
    this.streamId = null;
    this.next = 1n;
    this.remaining = 0;
    this.remainingChars = 0;
    this.queue = [];
  }

  close(): void { this.closed = true; this.reset(); }

  private pump(): void {
    while (!this.closed && this.queue.length > 0 && this.inFlight < 16 && this.inFlightChars + this.queue[0].data.length <= 262144) {
      const packet = this.queue.shift()!;
      this.inFlight++;
      this.inFlightChars += packet.data.length;
      this.writer.write(packet.data, () => {
        this.inFlight--;
        this.inFlightChars -= packet.data.length;
        if (!this.closed && packet.generation === this.generation) {
          this.remaining--;
          this.remainingChars -= packet.data.length;
          this.consumed(packet.streamId, packet.sequence);
        }
        this.pump();
      });
    }
  }
}

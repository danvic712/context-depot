import type { CapturedTurn } from "../src/CapturedTurn.ts";
import data from "../../../tests/fixtures/session-memory-delivery-v1.json" with { type: "json" };

/** Virtual FIFO for one extension instance. Capture identities are immutable across retries. */
export class WaitingRoom {
  private readonly waiting: { turn: CapturedTurn; deadline: number; binding: string }[] = [];
  private readonly seen = new Set<string>();
  readonly dropped = new Map<string, string>();
  private active?: { token: symbol; chat: string; event: string };
  readonly scope = { host: "pi", session: "one", branch: "main", connection: "local", tool: "capture" };
  enabled = true;
  continuous = true;
  send: (turn: CapturedTurn, now: number) => void = () => {};

  get token() { return this.active?.token; }
  get buffered() { return this.waiting.length; }

  /** Snapshot one projected turn. Only the same chat may wait behind the active delivery. */
  offer(turn: CapturedTurn, now: number, available = true) {
    this.expire(now);
    if (this.seen.has(turn.eventId)) return;
    this.seen.add(turn.eventId);
    const item = { turn: structuredClone(turn), deadline: now + data.queue.ttl, binding: JSON.stringify(this.scope) };
    if (turn.clientSessionId !== this.scope.session || this.active && this.active.chat !== turn.clientSessionId)
      this.dropped.set(turn.eventId, "crossSessionBusy");
    else if (!this.enabled || !this.continuous) this.dropped.set(turn.eventId, "invalid");
    else if (!this.active) this.dispatch(item, now, available);
    else if (this.waiting.length === data.queue.capacity) this.dropped.set(turn.eventId, "full");
    else this.waiting.push(item);
  }

  private dispatch(item: { turn: CapturedTurn; binding: string }, now: number, available: boolean) {
    const { turn, binding } = item;
    if (!this.enabled || !this.continuous || binding !== JSON.stringify(this.scope))
      this.dropped.set(turn.eventId, "invalid");
    else if (!available) this.dropped.set(turn.eventId, "transportBusy");
    else {
      this.active = { token: Symbol(), chat: turn.clientSessionId, event: turn.eventId };
      this.send(turn, now);
    }
  }

  private expire(now: number) {
    while (this.waiting.length && this.waiting[0].deadline <= now)
      this.dropped.set(this.waiting.shift()!.turn.eventId, "expired");
  }

  /** Ignore stale callbacks and recheck the current binding before draining the FIFO. */
  complete(token: symbol, now: number, available = true) {
    if (this.active?.token !== token) return;
    this.active = undefined;
    this.expire(now);
    while (!this.active && this.waiting.length) this.dispatch(this.waiting.shift()!, now, available);
  }

  /** Drop pending text immediately. The already dispatched write remains uncertain. */
  invalidate(reason: string) {
    if (this.active) this.dropped.set(this.active.event, "unknown");
    this.active = undefined;
    for (const item of this.waiting.splice(0)) this.dropped.set(item.turn.eventId, reason);
  }
}

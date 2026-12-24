import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { registerHooks } from "node:module";
import { setImmediate as flush } from "node:timers/promises";
import test, { type TestContext } from "node:test";
import { Client } from "@modelcontextprotocol/client";
import data from "../../../tests/fixtures/session-memory-delivery-v1.json" with { type: "json" };
import type { CapturedTurn } from "../src/CapturedTurn.ts";
import type { ExtensionAPI } from "@earendil-works/pi-coding-agent";
import { DeliveryProbe } from "./DeliveryProbe.ts";
import { WaitingRoom } from "./WaitingRoom.ts";

// Scope the observer to the capture factory. The probe itself imports the unmodified modules.
async function loadHosts() {
  const hooks = registerHooks({
    resolve(specifier, context, next) {
      if (context.parentURL === new URL("../src/capture.ts", import.meta.url).href &&
          ["./config.ts", "./transport.ts", "./turn.ts"].includes(specifier))
        return { shortCircuit: true, url: new URL("./DeliveryProbe.ts", import.meta.url).href };
      return next(specifier, context);
    },
  });
  try {
    const pi = (await import("../src/pi.ts")).default;
    const thinkrail = (await import("../src/thinkrail.ts")).default;
    return { pi, thinkrail: thinkrail.sessionExtensions()[0] };
  } finally {
    hooks.deregister();
  }
}
const hosts = await loadHosts();

async function until(complete: () => boolean) {
  for (let turn = 0; !complete() && turn < 100; turn++) await flush();
  assert.ok(complete(), "missing delivery observation");
}

async function chat(agent: keyof typeof hosts, id: string) {
  const handlers = new Map<string, (event: unknown, ctx: unknown) => unknown>();
  const branch: { id: string; type: string; message: unknown }[] = [];
  let current: DeliveryProbe | undefined;
  let bound = true;
  await hosts[agent]({
    on: (name: string, handler: (event: unknown, ctx: unknown) => unknown) => handlers.set(name, handler),
    getAllTools: () => bound ? [{ name: "mcp__fixture__session_capture",
      namespace: { name: "mcp__fixture", aliases: ["fixture"] } }] : [],
  } as unknown as ExtensionAPI);
  const ctx = {
    mode: agent === "pi" ? "tui" : "rpc", cwd: "/fixture", isProjectTrusted: () => true,
    sessionManager: { getSessionId: () => id, getLeafId: () => branch.at(-1)?.id ?? null, getBranch: () => branch },
  };
  const emit = (name: string, event = {}) => handlers.get(name)!(event, ctx);
  await emit("session_start");
  return {
    async settle(turn: keyof typeof data.texts, aborted = false) {
      const probe = new DeliveryProbe();
      if (current && !current.outcome) probe.previousChat = current.chat;
      const text = data.texts[turn];
      await emit("input", { source: "interactive", text });
      await emit("before_agent_start", { prompt: text, messageType: "user", systemPromptOptions: { sections: {} } });
      branch.push({ id: "u" + branch.length, type: "message", message: { role: "user", content: text } },
        { id: "a" + branch.length, type: "message", message: { role: "assistant", content: [{ type: "text", text: "OK" }], stopReason: "stop" } });
      await DeliveryProbe.context.run(probe, () => emit("agent_settled", { aborted }));
      if (probe.projected && !probe.busy) {
        current = probe;
        await until(() => probe.attempts > 0 || !!probe.outcome);
      }
      return probe;
    },
    changeSession(next: string) { id = next; },
    unbind() { bound = false; },
    stop: () => emit("session_shutdown"),
  };
}

function setup(t: TestContext) {
  const admitted = new Map<string, string>();
  const pending = new Set<() => void>();
  const control = {
    hold: true, losses: 0, response: "accepted", discovery: true,
    release() {
      control.hold = false;
      for (const resume of pending) resume();
      pending.clear();
    },
  };
  t.after(control.release);
  t.mock.method(console, "warn", (line: string) => {
    if (line.endsWith(" busy")) DeliveryProbe.context.getStore()!.busy = true;
  });
  t.mock.method(console, "info", () => {});
  t.mock.method(Client.prototype, "connect", async () => {});
  t.mock.method(Client.prototype, "getProtocolEra", () => "modern");
  t.mock.method(Client.prototype, "listTools", async () => ({ tools: control.discovery ? [{ name: "session_capture" }] : [] }));
  t.mock.method(Client.prototype, "callTool", async (request: { arguments: CapturedTurn }) => {
    const probe = DeliveryProbe.context.getStore()!;
    probe.attempts++;
    const id = request.arguments.eventId;
    const payload = createHash("sha256").update(JSON.stringify(request.arguments)).digest("hex");
    if (probe.attempts > 1 && admitted.get(id) !== payload) probe.identityChanged = true;
    if (control.response === "rejected" || (control.response === "retryDenied" && probe.attempts > 1))
      return { isError: true, content: [] };
    if (control.response !== "skipped") {
      admitted.set(id, payload);
      probe.admitted = true;
    }
    if (control.hold) await new Promise<void>(resolve => pending.add(resolve));
    if (control.losses > 0) {
      control.losses--;
      probe.lostResponse = true;
      throw new TypeError("lost response");
    }
    if (control.response === "malformed") {
      probe.malformed = true;
      return { content: [] };
    }
    return { content: [], structuredContent: { status: control.response, receiptId: "test", turnReceiptId: "test" } };
  });
  return { admitted, control };
}

for (const agent of Object.keys(hosts) as (keyof typeof hosts)[]) {
  test(agent + " Q11 A-D: reconcile each projected turn with actual calls and final observations", async t => {
    const { admitted, control } = setup(t);
    const first = await chat(agent, "one");
    const aborted = await first.settle("P", true);
    assert.equal(aborted.result, "notProjected");
    const probes: DeliveryProbe[] = [];
    for (const turn of data.burst) probes.push(await first.settle(turn as keyof typeof data.texts));
    assert.deepEqual(probes.map(p => p.result), ["pending", "chatBusy", "chatBusy", "chatBusy"]);
    for (const id of ["two", "three", "four", "five"]) probes.push(await (await chat(agent, id)).settle("I"));
    assert.equal(probes.at(-1)!.result, "transportBusy");
    assert.equal(admitted.size, 4);
    control.release();
    await until(() => probes.every(p => p.result !== "pending"));

    for (const lost of [1, 2]) {
      control.losses = lost;
      const count: number = admitted.size;
      const retry = await first.settle("I");
      probes.push(retry);
      await until(() => !!retry.outcome);
      assert.equal(retry.result, lost === 1 ? "accepted" : "unknown");
      assert.equal(retry.attempts, 2);
      assert.equal(retry.identityChanged, false);
      assert.equal(admitted.size, count + 1);
    }
    control.hold = true;
    control.losses = 1;
    const cancelled = await first.settle("C");
    probes.push(cancelled);
    first.stop();
    control.release();
    await until(() => !!cancelled.outcome);
    assert.equal(cancelled.outcome, "cancelled");
    assert.equal(cancelled.result, "unknown");
    assert.equal(cancelled.attempts, 1);
    const counts: Record<string, number> = {};
    for (const probe of probes) counts[probe.result] = (counts[probe.result] ?? 0) + 1;
    const attempts = probes.reduce((sum, p) => sum + p.attempts, 0);
    assert.deepEqual(counts, data.clientAnswers);
    assert.equal(probes.filter(p => p.admitted).length, admitted.size);
    t.diagnostic(JSON.stringify({ agent, projected: probes.filter(p => p.projected).length, ...counts, attempts, admitted: admitted.size }));
  });

  test(agent + " Q11 C: a denied retry cannot disprove the lost first write", async t => {
    const { control, admitted } = setup(t);
    control.release();
    control.losses = 1;
    control.response = "retryDenied";
    const instance = await chat(agent, "lost");
    const probe = await instance.settle("I");
    await until(() => !!probe.outcome);
    assert.equal(probe.attempts, 2);
    assert.equal(probe.identityChanged, false);
    assert.equal(probe.outcome, "rejected");
    assert.equal(probe.result, "unknown");
    assert.equal(probe.admitted, true);
    assert.equal(admitted.size, 1);
  });

  test(agent + " Q11 D: cancellation, discovery, denial and unparseable responses stay distinct", async t => {
    const { control } = setup(t);
    const instance = await chat(agent, "old");
    const active = await instance.settle("P");
    instance.changeSession("new");
    assert.equal((await instance.settle("I")).result, "crossSessionBusy");
    control.release();
    await until(() => !!active.outcome);
    for (const response of ["malformed", "skipped", "rejected"]) {
      control.response = response;
      const probe = await instance.settle("I");
      await until(() => !!probe.outcome);
      assert.equal(probe.result, response === "malformed" ? "unknown" : response);
    }
    control.discovery = false;
    assert.equal((await instance.settle("I")).result, "discovery");
    control.discovery = true;
    instance.unbind();
    const blocked = await instance.settle("I");
    assert.equal(blocked.attempts, 0);
    assert.equal(blocked.result, "cancelledBeforeCall");
  });
}

function sample(eventId: string, session = "one"): CapturedTurn {
  const content = Object.hasOwn(data.texts, eventId) ? data.texts[eventId as keyof typeof data.texts] : data.texts.I;
  return { eventId, clientSessionId: session, turnId: "turn-" + eventId,
    messages: [{ role: "user", content }, { role: "assistant", content: "OK" }] };
}

test("Q11 FIFO uses event identities, preserves projected content and separates delayed binding", () => {
  const fifo = new WaitingRoom();
  const sent: { id: string; at: number }[] = [];
  fifo.send = (turn, at) => {
    const id = data.burst[sent.length] as keyof typeof data.texts;
    assert.equal(turn.turnId, "turn-" + id);
    assert.equal(turn.clientSessionId, "one");
    assert.ok(turn.messages[0].role === "user" && turn.messages[0].content === data.texts[id]);
    assert.ok(turn.messages[1].role === "assistant" && turn.messages[1].content === "OK");
    sent.push({ id: turn.eventId, at });
  };
  data.burst.forEach((id, time) => {
    const input = sample(id);
    fifo.offer(input, time);
    // Mutation of a host-owned message after projection must not alter the waiting snapshot.
    Object.assign(input.messages[0], { content: "changed" });
  });
  fifo.offer(sample("I"), 3);
  assert.equal(fifo.dropped.get("C"), "full");
  fifo.complete(fifo.token!, 4);
  fifo.complete(fifo.token!, 6);
  assert.deepEqual(sent, [{ id: "P", at: 0 }, { id: "I", at: 4 }, { id: "B", at: 6 }]);
  assert.equal(fifo.buffered, 0);
  const delayed = new WaitingRoom();
  delayed.offer(sample("P"), 4);
  delayed.offer(sample("C"), data.binding);
  const times: number[] = [];
  delayed.send = (turn, time) => {
    assert.equal(turn.eventId, "C");
    assert.ok(turn.messages[0].content === data.texts.C);
    times.push(time);
  };
  delayed.complete(delayed.token!, data.queue.release);
  assert.deepEqual(times, [data.queuedBinding]);
});

test("Q11 waiting items recheck host, session, branch, connection, tool, continuity and deadline", () => {
  for (const change of ["host", "session", "branch", "connection", "tool", "continuous", "enabled", "expiry"] as const) {
    const queue = new WaitingRoom();
    queue.offer(sample("P"), 0);
    queue.offer(sample("I"), 1);
    queue.offer(sample("I2"), 1);
    if (change === "enabled" || change === "continuous") queue[change] = false;
    else if (change !== "expiry") queue.scope[change] = "other";
    queue.complete(queue.token!, change === "expiry" ? 1 + data.queue.ttl : 2);
    assert.equal(queue.buffered, 0);
    assert.equal(queue.token, undefined);
    assert.deepEqual([...queue.dropped.values()], Array(2).fill(change === "expiry" ? "expired" : "invalid"));
  }
});

test("Q11 stale completions cannot drain another session and shared saturation never requeues", () => {
  for (const reason of ["connection", "branch", "shutdown", "reload", "disabled"]) {
    const queue = new WaitingRoom();
    queue.offer(sample("P"), 0);
    const previous = queue.token!;
    queue.offer(sample("other", "other"), 1);
    assert.equal(queue.dropped.get("other"), "crossSessionBusy");
    queue.offer(sample("I"), 1);
    queue.invalidate(reason);
    assert.equal(queue.dropped.get("P"), "unknown");
    assert.equal(queue.dropped.get("I"), reason);
    assert.equal(queue.buffered, 0);
    queue.offer(sample("B"), 2);
    queue.offer(sample("C"), 3);
    queue.complete(previous, 4);
    assert.equal(queue.buffered, 1);
    queue.complete(queue.token!, 5, false);
    assert.equal(queue.dropped.get("C"), "transportBusy");
    assert.equal(queue.buffered, 0);
    queue.offer(sample("D"), 6, false);
    assert.equal(queue.dropped.get("D"), "transportBusy");
  }
});

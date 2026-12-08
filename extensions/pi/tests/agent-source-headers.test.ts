import assert from "node:assert/strict";
import test from "node:test";
import { withActivitySourceHeader } from "../src/agent-source-headers.ts";

const agentHeader = "X-ContextDepot-Agent";
const keyHeader = "X-ContextDepot-Key";
const endpoint = "https://example.test/mcp";
const request = {
  eligible: true,
  transport: "streamable-http",
  endpoint,
} as const;

test("defaults to the product sender on a copy of the same configured connection", () => {
  const original = new Headers({ [keyHeader]: "test-key", Accept: "application/json" });
  const apply = (sender: string) => withActivitySourceHeader({ ...request, headers: original, sender });
  const pi = apply("pi");
  const thinkrail = apply(" ThinkRail\t");
  assert.equal(pi.outcome, "injected");
  assert.equal(pi.headers.get(agentHeader), "pi");
  assert.equal(thinkrail.headers.get(agentHeader), "thinkrail");
  assert.equal(thinkrail.headers.get(keyHeader), "test-key");
  assert.equal(thinkrail.headers.get("Accept"), "application/json");
  assert.equal(original.has(agentHeader), false);
});

test("does not overwrite even empty or repeated explicit source headers", () => {
  const examples: [string, string][][] = [
    [["x-CoNtExTdEpOt-AgEnT", "custom"]],
    [[agentHeader, ""]],
    [[agentHeader, "one"], ["x-contextdepot-agent", "two"]],
  ];
  for (const values of examples) {
    const explicit = new Headers([[keyHeader, "test-key"], ...values]);
    const resolved = withActivitySourceHeader({ ...request, sender: "pi", headers: explicit });
    assert.equal(resolved.outcome, "preserved");
    assert.equal(resolved.headers.get(agentHeader), explicit.get(agentHeader));
  }
  const absentWire = withActivitySourceHeader({
    ...request, sender: "pi", headers: {}, declaredHeaderNames: [keyHeader, "X-CONTEXTDEPOT-AGENT"],
  });
  assert.equal(absentWire.outcome, "preserved");
  assert.equal(absentWire.headers.has(agentHeader), false);
});

test("does not label disabled, non-HTTP, unknown-sender or unrecognized targets", () => {
  const initial = { ...request, sender: "pi", headers: { [keyHeader]: "test-key" } };
  for (const override of [
    { eligible: false },
    { transport: "stdio" as const },
    { sender: undefined },
    { sender: "UNKNOWN" },
    { sender: "invalid label" },
    { sender: "bad\nvalue" },
    { endpoint: "https://user:secret@example.test/mcp" },
    { endpoint: "https://example.test/prefix/mcp" },
    { endpoint: "https://example.test/mcp#fragment" },
    { headers: {} },
  ]) {
    const result = withActivitySourceHeader({ ...initial, ...override });
    assert.equal(result.outcome, "skipped");
    assert.equal(result.headers.has(agentHeader), false);
  }
});

test("a verified proxy binding only labels the exact final endpoint", () => {
  const boundEndpoint = "https://example.test/proxy/entry?tenant=example";
  const options = { ...request, boundEndpoint, sender: "acme.agent", headers: {} };
  assert.equal(withActivitySourceHeader({ ...options, endpoint: boundEndpoint }).headers.get(agentHeader), "acme.agent");
  for (const other of [
    "https://different.test/proxy/entry?tenant=example",
    "https://example.test/proxy/other?tenant=example",
    "https://example.test/proxy/entry?tenant=another",
    endpoint,
  ]) {
    assert.equal(withActivitySourceHeader({ ...options, endpoint: other }).headers.has(agentHeader), false);
  }
});

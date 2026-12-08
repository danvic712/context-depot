import assert from "node:assert/strict";
import { once } from "node:events";
import { createServer, type IncomingMessage, type ServerResponse } from "node:http";
import test from "node:test";
import type { CapturedTurn } from "../src/CapturedTurn.ts";
import { deliverTurn } from "../src/transport.ts";

const turn: CapturedTurn = {
  clientSessionId: "test-session",
  turnId: "test-turn",
  eventId: "test-event",
  messages: [{ role: "user", content: "Test request" }, { role: "assistant", content: "Test reply" }],
};
const agentHeader = "x-contextdepot-agent";
const keyHeader = "x-contextdepot-key";

interface RpcMessage {
  id?: number;
  method: string;
  params?: { protocolVersion?: string; arguments?: { agent?: string } };
}

async function withEndpoint(
  handler: (request: IncomingMessage, response: ServerResponse) => Promise<void> | void,
  run: (origin: string) => Promise<void>,
) {
  const server = createServer((request, response) => {
    void Promise.resolve(handler(request, response)).catch(() => {
      response.writeHead(500).end();
    });
  });
  server.listen(0, "127.0.0.1");
  await once(server, "listening");
  const address = server.address();
  assert.ok(address && typeof address !== "string");
  try {
    await run(`http://127.0.0.1:${address.port}`);
  } finally {
    server.closeAllConnections();
    await new Promise<void>(resolve => server.close(() => resolve()));
  }
}

async function readMessage(request: IncomingMessage): Promise<RpcMessage> {
  request.setEncoding("utf8");
  let body = "";
  for await (const chunk of request) body += chunk;
  return JSON.parse(body) as RpcMessage;
}

function respond(message: RpcMessage, response: ServerResponse) {
  if (message.id === undefined) {
    response.writeHead(202).end();
    return;
  }
  const result = message.method === "initialize"
    ? { protocolVersion: message.params?.protocolVersion, capabilities: { tools: {} }, serverInfo: { name: "activity-header-probe", version: "1" } }
    : message.method === "tools/list"
      ? { tools: [{ name: "session_capture", inputSchema: { type: "object" } }] }
      : { content: [], structuredContent: { status: "accepted", receiptId: "test-receipt", turnReceiptId: "test-turn-receipt" } };
  response.writeHead(200, { "content-type": "application/json" });
  response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, result }));
}

test("the capture transports label Pi and ThinkRail requests without changing capture identity or the connection", async () => {
  const calls: { label: string | string[] | undefined; agent: string | undefined; key: string | string[] | undefined }[] = [];
  let initializations = 0;
  const initial = new Headers({ [keyHeader]: "test-key" });
  await withEndpoint(async (request, response) => {
    if (request.method !== "POST") {
      response.writeHead(405).end();
      return;
    }
    const message = await readMessage(request);
    if (message.method === "initialize" && ++initializations === 1) {
      response.writeHead(503).end();
      return;
    }
    if (message.method === "tools/call") {
      calls.push({ label: request.headers[agentHeader], agent: message.params?.arguments?.agent, key: request.headers[keyHeader] });
      assert.equal(request.headersDistinct[agentHeader]?.length, 1);
    }
    respond(message, response);
  }, async origin => {
    const endpoint = `${origin}/proxy/mcp`;
    const connection = { endpoint, mcpServer: "context-depot", headers: initial };
    for (const sender of ["pi", "thinkrail"]) {
      assert.equal((await deliverTurn(connection, sender, turn, undefined, async () => true)).outcome, "accepted");
    }
    const explicit = new Headers(initial);
    explicit.set("X-CoNtExTdEpOt-AgEnT", "ops-review");
    assert.equal((await deliverTurn({ ...connection, headers: explicit }, "thinkrail", turn, undefined, async () => true)).outcome, "accepted");
    assert.equal(initial.has(agentHeader), false);
    assert.equal(explicit.get(agentHeader), "ops-review");
  });
  assert.equal(initializations, 4);
  assert.deepEqual(calls, [
    { label: "pi", agent: "pi", key: "test-key" },
    { label: "thinkrail", agent: "thinkrail", key: "test-key" },
    { label: "ops-review", agent: "thinkrail", key: "test-key" },
  ]);
});

test("capture does not follow redirects to a different origin or path", async () => {
  const labels: (string | string[] | undefined)[] = [];
  let otherRequests = 0;
  await withEndpoint((_request, response) => {
    otherRequests++;
    response.writeHead(500).end();
  }, async otherOrigin => {
    await withEndpoint((request, response) => {
      if (request.url !== "/mcp") {
        otherRequests++;
        response.writeHead(500).end();
        return;
      }
      labels.push(request.headers[agentHeader]);
      const destination = request.headers[agentHeader] === "pi" ? `${otherOrigin}/mcp` : "/other";
      response.writeHead(307, { location: destination }).end();
    }, async origin => {
      const connection = { endpoint: `${origin}/mcp`, mcpServer: "context-depot", headers: new Headers({ [keyHeader]: "test-key" }) };
      for (const sender of ["pi", "thinkrail"]) {
        assert.equal((await deliverTurn(connection, sender, turn, undefined, async () => true)).outcome, "unknown");
      }
    });
  });
  assert.ok(labels.includes("pi") && labels.includes("thinkrail"));
  assert.equal(otherRequests, 0);
});

import manifest from "../package.json" with { type: "json" };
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
  params?: { cursor?: string; _meta?: Record<string, unknown>; arguments?: { agent?: string } };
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
  const result = message.method === "server/discover"
    ? { supportedVersions: ["2026-07-28"], resultType: "complete", capabilities: { tools: {} }, serverInfo: { name: "activity-header-probe", version: "1" } }
    : message.method === "tools/list"
      ? { resultType: "complete", ttlMs: 0, cacheScope: "private", tools: [{ name: "session_capture", inputSchema: { type: "object" } }] }
      : { resultType: "complete", content: [], structuredContent: { status: "accepted", receiptId: "test-receipt", turnReceiptId: "test-turn-receipt" } };
  response.writeHead(200, { "content-type": "application/json" });
  response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, result }));
}

test("the capture transports label Pi and ThinkRail requests without changing capture identity or the connection", async () => {
  const calls: { label: string | string[] | undefined; agent: string | undefined; key: string | string[] | undefined }[] = [];
  let discoveries = 0;
  const initial = new Headers({ [keyHeader]: "test-key" });
  await withEndpoint(async (request, response) => {
    if (request.method !== "POST") {
      response.writeHead(405).end();
      return;
    }
    const message = await readMessage(request);
    assert.equal(request.headers["mcp-protocol-version"], "2026-07-28");
    assert.equal(request.headers["mcp-method"], message.method);
    assert.deepEqual(message.params?._meta?.["io.modelcontextprotocol/clientInfo"], {
      name: "context-depot-pi-session-memory",
      version: manifest.version,
    });
    assert.equal(message.params?._meta?.["io.modelcontextprotocol/protocolVersion"], "2026-07-28");
    assert.notEqual(message.method, "initialize");
    if (message.method === "server/discover" && ++discoveries === 1) {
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
  assert.equal(discoveries, 4);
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

test("capture never sends turns to a legacy or unauthorized endpoint", async () => {
  for (const status of [200, 401, 403]) {
    const methods: string[] = [];
    await withEndpoint(async (request, response) => {
      const message = await readMessage(request);
      methods.push(message.method);
      response.writeHead(status, { "content-type": "application/json" });
      response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, error: { code: -32601, message: "Method not found" } }));
    }, async origin => {
      const connection = { endpoint: origin + "/mcp", mcpServer: "test", headers: new Headers() };
      const result = await deliverTurn(connection, "pi", turn, undefined, async () => true);
      assert.equal(result.outcome, status === 200 ? "unavailable" : "rejected");
    });
    assert.deepEqual(methods, ["server/discover"]);
  }
});

test("capture stops waiting when cancelled during either authorization check", { timeout: 3000 }, async () => {
  for (const blocked of [1, 2]) {
    const controller = new AbortController();
    const methods: string[] = [];
    await withEndpoint(async (request, response) => {
      const message = await readMessage(request);
      methods.push(message.method);
      respond(message, response);
    }, async origin => {
      let checks = 0;
      const connection = { endpoint: origin + "/mcp", mcpServer: "test", headers: new Headers() };
      const result = await deliverTurn(connection, "pi", turn, controller.signal, async () => {
        if (++checks !== blocked) return true;
        queueMicrotask(() => controller.abort());
        return new Promise<boolean>(() => {});
      });
      assert.equal(result.outcome, "cancelled");
    });
    assert.deepEqual(methods, blocked === 1 ? [] : ["server/discover", "tools/list"]);
  }
});

test("paginated discovery and a lost response retry the same capture once", async () => {
  const argumentsSeen: unknown[] = [];
  let firstPages = 0;
  await withEndpoint(async (request, response) => {
    const message = await readMessage(request);
    if (message.method === "tools/list" && !message.params?.cursor) {
      firstPages++;
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, result: {
        resultType: "complete", ttlMs: 0, cacheScope: "private", tools: [], nextCursor: "second",
      } }));
      return;
    }
    if (message.method === "tools/list") assert.equal(message.params?.cursor, "second");
    if (message.method === "tools/call") {
      argumentsSeen.push(message.params?.arguments);
      if (argumentsSeen.length === 1) {
        response.destroy();
        return;
      }
    }
    respond(message, response);
  }, async origin => {
    const connection = { endpoint: origin + "/mcp", mcpServer: "test", headers: new Headers() };
    const result = await deliverTurn(connection, "thinkrail", turn, undefined, async () => true);
    assert.equal(result.outcome, "accepted");
  });
  assert.equal(firstPages, 2);
  assert.deepEqual(argumentsSeen, Array(2).fill({
    ...turn, agent: "thinkrail", workspaceMode: "auto", mode: "turn", schemaVersion: 2,
  }));
});

test("capture never calls an unavailable tool", async () => {
  const methods: string[] = [];
  await withEndpoint(async (request, response) => {
    const message = await readMessage(request);
    methods.push(message.method);
    if (message.method === "tools/list") {
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, result: {
        resultType: "complete", ttlMs: 0, cacheScope: "private", tools: [],
      } }));
      return;
    }
    respond(message, response);
  }, async origin => {
    const connection = { endpoint: origin + "/mcp", mcpServer: "test", headers: new Headers() };
    assert.equal((await deliverTurn(connection, "pi", turn, undefined, async () => true)).outcome, "unavailable");
  });
  assert.deepEqual(methods, ["server/discover", "tools/list"]);
});

test("capture discovery accepts 20 pages and stops before page 21", async () => {
  for (const last of [20, 21]) {
    let pages = 0;
    let calls = 0;
    await withEndpoint(async (request, response) => {
      const message = await readMessage(request);
      if (message.method === "tools/list" && ++pages < last) {
        response.writeHead(200, { "content-type": "application/json" });
        response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, result: {
          resultType: "complete", ttlMs: 0, cacheScope: "private", tools: [], nextCursor: String(pages),
        } }));
        return;
      }
      if (message.method === "tools/call") calls++;
      respond(message, response);
    }, async endpoint => {
      const result = await deliverTurn({ endpoint, mcpServer: "test", headers: new Headers() }, "pi", turn, undefined, async () => true);
      assert.equal(result.outcome, last === 20 ? "accepted" : "unavailable");
      assert.equal(pages, 20);
      assert.equal(calls, last === 20 ? 1 : 0);
    });
  }
});

test("unsupported versions are unavailable without sending a turn", async () => {
  for (const reply of [
    { result: { supportedVersions: ["2025-11-25"], resultType: "complete", capabilities: { tools: {} }, serverInfo: { name: "old", version: "1" } } },
    { error: { code: -32022, message: "Unsupported protocol version", data: { supportedVersions: ["2025-11-25"], requestedVersion: "2026-07-28" } } },
  ]) {
    const methods: string[] = [];
    await withEndpoint(async (request, response) => {
      const message = await readMessage(request);
      methods.push(message.method);
      response.writeHead(200, { "content-type": "application/json" });
      response.end(JSON.stringify({ jsonrpc: "2.0", id: message.id, ...reply }));
    }, async endpoint => {
      const result = await deliverTurn({ endpoint, mcpServer: "test", headers: new Headers() }, "thinkrail", turn, undefined, async () => true);
      assert.equal(result.outcome, "unavailable");
      assert.deepEqual(methods, ["server/discover"]);
    });
  }
});

test("dedicated bindings require a pin-aware server and accept a single explicit receipt", async () => {
  let supports = false;
  const project = {workspace:"memory", expectedWorkspaceId:"11111111-1111-4111-8111-111111111111"};
  const calls: unknown[] = [];
  await withEndpoint(async (request, response) => {
    if (request.method !== "POST") { response.writeHead(405).end(); return; }
    const message = await readMessage(request);
    if (message.method === "tools/list" && supports || message.method === "tools/call") {
      if (message.method === "tools/call") calls.push(message.params?.arguments);
      const result = message.method === "tools/list"
        ? {resultType:"complete",ttlMs:0,cacheScope:"private",tools:[{name:"session_capture",inputSchema:{type:"object",properties:{expectedWorkspaceId:{type:"string"}}}}]}
        : {resultType:"complete",content:[],structuredContent:{status:"accepted",receiptId:"one"}};
      response.writeHead(200, {"content-type":"application/json"});
      response.end(JSON.stringify({jsonrpc:"2.0",id:message.id,result}));
    } else respond(message,response);
  }, async origin => {
    const connection = {endpoint:origin+"/mcp",mcpServer:"depot",headers:new Headers({[keyHeader]:"test-key"}),project};
    assert.equal((await deliverTurn(connection,"pi",turn,undefined,async()=>true)).outcome,"unavailable");
    assert.equal(calls.length,0);
    supports=true;
    assert.equal((await deliverTurn(connection,"pi",turn,undefined,async()=>true)).outcome,"accepted");
    assert.deepEqual(calls,[{...turn,...project,agent:"pi",schemaVersion:2,workspaceMode:"explicit",mode:"turn"}]);
  });
});

test("continuity proof stays on the capture call and the recommendation is not an automatic pin", async () => {
  const seen: unknown[] = [];
  const suggestion = {id:"11111111-1111-4111-8111-111111111111",path:"projects/memory",confirmations:3};
  await withEndpoint(async (request,response) => {
    if (request.method !== "POST") {response.writeHead(405).end(); return;}
    const message=await readMessage(request);
    const header=request.headers["x-contextdepot-continuity"];
    if(message.method !== "tools/call") {
      assert.equal(header,undefined);
      respond(message,response);
      return;
    }
    seen.push(header);
    assert.deepEqual(message.params?.arguments,{...turn,agent:"pi",schemaVersion:2,workspaceMode:"auto",mode:"turn"});
    response.writeHead(200,{"content-type":"application/json"});
    response.end(JSON.stringify({jsonrpc:"2.0",id:message.id,result:{resultType:"complete",content:[],
      structuredContent:{status:"accepted",receiptId:"one",turnReceiptId:"pair",projectSuggestion:suggestion}}}));
  },async origin=>{
    const connection = {endpoint:origin+"/mcp",mcpServer:"depot",headers:new Headers({[keyHeader]:"test-key"}),
      host:{id:"1".repeat(32),secret:"2".repeat(64),project:"A".repeat(64),directory:"/private",approvalFile:"local"}};
    const delivery=await deliverTurn(connection,"pi",turn,undefined,async()=>true,"synthetic-proof");
    assert.equal(delivery.outcome,"accepted");
    assert.deepEqual(seen,["synthetic-proof"]);
    assert.deepEqual(delivery.suggestion,suggestion);
  });
});

import assert from "node:assert/strict";
import test from "node:test";
import { mkdtemp, readFile, rm, stat } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { saveApproval, selectProject } from "../src/config.ts";

const server = "depot";
const endpoint = "https://example.invalid/mcp";
const id = "11111111-1111-4111-8111-111111111111";
const mapping = { server, endpoint, directory: "/repo/vault/context-depot", workspace: "memory", id };

test("local project scopes respect path segments and only emit the pin", () => {
  assert.equal(selectProject([mapping], "/repo/vault", server, endpoint), undefined);
  assert.equal(selectProject([mapping], "/repo/vault/context-depot-old", server, endpoint), undefined);
  const root = { ...mapping, directory: "/repo/vault", workspace: "vault" };
  assert.deepEqual(selectProject([root, mapping], mapping.directory + "/docs", server, endpoint),
    { workspace:"memory", expectedWorkspaceId:id });
});

test("conflicting scopes, invalid identifiers and changed connections fail closed", () => {
  for (const rows of [[mapping, mapping], [{...mapping, id:"invalid"}], [{...mapping, server:"other"}]]) {
    assert.throws(()=>selectProject(rows, mapping.directory, server, endpoint));
  }
});

test("approved pins contain only the binding and cannot overwrite a changed file", async t => {
  const dir = await mkdtemp(join(tmpdir(), "cd-approval-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const approvalFile = join(dir, "approval.json");
  const connection = { mcpServer: server, endpoint, headers: new Headers({ "X-ContextDepot-Key": "fixture" }),
    host: { directory: mapping.directory, approvalFile, id: "host", secret: "private", project: "opaque" } };
  await assert.rejects(saveApproval(connection, { id: "invalid", path: "invalid" }));
  await saveApproval(connection, { id, path: mapping.workspace });
  await assert.rejects(saveApproval(connection, { id, path: "replacement" }), { code: "EEXIST" });
  assert.deepEqual(JSON.parse(await readFile(approvalFile, "utf8")), mapping);
  if (process.platform !== "win32") assert.equal((await stat(approvalFile)).mode & 0o077, 0);
});

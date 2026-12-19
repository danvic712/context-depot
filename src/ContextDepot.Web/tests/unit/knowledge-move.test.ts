import { expect, test } from "bun:test";
import { httpClient } from "../../src/lib/http-client";
import {
  moveKnowledge,
  moveRecovery,
} from "../../src/features/knowledge/knowledge-management-api";

test("moves the precise preview revision without sending the source body or a filesystem path", async () => {
  const stamp = "2026-12-19T12:00:00.123456Z";
  const requests: unknown[] = [];
  const interceptor = httpClient.interceptors.request.use((config) => {
    config.adapter = async (request) => {
      requests.push([
        request.method,
        request.url,
        request.headers.get("X-ContextDepot-Management"),
        JSON.parse(request.data),
      ]);
      return {
        data: null,
        status: 204,
        statusText: "No Content",
        headers: {},
        config: request,
      };
    };
    return config;
  });
  try {
    for (const type of ["context", "document"] as const)
      await moveKnowledge(
        {
          type,
          id: "a/b",
          title: "Title",
          workspace: "source",
          content: "private",
          updatedAt: stamp,
          contentHash: type === "document" ? "hash" : undefined,
        },
        "target",
        type === "context",
        new AbortController().signal,
      );
    expect(requests).toEqual([
      [
        "post",
        "/contexts/a%2Fb/move",
        "web",
        {
          workspaceId: "target",
          expectedUpdatedAt: stamp,
          confirmCleanup: true,
        },
      ],
      [
        "post",
        "/documents/a%2Fb/move",
        "web",
        {
          workspaceId: "target",
          expectedUpdatedAt: stamp,
          contentHash: "hash",
          confirmCleanup: false,
        },
      ],
    ]);
  } finally {
    httpClient.interceptors.request.eject(interceptor);
  }
});

test("source loss closes the reader and destination loss refreshes the picker", () => {
  expect(moveRecovery("ContextNotFound")).toBe("close");
  expect(moveRecovery("DocumentNotFound")).toBe("close");
  expect(moveRecovery("WorkspaceNotFound")).toBe("reloadTargets");
});
test("only an occupied destination or duplicate prompts reselection", () => {
  expect(moveRecovery("KnowledgeMoveDuplicate")).toBe("moveContextConflict");
  expect(moveRecovery("KnowledgeMoveDestinationOccupied")).toBe(
    "moveDocumentConflict",
  );
  expect(moveRecovery("KnowledgeMoveSourceOutOfSync")).toBe("moveOutOfSync");
  expect(moveRecovery("KnowledgeMoveRecoveryPending")).toBe("moveIsolated");
  expect(moveRecovery("KnowledgeMoveSourceChanged")).toBe("moveFailed");
  expect(moveRecovery()).toBe("moveFailed");
});

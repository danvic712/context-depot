import { describe, expect, test } from "bun:test";
import { httpClient } from "../../src/lib/http-client";
import {
  reviews,
  reviewRequestId,
  leaseMs,
  sameReviewContent,
} from "../../src/features/reviews/api";
import {
  parseReviewPreview,
  parseReviewDetail,
} from "../../src/features/reviews/responses";
import type { ReviewDetail } from "../../src/features/reviews/contracts";

const detail = {
  serverNow: "2026-12-12T00:00:00Z",
  accessValidUntil: "2026-12-12T00:00:10Z",
  evidence: { state: "available", candidates: [] },
} as ReviewDetail;

describe("Knowledge review management", () => {
  test("rejects previews without retained records", () => {
    expect(() =>
      parseReviewPreview({
        previewToken: "test",
        expiresAt: detail.serverNow,
        serverNow: detail.serverNow,
        retrievalImpact: "replace",
        status: "resolved",
      }),
    ).toThrow();
  });
  test("validates fragments inside each evidence candidate", () => {
    const payload = (fragment: unknown) => ({
      ...detail,
      issue: {
        id: "i",
        version: 1,
        workspaceId: "s",
        workspaceName: "S",
        displayTitle: "t",
        targetCount: 0,
        kind: "conflict",
        priority: "high",
        status: "open",
        source: "capture",
        createdAt: detail.serverNow,
      },
      reason: "conflict",
      targets: [],
      evidence: {
        state: "available",
        candidates: [
          {
            index: 0,
            summary: "a",
            key: "k",
            kind: "fact",
            fragments: [fragment],
          },
        ],
      },
      allowedActions: [],
      history: [],
      comparisonStatus: "complete",
      requiresTargetConfirmation: true,
    });
    expect(
      parseReviewDetail(payload("text")).evidence.candidates[0]?.fragments,
    ).toEqual(["text"]);
    expect(() => parseReviewDetail(payload(1))).toThrow();
  });
  test("creates a v4 request ID with only random bytes available", () => {
    expect(
      reviewRequestId({ getRandomValues: crypto.getRandomValues.bind(crypto) }),
    ).toMatch(
      /^[a-f0-9]{8}-[a-f0-9]{4}-4[a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}$/,
    );
  });
  test("review edits ignore whitespace and Unicode composition but preserve real changes", () => {
    expect(sameReviewContent("Café 30", "  Cafe\u0301\n 30 ")).toBe(true);
    expect(sameReviewContent("30 秒", "60 秒")).toBe(false);
  });
  test("caps evidence display at 30s and deducts time spent on the wire", () => {
    expect(leaseMs(detail, 500)).toBe(9500);
    expect(
      leaseMs({ ...detail, accessValidUntil: "2026-12-12T01:00:00Z" }, 100),
    ).toBe(29900);
  });
  test("expires evidence on invalid, missing, or elapsed authorization", () => {
    for (const deadline of [undefined, "bad", detail.serverNow])
      expect(leaseMs({ ...detail, accessValidUntil: deadline }, 0)).toBe(0);
    expect(leaseMs(detail, 11000)).toBe(0);
  });
  test("posts review content in the body with the management header", async () => {
    const old = httpClient.defaults.adapter;
    httpClient.defaults.adapter = async (config) => {
      expect(config.headers.get("X-ContextDepot-Management")).toBe("web");
      expect(config.method).toBe("post");
      expect(config.url).toBe("/contexts/reviews/issue/preview");
      expect(config.params).toBeUndefined();
      expect(JSON.parse(config.data).content).toBe("private draft");
      return {
        config,
        data: {
          previewToken: "test",
          retained: [],
          expiresAt: detail.serverNow,
          serverNow: detail.serverNow,
          retrievalImpact: "replace",
          status: "resolved",
        },
        status: 200,
        statusText: "OK",
        headers: {},
      };
    };
    try {
      const preview = await reviews.preview(
        "issue",
        {
          version: 1,
          action: "correct",
          content: "private draft",
          coexistenceConfirmed: false,
          targetConfirmed: false,
        },
        new AbortController().signal,
      );
      expect(preview.previewToken).toBe("test");
    } finally {
      httpClient.defaults.adapter = old;
    }
  });
  test("rejects malformed counts instead of showing an empty queue", async () => {
    const old = httpClient.defaults.adapter;
    httpClient.defaults.adapter = async (config) => ({
      config,
      data: { openCount: -1 },
      status: 200,
      statusText: "OK",
      headers: {},
    });
    try {
      await expect(
        reviews.summary(new AbortController().signal),
      ).rejects.toThrow();
    } finally {
      httpClient.defaults.adapter = old;
    }
  });
});

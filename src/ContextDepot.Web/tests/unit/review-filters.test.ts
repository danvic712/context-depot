import { expect, test } from "bun:test";
import {
  reviewFilters,
  reviewIssuePath,
  reviewSearchPath,
} from "../../src/features/reviews/review-filters";

test("review search keeps combined criteria but never accepts a URL cursor or limit", () => {
  const params = new URLSearchParams(
    "workspaceId=a&priority=high&cursor=x&limit=1000&source=capture&createdDays=7&targets=single&expiry=expiring&q=prod%25_",
  );
  expect(reviewFilters(params)).toEqual({
    workspaceId: "a",
    priority: "high",
    source: "capture",
    createdDays: "7",
    targets: "single",
    expiry: "expiring",
    q: "prod%_",
  });
  expect(
    reviewSearchPath(params, { q: "  超时 & 重试  ", targets: "all" }),
  ).toContain("q=%E8%B6%85%E6%97%B6+%26+%E9%87%8D%E8%AF%95");
  expect(reviewSearchPath(params, { targets: "all" })).not.toContain(
    "targets=",
  );
});
test("leaving closed history discards expired but retains literal keywords", () => {
  const params = new URLSearchParams("status=resolved&expiry=expired&q=all");
  expect(reviewSearchPath(params, { status: "open" })).toBe("/reviews?q=all");
  expect(
    reviewSearchPath(params, { q: "", expiry: "all", status: "closed" }),
  ).toBe("/reviews?status=closed");
});

test("context filters remain scoped, issue URLs do not inherit the queue query", () => {
  const filters = new URLSearchParams("contextId=stale&q=orders");
  expect(reviewSearchPath(filters, { priority: "high" }, "record")).toBe(
    "/reviews/context/record?q=orders&priority=high",
  );
  expect(reviewSearchPath(filters, { q: "" }, "record")).toBe(
    "/reviews/context/record",
  );
  expect(reviewIssuePath("issue")).toBe("/reviews/issues/issue");
});

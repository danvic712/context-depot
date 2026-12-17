import { describe, expect, test } from "bun:test";
import {
  classifyRequestError,
  requestFailureReason,
} from "../../src/lib/request-scope";

function httpError(status?: number) {
  return Object.assign(new Error("request failed"), {
    isAxiosError: true,
    response: status === undefined ? undefined : { status },
  });
}

describe("shared delete request outcomes", () => {
  test("404 means the target is gone and 409 means it changed after review", () => {
    expect(classifyRequestError(httpError(404))).toBe("gone");
    expect(classifyRequestError(httpError(409))).toBe("conflict");
  });

  test("other HTTP statuses, network errors and non-HTTP errors fail", () => {
    expect(classifyRequestError(httpError(500))).toBe("failed");
    expect(classifyRequestError(httpError())).toBe("failed");
    expect(classifyRequestError(new Error("boom"))).toBe("failed");
    expect(classifyRequestError(undefined)).toBe("failed");
  });
});

test("deletion distinguishes access denial, service errors and uncertain delivery", () => {
  expect(requestFailureReason(httpError(403))).toBe("forbidden");
  expect(requestFailureReason(httpError(500))).toBe("unavailable");
  for (const status of [undefined, 408, 502, 504])
    expect(requestFailureReason(httpError(status))).toBe("unknown");
});

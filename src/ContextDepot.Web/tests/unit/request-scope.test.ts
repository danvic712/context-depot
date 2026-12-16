import { describe, expect, test } from "bun:test";
import { classifyRequestError } from "../../src/lib/request-scope";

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

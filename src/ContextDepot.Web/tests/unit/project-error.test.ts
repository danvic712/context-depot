import { expect, test } from "bun:test";
import { projectFailure } from "../../src/features/spaces/project-error";

test("project edits distinguish a stale revision from invalid input, permission and transport errors", () => {
  const response = (status: number) =>
    projectFailure({ isAxiosError: true, response: { status } });
  expect(response(409)).toBe("projectConflict");
  expect(response(400)).toBe("projectInvalid");
  expect(response(403)).toBe("projectUnavailable");
  expect(response(404)).toBe("projectUnavailable");
  expect(projectFailure(new Error())).toBe("projectError");
});

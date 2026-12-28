import { expect, test } from "bun:test";

test("cold routes render immediately without i18n warnings or keys and recover after language fallback", async () => {
  const child = Bun.spawn([process.execPath, "tests/fixtures/cold-start.tsx"], {
    cwd: new URL("../../", import.meta.url).pathname,
    stdout: "pipe",
    stderr: "pipe",
  });
  const [output, errors, exitCode] = await Promise.all([
    new Response(child.stdout).text(),
    new Response(child.stderr).text(),
    child.exited,
  ]);
  if (exitCode !== 0) throw new Error(errors);
  expect(errors).not.toMatch(
    /react-i18next|NO_I18NEXT_INSTANCE|USE_T_BEFORE_READY/,
  );
  const { cold, pending, loaded } = JSON.parse(output);
  for (const html of [cold, pending]) {
    expect(html).toContain("spaces-page-skeleton");
    expect(html).toContain("workspace-list-panel");
    expect(html).toContain("settings-theme-options");
    expect(html).toContain("activity-route-skeleton");
    expect(html).not.toMatch(
      /spacesFilter|spacesSort|settingsSessionMemory|settingsInference|settingsAutoSave/,
    );
    expect(html).not.toContain("<button");
  }
  expect(loaded).toContain("Activity trace");
  expect(loaded).toContain("notes");
});

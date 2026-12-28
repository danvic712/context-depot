import { expect, test } from "bun:test";
import { gzipSync } from "node:zlib";
import { checkBundleBudget } from "../../scripts/bundle-budget";

function chunk(
  fileName: string,
  code: string,
  imports: string[] = [],
  isEntry = false,
) {
  return { fileName, code, imports, isEntry };
}

test("the initial budget follows static edges once and ignores lazy routes", () => {
  const entry = chunk("app.js", "entry", ["ui.js", "shared.js"], true);
  const ui = chunk("ui.js", "ui", ["shared.js"]);
  const shared = chunk("shared.js", "common", ["ui.js"]);
  const lazy = chunk("activity.js", "lazy", ["shared.js"]);
  expect(checkBundleBudget([entry, ui, shared, lazy])).toEqual([
    {
      entry: "app.js",
      bytes: 5,
      files: 3,
      routes: [],
      gzip: [entry, ui, shared].reduce(
        (total, item) => total + gzipSync(item.code).byteLength,
        0,
      ),
    },
  ]);
});

test("entry and lazy chunk budgets use UTF-8 bytes and accept the exact limits", () => {
  const entry = chunk("app.js", "界".repeat(83_333) + "x", [], true);
  const route = chunk("lazy.js", "x".repeat(500_000));
  expect(checkBundleBudget([entry, route])[0].bytes).toBe(250_000);
  expect(() =>
    checkBundleBudget([{ ...entry, code: entry.code + "x" }]),
  ).toThrow("app.js is 250001");
  expect(() =>
    checkBundleBudget([entry, { ...route, code: route.code + "x" }]),
  ).toThrow("lazy.js is 500001");
  expect(() => checkBundleBudget([route])).toThrow("No JavaScript entry");
});

function fixtureCode(length: number) {
  // Deterministic, poorly compressible ASCII that fits the individual file limit.
  let n = 37;
  return Array.from({ length }, () => {
    n = (Math.imul(n, 1664525) + 1013904223) >>> 0;
    return String.fromCharCode(32 + ((n >>> 16) % 95));
  }).join("");
}

test("the pinned Bun build accepts exactly 270 kB gzip and rejects one more byte", () => {
  // This fixture is calibrated for the pinned Bun runtime used by local and CI builds.
  const vendor = chunk("vendor.js", fixtureCode(324_727));
  const shared = chunk("shared.js", "main", [vendor.fileName]);
  const entry = chunk("app.js", "abcdefghijk", [shared.fileName], true);
  expect(checkBundleBudget([entry, shared, vendor])[0].gzip).toBe(270_000);
  expect(() =>
    checkBundleBudget([{ ...entry, code: entry.code + "l" }, shared, vendor]),
  ).toThrow("270001 gzip bytes");
});

test("a small entry cannot bypass the gzip budget by splitting static imports", () => {
  const vendor = chunk("vendor.js", fixtureCode(400_000));
  expect(() =>
    checkBundleBudget([chunk("small.js", "main", [], true), vendor]),
  ).not.toThrow();
  expect(() =>
    checkBundleBudget([chunk("small.js", "main", ["vendor.js"], true), vendor]),
  ).toThrow("270000");
});

test("cold routes add one language and the page but exclude unrelated dynamic features", () => {
  const lazy = (file: string, id: string, imports: string[] = []) => ({
    ...chunk(file, file, imports),
    facadeModuleId: id,
    isDynamicEntry: true,
  });
  const entry = chunk("app.js", "entry", ["shared.js"], true);
  const common = chunk("shared.js", "shared", ["app.js"]);
  const loader = lazy("loader.js", "/src/lib/translation-loader.ts");
  const zh = lazy("zh.js", "/locales/zh-CN/a.json");
  const en = lazy("en.js", "/locales/en-US/a.json");
  const extra = lazy("more.js", "/locales/en-US/b.json");
  const page = lazy("activity.js", "C:\\src\\pages\\activity\\Activity.tsx", [
    "shared.js",
    "table.js",
  ]);
  const table = chunk("table.js", "table");
  const included = [entry, common, loader, en, extra, page, table];
  const [report] = checkBundleBudget([
    ...included,
    zh,
    lazy("editor.js", "/src/features/editor/Editor.tsx"),
  ]);
  expect(report.files).toBe(2);
  expect(report.routes).toEqual([
    {
      page: "Activity",
      locale: "en-US",
      files: included.length,
      gzip: included.reduce(
        (total, item) => total + gzipSync(item.code).byteLength,
        0,
      ),
    },
  ]);
});

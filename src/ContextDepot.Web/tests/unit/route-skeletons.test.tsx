import { beforeAll, expect, test } from "bun:test";
import { Window } from "happy-dom";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import {
  AppLoading,
  RouteLoading,
} from "../../src/components/feedback/RouteFeedback";
import { initializeI18n } from "../../src/lib/i18n";

import { readMessages } from "../fixtures/read-messages";

beforeAll(() => initializeI18n("en", readMessages));

function render(pathname: string, search = "", initial = true) {
  const doc = new Window().document;
  const Loading = initial ? AppLoading : RouteLoading;
  doc.body.innerHTML = renderToStaticMarkup(
    <MemoryRouter>
      <Loading pathname={pathname} search={search} />
    </MemoryRouter>,
  );
  return doc.body;
}

test("directory skeleton keeps tree gutters, applied chips and an inert pager", () => {
  const initial = render("/spaces");
  expect(initial.querySelectorAll(".workspace-tree-line")).toHaveLength(12);
  const filtered = render("/spaces", "?q=notes&contents=contexts&updated=7");
  expect(filtered.querySelectorAll(".workspace-tree-line")).toHaveLength(0);
  expect(filtered.querySelectorAll(".workspace-row-skeleton")).toHaveLength(12);
  expect(
    filtered.querySelectorAll(".space-filter-chips [data-slot=badge]"),
  ).toHaveLength(3);
  expect(filtered.querySelector(".space-filter-chips")?.textContent).toContain(
    "notes",
  );
  expect(
    filtered.querySelector(".space-directory-footer .pagination-size-skeleton"),
  ).toBeTruthy();
  expect(filtered.querySelector(".space-directory-footer button")).toBeNull();
});

test.each([
  ["/settings", ".settings-session-memory-toggle", 10],
  ["/spaces/sample", ".space-knowledge-row-skeleton", 12],
  ["/spaces/sample/children", ".workspace-row-skeleton", 12],
  ["/activity", ".activity-ledger-placeholder .activity-trace-row", 3],
] as const)(
  "startup and route navigation share synchronous loading geometry for %s",
  (path, selector, count) => {
    for (const initial of [true, false]) {
      const body = render(path, "", initial);
      expect(body.querySelector("[role=status]")).toBeTruthy();
      expect(body.querySelectorAll(selector)).toHaveLength(count);
      expect(body.querySelector(selector + " .skeleton")).toBeTruthy();
      if (path === "/settings") {
        expect(body.querySelector(".settings button")).toBeNull();
        expect(
          body.querySelectorAll(".settings-theme-options .theme-preview"),
        ).toHaveLength(3);
        expect(
          body.querySelectorAll(
            ".settings-language-options [data-slot=toggle-group-item]",
          ),
        ).toHaveLength(2);
        expect(
          body.querySelector(".settings-layout")?.hasAttribute("inert"),
        ).toBe(true);
      } else
        expect(
          body.querySelector(".pagination-navigation-skeleton"),
        ).toBeTruthy();
    }
  },
);

test("ordinary placeholders breathe twice only when motion, contrast and color preferences permit", async () => {
  const window = new Window();
  const style = window.document.createElement("style");
  style.textContent = await Bun.file(
    new URL("../../src/styles/skeleton.css", import.meta.url),
  ).text();
  window.document.head.append(style);
  const animations = [];
  for (const rule of style.sheet!.cssRules) {
    if (rule instanceof window.CSSStyleRule) {
      expect(rule.style.getPropertyValue("animation")).toBe("");
    }
    if (!(rule instanceof window.CSSMediaRule)) continue;
    for (const child of rule.cssRules) {
      if (!(child instanceof window.CSSStyleRule)) continue;
      const animation = child.style.getPropertyValue("animation");
      if (animation)
        animations.push({
          selectors: child.selectorText
            .split(",")
            .map((selector) => selector.trim()),
          media: rule.conditionText.split(" and "),
          animation,
        });
    }
  }
  expect(animations).toEqual([
    {
      selectors: [".skeleton", ".settings-placeholder-text"],
      media: [
        "(prefers-reduced-motion: no-preference)",
        "(prefers-contrast: no-preference)",
        "(forced-colors: none)",
      ],
      animation: "skeleton-breathe 2s ease-in-out 360ms 2",
    },
  ]);
});

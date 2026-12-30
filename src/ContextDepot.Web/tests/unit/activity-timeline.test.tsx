import {
  CaptureDetail,
  CaptureRounds,
} from "../../src/features/activity/CaptureDetail";
import { expect, spyOn, test } from "bun:test";
import * as sheet from "../../src/features/activity/ActivityDetailSheet";
import type { AxiosAdapter } from "axios";
import { Window } from "happy-dom";
import { act, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter, useNavigate, useLocation } from "react-router";
import { ActivityCoverageNotice } from "../../src/features/activity/ActivityCoverageNotice";
import {
  ActivityResultsSkeleton,
  CaptureRoundsSkeleton,
} from "../../src/features/activity/activity-skeletons";
import { ActivityListPagination } from "../../src/features/activity/ActivityListPagination";
import { useActivityPager } from "../../src/features/activity/use-activity-pager";
import Activity from "../../src/pages/activity/Activity";
import { httpClient } from "../../src/lib/http-client";
import { changeLanguage, initializeI18n } from "../../src/lib/i18n";

const identity = {
  traceId: "0123456789abcdef0123456789abcdef",
  spanId: "1234567890abcdef",
};
const id = "019ae000-0000-7000-8000-000000000001";
const dates = { fromDay: "2026-11-23", toDay: "2026-11-30" };
const filters = { toolName: "document_get", outcome: "succeeded" };
const timestamp = "2026-11-29T09:00:00Z";
const call = {
  ...identity,
  ...filters,
  startedAt: timestamp,
  durationMs: 1,
  accessKey: { id, label: null },
  agentSource: null,
};
const callPath = `/agent-calls/${identity.traceId}/${identity.spanId}`;
const timeZone = new Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";

function response({ url, params }: Parameters<AxiosAdapter>[0]) {
  switch (url) {
    case "/agent-calls/availability":
      return {
        currentDayUtc: "2026-11-29",
        currentDay: "2026-11-29",
        toolNames: [filters.toolName],
        collectionEnabled: true,
      };
    case "/settings/access-keys":
      return { items: [], workspaces: [] };
    case "/agent-calls":
      return {
        items: [call],
        totalCount: 1,
        page: params.page,
        pageSize: params.pageSize,
        asOf: timestamp,
        coverage: {
          status: "complete",
          effectiveFrom: null,
          effectiveTo: null,
          reasons: [],
        },
      };
    case callPath:
      return { ...call, errorCategory: null };
    case `${callPath}/deliveries`:
      return {
        items: [
          {
            ...identity,
            eventIndex: params.page - 1,
            servedAt: timestamp,
            toolName: filters.toolName,
            presentation: "fullDocument",
            knowledge: {
              type: "document",
              id,
              title: `Returned document ${params.page}`,
              workspace: { id, path: null, label: "Test space" },
            },
            versions: [{ kind: "unknown", contentHash: null }],
          },
        ],
        totalCount: params.pageSize + 1,
        page: params.page,
        pageSize: params.pageSize,
      };
    default:
      throw new Error(`Unexpected request to ${url}`);
  }
}

test("ActivityResultsSkeleton mirrors call rows and announces loading", () => {
  const markup = renderToStaticMarkup(
    <ActivityResultsSkeleton label="Loading calls" />,
  );
  expect(markup).toContain('role="status" aria-label="Loading calls"');
  const document = new Window().document;
  document.body.innerHTML = markup;
  const surface = document.querySelector(".activity-record-surface");
  expect(
    surface?.querySelectorAll(".activity-day-items > .activity-trace-entry"),
  ).toHaveLength(3);
  expect(surface?.querySelector(".activity-day-tile")).not.toBeNull();
  expect(surface?.querySelector(".activity-list-pagination")).not.toBeNull();
});

test.each([true, false])(
  "a pending round reserves its layout without exposing a disclosure (inSheet=%s)",
  (inSheet) => {
    const document = new Window().document;
    document.body.innerHTML = renderToStaticMarkup(
      <CaptureRoundsSkeleton label="Loading turns" inSheet={inSheet} />,
    );
    const group = document.querySelector(
      '[role="status"][aria-label="Loading turns"]',
    );
    expect(group?.getAttribute("data-inline")).toBe(String(inSheet));
    expect(
      group?.querySelectorAll("ol[aria-hidden=true] .capture-round"),
    ).toHaveLength(1);
    expect(
      group?.querySelector("button, [tabindex], [aria-expanded]"),
    ).toBeNull();
    expect(Boolean(group?.querySelector(".capture-retention"))).toBe(inSheet);
  },
);

async function withActivity(
  testActivity: (fixture: {
    container: HTMLElement;
    window: Window;
    requests: Parameters<AxiosAdapter>[0][];
    query: (selector: string) => HTMLElement;
  }) => Promise<void>,
  respond: AxiosAdapter = async (config) => ({
    config,
    status: 200,
    statusText: "OK",
    headers: {},
    data: response(config),
  }),
  content: ReactNode = <Activity />,
) {
  await initializeI18n("en", async () =>
    Object.assign(
      {},
      ...(await Promise.all(
        ["activity-log", "ui-states"].map((name) =>
          Bun.file(
            new URL(`../../../../locales/en-US/${name}.json`, import.meta.url),
          ).json(),
        ),
      )),
    ),
  );
  const window = new Window({ url: "http://localhost/activity" });
  const globals = new Map<string, PropertyDescriptor | undefined>();
  for (const [key, value] of Object.entries({
    window,
    document: window.document,
    navigator: window.navigator,
    HTMLElement: window.HTMLElement,
    ResizeObserver: window.ResizeObserver,
    HTMLButtonElement: window.HTMLButtonElement,
    HTMLFormElement: window.HTMLFormElement,
    requestAnimationFrame: window.requestAnimationFrame.bind(window),
    cancelAnimationFrame: window.cancelAnimationFrame.bind(window),
    Node: window.Node,
    Event: window.Event,
    getComputedStyle: window.getComputedStyle.bind(window),
    IS_REACT_ACT_ENVIRONMENT: true,
  })) {
    globals.set(key, Object.getOwnPropertyDescriptor(globalThis, key));
    Object.defineProperty(globalThis, key, { configurable: true, value });
  }
  const requests: Parameters<AxiosAdapter>[0][] = [];
  const originalAdapter = httpClient.defaults.adapter;
  httpClient.defaults.adapter = async (config) => {
    requests.push(config);
    return respond(config);
  };
  const container = document.createElement("div");
  document.body.append(container);
  const root = createRoot(container);
  const query = (selector: string) =>
    document.querySelector<HTMLElement>(selector)!;
  try {
    await act(() =>
      root.render(
        <MemoryRouter
          initialEntries={[
            {
              pathname: "/activity",
              state: {
                activityQuery: {
                  tab: "knowledge",
                  dates,
                  filters,
                  selection: { type: "document", id },
                  version: "unknown",
                },
              },
            },
          ]}
        >
          {content}
        </MemoryRouter>,
      ),
    );
    await testActivity({ container, window, requests, query });
  } finally {
    await act(() => root.unmount());
    container.remove();
    httpClient.defaults.adapter = originalAdapter;
    for (const [key, descriptor] of globals) {
      if (descriptor) Object.defineProperty(globalThis, key, descriptor);
      else Reflect.deleteProperty(globalThis, key);
    }
    void window.happyDOM.close();
  }
}

test("availability and calls hand off the same ledger layout without duplicate actions", async () => {
  const metadata = Promise.withResolvers<void>();
  const calls = Promise.withResolvers<void>();
  await withActivity(
    async ({ container, query }) => {
      const bar = query(".activity-tab-bar");
      expect(query(".activity-refresh .skeleton")).toBeTruthy();
      expect(query(".activity-refresh button")).toBeNull();
      expect(query(".activity-filter-row .skeleton")).toBeTruthy();
      expect(query(".activity-ledger-placeholder button")).toBeNull();
      await act(async () => metadata.resolve());
      expect(query(".activity-tab-bar")).toBe(bar);
      expect(query(".activity-query")).toBeTruthy();
      expect(query(".activity-refresh-action")).toBeNull();
      expect(query(".activity-refresh button").getAttribute("aria-busy")).toBe(
        "true",
      );
      expect(
        container.querySelectorAll(".activity-ledger-placeholder"),
      ).toHaveLength(1);
      await act(async () => calls.resolve());
      expect(query(".activity-record-surface .skeleton")).toBeNull();
      expect(query(".activity-refresh .skeleton")).toBeNull();
      expect(query("button.activity-trace-row")).toBeTruthy();
    },
    async (config) => {
      if (config.url === "/agent-calls/availability") await metadata.promise;
      if (config.url === "/agent-calls") await calls.promise;
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: response(config),
      };
    },
  );
});

test("the call drawer replaces the decision placeholder with a non-navigable historical result", async () => {
  const capture = Promise.withResolvers<void>();
  await withActivity(
    async ({ query, container }) => {
      const placeholder = query('.capture-detail[role="status"]');
      expect(placeholder.getAttribute("aria-label")).toBe(
        "Loading capture result",
      );
      expect(
        placeholder.querySelectorAll(".activity-fact-placeholder"),
      ).toHaveLength(4);
      expect(placeholder.querySelector("button")).toBeNull();
      expect(query(".activity-sheet-actions .skeleton")).toBeTruthy();
      await act(async () => capture.resolve());
      expect(query(".skeleton")).toBeNull();
      expect(container.textContent).toContain("Historical result");
      expect(container.textContent).not.toContain("View session");
    },
    async (config) => {
      await capture.promise;
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: {
          state: "final",
          result: {
            status: "failed",
            reason: "retry_exhausted",
            completedAt: timestamp,
          },
        },
      };
    },
    <CaptureDetail target={identity} />,
  );
});

test("search submits the current call filters again", async () => {
  await withActivity(async ({ query, requests }) => {
    const calls = () => requests.filter(({ url }) => url === "/agent-calls");
    const form = query('form[aria-label="Call filters"]');
    const initial = calls().map(({ params }) => params);
    expect(initial).toEqual([
      { ...dates, ...filters, timeZone, page: 1, pageSize: 12 },
    ]);

    await act(() => form.querySelector('button[type="submit"]')!.click());

    expect(calls().map(({ params }) => params)).toEqual([
      ...initial,
      ...initial,
    ]);
  });
});

test("search reloads the displayed page after paging fails", async () => {
  await withActivity(
    async ({ query, requests }) => {
      const pages = () =>
        requests
          .filter((r) => r.url === "/agent-calls")
          .map((r) => r.params.page);

      await act(() => query('button[aria-label="Next"]').click());
      expect(query(".request-feedback").textContent).toContain(
        "You’re viewing the last loaded content.",
      );
      await act(() => query(".request-feedback button").click());
      expect(pages()).toEqual([1, 2, 2]);

      await act(() => query('.activity-query button[type="submit"]').click());
      expect(pages()).toEqual([1, 2, 2, 1]);
      expect(query(".request-feedback")).toBeNull();
    },
    async (config) => {
      if (config.url === "/agent-calls" && config.params.page === 2) {
        throw new Error("Page unavailable");
      }
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data:
          config.url === "/agent-calls"
            ? { ...response(config), totalCount: 24 }
            : response(config),
      };
    },
  );
});

test("offers retry when searching again after an empty call result fails", async () => {
  let count = 0;
  await withActivity(
    async ({ query }) => {
      expect(query(".activity-call-results").textContent).toContain(
        "No matching records",
      );
      expect(query(".request-feedback")).toBeNull();

      await act(() => query('.activity-query button[type="submit"]').click());
      expect(query(".request-feedback")?.textContent).toContain(
        "You’re viewing the last loaded content.",
      );
      expect(query(".activity-call-results").textContent).toContain(
        "No matching records",
      );

      await act(() => query(".request-feedback button").click());
      expect(count).toBe(3);
      expect(query(".request-feedback")).toBeNull();
      expect(query(".activity-call-results").textContent).toContain(
        "Read a document",
      );
    },
    async (config) => {
      const callRequest = config.url === "/agent-calls" ? ++count : 0;
      if (callRequest === 2) throw new Error("Search unavailable");
      const data = response(config);
      return {
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: callRequest === 1 ? { ...data, items: [], totalCount: 0 } : data,
      };
    },
  );
});

test("shows no matches for filtered empty results with unknown coverage and clears only filters", async () => {
  await withActivity(
    async ({ container, query, requests }) => {
      const results = query(".activity-call-results");
      expect(results.textContent).toContain("No matching records");
      expect(container.querySelector(".activity-coverage-status")).toBeNull();
      expect(query(".activity-collect").textContent).toContain(
        "Collection enabled",
      );
      expect(query(".activity-collect a").getAttribute("href")).toBe(
        "/settings#activity-records",
      );
      const clear = [...results.querySelectorAll("button")].find(
        (button) => button.textContent === "Clear call filters",
      );
      expect(clear).toBeDefined();
      await act(() => clear!.click());
      expect(
        requests.filter(({ url }) => url === "/agent-calls").at(-1)?.params,
      ).toEqual({
        ...dates,
        timeZone,
        page: 1,
        pageSize: 12,
      });
      expect(query(".activity-call-results").textContent).toContain(
        "No activity was found for this date range",
      );
    },
    async (config) => ({
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data:
        config.url === "/agent-calls"
          ? {
              ...response(config),
              items: [],
              totalCount: 0,
              coverage: {
                status: "unknown",
                effectiveFrom: null,
                effectiveTo: null,
                reasons: ["coverageUnknown"],
              },
            }
          : response(config),
    }),
  );
});

test("shows confirmed gaps even when continuous coverage cannot be verified", async () => {
  await withActivity(async () => {
    const coverage = { effectiveFrom: null, effectiveTo: null };
    for (const reason of [
      "collectionDisabled",
      "beforeCollection",
      "knownGap",
    ] as const) {
      expect(
        renderToStaticMarkup(
          <ActivityCoverageNotice
            coverage={{
              ...coverage,
              status: "unknown",
              reasons: [reason, "coverageUnknown"],
            }}
          />,
        ),
      ).toContain("Some of this period was not recorded");
    }
    expect(
      renderToStaticMarkup(
        <ActivityCoverageNotice
          coverage={{
            ...coverage,
            status: "disabled",
            reasons: ["collectionDisabled"],
          }}
        />,
      ),
    ).toContain("No collection in this range");
  });
});

test("keeps committed rows, page position and size focus while a new size loads or fails", async () => {
  let rejectPage: (error: Error) => void = () => {};
  const requests: number[] = [];
  const positions = new Map();
  async function load(page: number, pageSize: number) {
    requests.push(pageSize);
    if (requests.length === 2) {
      await new Promise<never>((_, reject) => {
        rejectPage = reject;
      });
    }
    return { page, pageSize, totalCount: 48, items: [`Rows for ${pageSize}`] };
  }
  function Pager() {
    const pager = useActivityPager("test", load, positions);
    if (!pager.shown) return null;
    const { items, page, pageSize, totalCount } = pager.shown;
    return (
      <form aria-busy={pager.loading}>
        <p>{items.join(", ")}</p>
        <button type="button" onClick={() => pager.setPageSize(24)}>
          Request 24 rows
        </button>
        <ActivityListPagination
          page={page}
          pageSize={pageSize}
          totalCount={totalCount}
          itemCount={items.length}
          loading={pager.loading}
          onPageChange={pager.go}
          onPageSizeChange={pager.setPageSize}
          error={pager.error}
          errorTitle="Unavailable"
          onRetry={pager.retry}
        />
      </form>
    );
  }
  await withActivity(
    async ({ query }) => {
      const results = query("form");
      const size = results.querySelector<HTMLButtonElement>("[role=combobox]")!;
      size.focus();
      await act(() => query('form button[type="button"]').click());
      expect(requests).toEqual([12, 24]);
      expect(results.isConnected).toBe(true);
      expect(results.getAttribute("aria-busy")).toBe("true");
      expect(results.textContent).toContain("Rows for 12");
      expect(positions.get("test")).toMatchObject({ page: 1, pageSize: 12 });
      expect(size.disabled).toBe(false);
      expect(document.activeElement === size).toBe(true);
      await act(() => rejectPage(new Error("Unavailable")));
      expect(results.getAttribute("aria-busy")).toBe("false");
      expect(results.textContent).toContain("Rows for 12");
      const retry = query(".request-feedback button");
      expect(retry).not.toBeNull();
      await act(() => retry.click());
      expect(requests).toEqual([12, 24, 24]);
      expect(results.textContent).toContain("Rows for 24");
      expect(positions.get("test")).toMatchObject({ page: 1, pageSize: 24 });
    },
    undefined,
    <Pager />,
  );
});

test("describes context activity as an operation assessment in both languages", async () => {
  for (const [locale, title, description] of [
    [
      "en-US",
      "Assess a completed operation",
      "Assess the reported outcome of an operation without searching or saving knowledge.",
    ],
    ["zh-CN", "评估已完成的操作", "评估操作报告的结果，不检索或保存知识。"],
  ]) {
    const { activity } = await Bun.file(
      new URL(
        `../../../../locales/${locale}/activity-log.json`,
        import.meta.url,
      ),
    ).json();
    expect(activity.calls.operations.context_activity).toBe(title);
    expect(activity.calls.operationDescriptions.context_activity).toBe(
      description,
    );
  }
});

test("ignores legacy knowledge scopes and keeps inline returns, pagination and full call navigation", async () => {
  await withActivity(async ({ container, requests, query }) => {
    const expectReturns = (element: HTMLElement, page: number) => {
      expect(element.textContent).toContain(`Returned document ${page}`);
      expect(element.textContent).toContain("Unknown version");
      expect(
        element.querySelector(".activity-return-events :is(button, a)"),
      ).toBeNull();
    };
    expect(requests.find(({ url }) => url === "/agent-calls")?.params).toEqual({
      ...dates,
      ...filters,
      timeZone,
      page: 1,
      pageSize: 12,
    });
    expect(requests.some(({ url }) => url?.endsWith("/deliveries"))).toBe(
      false,
    );
    const activityRow = query("button.activity-trace-row");
    expect(
      activityRow.querySelector(".activity-operation-title")?.textContent,
    ).toBe("Read a document");
    expect(
      activityRow.querySelector(".activity-operation-description")?.textContent,
    ).toBe("Open a document and view its contents.");
    expect(
      activityRow.querySelector(".activity-operation-meta code")?.textContent,
    ).toBe("document_get");
    await act(async () =>
      changeLanguage("zh", async () =>
        Object.assign(
          {},
          ...(await Promise.all(
            ["activity-log", "ui-states"].map((name) =>
              Bun.file(
                new URL(
                  `../../../../locales/zh-CN/${name}.json`,
                  import.meta.url,
                ),
              ).json(),
            ),
          )),
        ),
      ),
    );
    expect(
      activityRow.querySelector(".activity-operation-title")?.textContent,
    ).toBe("读取文档");
    expect(
      activityRow.querySelector(".activity-operation-description")?.textContent,
    ).toBe("打开一份文档并查看其中的内容。");
    await act(async () => changeLanguage("en"));
    expect(container.textContent).not.toContain("Filter by knowledge");
    expect(container.textContent).not.toContain("Knowledge usage statistics");

    await act(() => query("button.activity-trace-row").click());
    const expanded = query(".activity-trace-expansion");
    expectReturns(expanded, 1);
    await act(() =>
      expanded.querySelector<HTMLButtonElement>('[aria-label="Next"]')!.click(),
    );
    expectReturns(expanded, 2);

    expect(Boolean(expanded.querySelector('a[aria-haspopup="dialog"]'))).toBe(
      false,
    );
    const fullCall = expanded.querySelector<HTMLButtonElement>(
      'button[aria-haspopup="dialog"]',
    )!;
    expect(fullCall.textContent).toContain("View full call");
    expect(fullCall.textContent).not.toContain(
      "Find information related to the current content in the knowledge base.",
    );
    await act(() => fullCall.click());
    expect(requests.at(-1)?.url).toBe(callPath);
    expect(requests.some(({ url }) => url?.startsWith("/knowledge/"))).toBe(
      false,
    );
  });
});

test("a known capture row starts both detail reads before the call responds and does not reload the outcome", async () => {
  // Happy DOM does not mount the Radix portal. Keep the real detail body and its request lifecycle.
  const inline = spyOn(sheet, "ActivityDetailSheet").mockImplementation(
    ({ children }) => <>{children}</>,
  );
  const gate = Promise.withResolvers<void>();
  const captureCall = {
    ...call,
    toolName: "session_capture",
    errorCategory: null,
  };
  try {
    await withActivity(
      async ({ query, requests, container }) => {
        await act(() => query(".activity-detail-trigger").click());
        const reads = () =>
          requests.filter((r) => r.url?.startsWith(callPath)).map((r) => r.url);
        expect(reads().sort()).toEqual([callPath, callPath + "/capture"]);
        expect(container.textContent).toContain("Historical result");
        await act(async () => {
          gate.resolve();
          await gate.promise;
        });
        expect(query(".activity-call-summary").textContent).toContain(
          "session_capture",
        );
        expect(reads()).toHaveLength(2);
      },
      async (config) => {
        if (config.url === callPath) await gate.promise;
        const data =
          config.url === callPath
            ? captureCall
            : config.url === callPath + "/capture"
              ? { state: "final", result: { status: "empty" } }
              : config.url === "/agent-calls"
                ? { ...response(config), items: [captureCall] }
                : response(config);
        return { config, status: 200, statusText: "OK", headers: {}, data };
      },
    );
  } finally {
    gate.resolve();
    inline.mockRestore();
  }
});

test("expired capture still explains conflict inside the call without requesting a live session", async () => {
  await withActivity(
    async ({ container, requests }) => {
      expect(container.textContent).toContain("Historical result");
      expect(container.textContent).toContain("Knowledge conflict");
      expect(container.textContent).not.toContain("View session");
      expect(
        container.querySelector(
          '.activity-sheet-body + [data-slot="sheet-footer"] button[aria-label="Refresh"]',
        ),
      ).toBeTruthy();
      expect(requests.map((r) => r.url)).toEqual([callPath + "/capture"]);
    },
    async (config) => ({
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: {
        state: "final",
        asOf: timestamp,
        result: {
          status: "noneAccepted",
          candidates: [{ index: 0, outcome: "skipped", reason: "conflict" }],
        },
      },
    }),
    <CaptureDetail target={identity} />,
  );
});

test("opening a call's matching round adds processing facts without repeating the decision", async () => {
  const result = {
    status: "failed",
    reason: "retry_exhausted",
    completedAt: "2026-11-29T09:01:00Z",
  };
  const turn = {
    turnRef: "ref",
    workspaceLabel: "Vault",
    receivedAt: timestamp,
    phases: ["user", "assistant"],
    matched: true,
    result,
  };
  await withActivity(
    async ({ container, query }) => {
      const checkDecision = () => {
        const text = container.textContent ?? "";
        for (const value of [
          "Processing failed",
          "Retry limit reached",
          "Vault",
        ]) {
          expect(text.split(value)).toHaveLength(2);
        }
      };
      checkDecision();
      const footer = () =>
        query('.activity-sheet-body + [data-slot="sheet-footer"]');
      expect(footer().querySelector('[aria-label="Refresh"]')).toBeTruthy();
      expect(footer().textContent).toContain("View session");
      expect(query(".activity-sheet-body").textContent).not.toContain(
        "View session",
      );
      await act(() =>
        [...footer().querySelectorAll("button")]
          .find((b) => b.textContent?.includes("View session"))!
          .click(),
      );
      expect(footer().textContent).toContain("Back to call");
      expect(footer().textContent).not.toContain("View session");
      const trigger = query("button.capture-round");
      expect(trigger.getAttribute("aria-expanded")).toBe("true");
      checkDecision();
      expect(container.querySelectorAll("time[datetime]")).toHaveLength(1);
      expect(container.textContent).toContain("Completed");
      expect(container.textContent).toContain("Received messages");
      await act(() => trigger.click());
      expect(trigger.getAttribute("aria-expanded")).toBe("false");
      // Radix keeps the exiting content mounted until animationend.
      const disclosure = query(".activity-disclosure");
      expect(disclosure.hasAttribute("inert")).toBe(true);
      expect(
        container.querySelector(
          ".activity-disclosure:not([inert]) .capture-detail",
        ),
      ).toBeNull();
      checkDecision();
      await act(() => trigger.click());
      expect(disclosure.hasAttribute("inert")).toBe(false);
      expect(container.textContent).toContain("Completed");
      checkDecision();
    },
    async (config) => ({
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: config.url?.endsWith("/turns")
        ? {
            enabled: true,
            focusIndex: 0,
            asOf: timestamp,
            currentDay: "2026-11-29",
            retentionHours: 24,
            data: { page: 1, pageSize: 12, totalCount: 1, items: [turn] },
          }
        : {
            state: "final",
            result,
            turn,
            turnRef: turn.turnRef,
            sessionRef: "session",
          },
    }),
    <CaptureDetail target={identity} />,
  );
});

test("the turn drawer keeps refresh and related calls outside its scrolling content", async () => {
  let opened = false;
  const result = { status: "waitingAssistant" };
  await withActivity(
    async ({ query, requests }) => {
      const footer = query('.activity-sheet-body + [data-slot="sheet-footer"]');
      expect(query(".activity-sheet-body").querySelector("button")).toBeNull();
      const refresh = footer.querySelector<HTMLButtonElement>(
        'button[aria-label="Refresh"]',
      )!;
      await act(() => refresh.click());
      expect(requests.map((request) => request.url)).toEqual([
        "/activity/capture-sessions/turn",
        "/activity/capture-sessions/turn",
      ]);
      const related = [...footer.querySelectorAll("button")].find((button) =>
        button.textContent?.includes("View calls in this period"),
      )!;
      await act(() => related.click());
      expect(opened).toBe(true);
    },
    async (config) => ({
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: {
        state: "linked",
        result,
        turn: {
          turnRef: "ref",
          receivedAt: timestamp,
          phases: ["user"],
          matched: false,
          result,
        },
      },
    }),
    <CaptureDetail
      target="ref"
      onRelated={() => {
        opened = true;
      }}
    />,
  );
});

test.each(["single", "mixed", "shared"])(
  "the turn drawer renders each reason once for %s candidate outcomes",
  async (mode) => {
    const mixed = mode === "mixed";
    const candidates = [{ index: 0, outcome: "skipped", reason: "conflict" }];
    if (mixed)
      candidates.push({
        index: 1,
        outcome: "rejected",
        reason: "invalid_evidence",
      });
    if (mode === "shared") candidates.push({ ...candidates[0], index: 1 });
    const result = {
      status: "noneAccepted",
      reason: mode === "shared" ? undefined : "conflict",
      candidates,
    };
    await withActivity(
      async ({ container }) => {
        expect(container.textContent?.split("Knowledge conflict")).toHaveLength(
          2,
        );
        expect(
          container.querySelectorAll(".capture-candidates li"),
        ).toHaveLength(candidates.length);
        expect(container.textContent).toContain("Skipped");
        expect(
          container.querySelector(".capture-decision")?.textContent,
        ).toContain(`${candidates.length} excluded`);
        if (mixed) {
          expect(container.textContent).toContain("Rejected");
          expect(container.textContent).toContain("Invalid evidence or format");
        }
      },
      async (config) => ({
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: {
          state: "linked",
          result,
          turn: {
            turnRef: "ref",
            receivedAt: timestamp,
            phases: ["user", "assistant"],
            matched: false,
            result,
          },
        },
      }),
      <CaptureDetail target="ref" />,
    );
  },
);

function BrowserBack() {
  const navigate = useNavigate();
  return (
    <button type="button" onClick={() => void navigate(-1)}>
      History back
    </button>
  );
}

test.each(["Back to call", "History back"])(
  "rechecks capture permissions on %s",
  async (back) => {
    let revoked = false;
    const turn = {
      turnRef: "turn",
      receivedAt: timestamp,
      phases: ["user", "assistant"],
      matched: false,
      result: { status: "created", createdCount: 1 },
    };
    await withActivity(
      async ({ container, requests }) => {
        function click(label: string) {
          return act(() =>
            [...container.querySelectorAll("button")]
              .find((b) => b.textContent?.includes(label))!
              .click(),
          );
        }
        expect(container.textContent).toContain("Queued");
        await click("View session");
        expect(container.textContent).toContain("1 created");
        revoked = true;
        const before = requests.length;
        await click(back);
        expect(requests.slice(before).map((r) => r.url)).toEqual([
          callPath + "/capture",
        ]);
        expect(container.textContent).not.toContain("Queued");
        expect(container.textContent).not.toContain("1 created");
        expect(container.textContent).toContain("No result is available");
      },
      async (config) => ({
        config,
        status: 200,
        statusText: "OK",
        headers: {},
        data: config.url?.endsWith("/turns")
          ? {
              enabled: true,
              focusIndex: 0,
              asOf: timestamp,
              currentDay: "2026-11-29",
              retentionHours: 24,
              data: { page: 1, pageSize: 12, totalCount: 1, items: [turn] },
            }
          : revoked
            ? { state: "unavailable" }
            : {
                state: "linked",
                result: { status: "queued" },
                turnRef: "turn",
                sessionRef: "session",
              },
      }),
      <>
        <BrowserBack />
        <CaptureDetail target={identity} />
      </>,
    );
  },
);

test.each(["final", "unavailable", "missingTurns"])(
  "a lost session restores the call and its refresh action (%s)",
  async (mode) => {
    let reads = 0;
    const notice = "Session details are no longer available";
    await withActivity(
      async ({ container, query }) => {
        await act(() =>
          [...container.querySelectorAll("button")]
            .find((b) => b.textContent?.includes("View session"))!
            .click(),
        );
        expect(container.textContent).toContain(notice);
        expect(container.textContent).not.toContain("Back to call");
        expect(container.textContent).not.toContain("Queued");
        expect(container.textContent).not.toContain("View session");
        if (mode === "unavailable") {
          expect(container.textContent).toContain("No result is available");
          expect(container.textContent).not.toContain("Historical result");
        } else {
          expect(container.textContent).toContain("Historical result");
          expect(container.textContent).toContain("Retry limit reached");
        }
        expect(reads).toBe(3);
        await act(() => query('button[aria-label="Refresh"]').click());
        expect(reads).toBe(4);
        expect(container.textContent).not.toContain(notice);
      },
      async (config) => {
        if (config.url?.endsWith("/turns"))
          throw { isAxiosError: true, response: { status: 404 } };
        reads++;
        return {
          config,
          status: 200,
          statusText: "OK",
          headers: {},
          data:
            reads === 1 || (mode === "missingTurns" && reads === 2)
              ? {
                  state: "linked",
                  result: { status: "queued" },
                  turnRef: "turn",
                  sessionRef: "session",
                }
              : mode === "unavailable"
                ? { state: "unavailable" }
                : {
                    state: "final",
                    result: { status: "failed", reason: "retry_exhausted" },
                  },
        };
      },
      <CaptureDetail target={identity} />,
    );
  },
);

const capturedSession = {
  sessionRef: "opaque",
  source: "codex",
  lastTurnAt: new Date(2026, 10, 29, 12).toISOString(),
  workspaceCount: 1,
  workspaceLabel: "Vault",
  hasUnbound: false,
  turnCount: 1,
  createdCount: 0,
  reusedCount: 0,
  exclusionCount: 1,
  statusCounts: { noneAccepted: 1 },
  reason: "conflict",
};

function switchActivityTab(container: HTMLElement, name: string) {
  const button = [...container.querySelectorAll('[role="tab"]')].find(
    (tab) => tab.textContent === name,
  )!;
  return act(() => {
    button.dispatchEvent(
      new window.KeyboardEvent("keydown", { bubbles: true, key: "Enter" }),
    );
  });
}

function captureAdapter(
  load: () => Promise<typeof capturedSession>,
): AxiosAdapter {
  return async (config) => ({
    config,
    headers: {},
    status: 200,
    statusText: "OK",
    data:
      config.url === "/activity/capture-sessions"
        ? {
            enabled: true,
            asOf: timestamp,
            currentDay: "2026-11-29",
            retentionHours: 24,
            data: {
              page: 1,
              pageSize: 12,
              totalCount: 1,
              items: [await load()],
            },
          }
        : response(config),
  });
}

test.each(["Tool calls", "Session capture"])(
  "%s shows inclusive dates and opens each calendar independently without submitting",
  async (tab) => {
    await withActivity(
      async ({ container, query, requests }) => {
        const captures = tab === "Session capture";
        if (captures) await switchActivityTab(container, tab);
        const endpoint = captures
          ? "/activity/capture-sessions"
          : "/agent-calls";
        const searches = () => requests.filter(({ url }) => url === endpoint);
        const initial = searches().length;
        const start = query('button[aria-label^="Start date:"]');
        const end = query('button[aria-label^="End date:"]');
        for (const [button, day] of [
          [start, captures ? "29" : "23"],
          [end, "29"],
        ] as const) {
          const display = `Nov ${day}, 2026`;
          expect(button.querySelector("time")?.getAttribute("datetime")).toBe(
            `2026-11-${day}`,
          );
          expect(button.textContent).toContain(display);
          expect(button.getAttribute("aria-label")).toContain(display);
        }
        await act(() => start.click());
        expect(start.getAttribute("aria-expanded")).toBe("true");
        expect(end.getAttribute("aria-expanded")).toBe("false");
        await act(() => end.click());
        expect(start.getAttribute("aria-expanded")).toBe("false");
        expect(end.getAttribute("aria-expanded")).toBe("true");
        await act(() => end.click());
        expect(end.getAttribute("aria-expanded")).toBe("false");
        expect(searches()).toHaveLength(initial);
      },
      captureAdapter(async () => capturedSession),
    );
  },
);

test("a pending tab keeps its controls and a late response cannot replace the active ledger", async () => {
  let finish!: () => void;
  const delayed = new Promise<void>((resolve) => {
    finish = resolve;
  });
  let request = 0;
  await withActivity(
    async ({ container, query, requests }) => {
      const heading = query(".page-heading h1");
      const bar = query(".activity-tab-bar");
      await switchActivityTab(container, "Session capture");
      expect(query(".page-heading h1")).toBe(heading);
      expect(query(".activity-tab-bar")).toBe(bar);
      expect(query('[role="tablist"]').dataset.indicatorVisible).toBe("true");
      expect(
        query('[role="tab"][aria-selected="true"]').dataset.navigationItem,
      ).toBe("captures");
      expect(query(".activity-query")).toBeTruthy();
      expect(query(".activity-refresh button").getAttribute("aria-busy")).toBe(
        "true",
      );
      expect(
        query(
          '[role="status"][aria-label="Loading captured sessions"] .capture-session',
        ),
      ).toBeTruthy();
      expect(query(".activity-detail-trigger")).toBeNull();
      const pending = requests.find(
        (r) => r.url === "/activity/capture-sessions",
      );
      await switchActivityTab(container, "Tool calls");
      expect(pending?.signal?.aborted).toBe(true);
      await switchActivityTab(container, "Session capture");
      expect(container.textContent).toContain("Current workspace");
      await act(async () => {
        finish();
        await delayed;
      });
      expect(container.textContent).not.toContain("Stale workspace");
      expect(query(".activity-refresh button").getAttribute("aria-busy")).toBe(
        "false",
      );
      expect(query(".activity-refresh time").getAttribute("datetime")).toBe(
        timestamp,
      );
      expect(
        query(".capture-session-outcomes .capture-badge").textContent,
      ).toBe("1 excluded");
      expect(query(".capture-session-outcomes").textContent).toContain(
        "Knowledge conflict",
      );
    },
    captureAdapter(async () => {
      const first = ++request === 1;
      if (first) await delayed;
      return {
        ...capturedSession,
        workspaceLabel: first ? "Stale workspace" : "Current workspace",
      };
    }),
  );
});

test("history back drops the selected turn when restoring a different session query", async () => {
  const root = "/activity/capture-sessions";
  const base = captureAdapter(async () => capturedSession);
  const result = {
    status: "created",
    createdCount: 1,
    candidates: [
      { index: 0, outcome: "created" },
      { index: 1, outcome: "skipped", reason: "conflict" },
    ],
  };
  const turn = {
    turnRef: "filtered",
    receivedAt: timestamp,
    matched: true,
    phases: ["user", "assistant"],
    result,
  };
  await withActivity(
    async ({ container, query, requests }) => {
      await switchActivityTab(container, "Session capture");
      await act(() => query('.activity-query button[type="submit"]').click());
      await act(() => query("button.capture-session-trigger").click());
      expect(query("button.capture-round").textContent).toContain("1 created");
      expect(query("button.capture-round").textContent).toContain("1 excluded");
      await act(() => query("button.capture-round").click());
      const before = requests.length;
      // The portal is not mounted in happy-dom. The panel owns the selected turn.
      const filteredPanel = query(".capture-panel");
      await act(() => container.querySelector("button")!.click());
      expect(filteredPanel.isConnected).toBe(false);
      expect(
        query("button.capture-session-trigger").getAttribute("aria-expanded"),
      ).toBe("false");
      expect(requests.slice(before).filter((r) => r.url === root)).toHaveLength(
        1,
      );
      expect(requests.slice(before).some((r) => r.url === root + "/turn")).toBe(
        false,
      );
      expect(query(".activity-sheet")).toBeNull();
    },
    async (config) => {
      if (config.url !== root + "/turns" && config.url !== root + "/turn")
        return base(config);
      return {
        config,
        headers: {},
        status: 200,
        statusText: "OK",
        data: config.url.endsWith("/turns")
          ? {
              enabled: true,
              asOf: timestamp,
              currentDay: "2026-11-29",
              retentionHours: 24,
              data: { page: 1, pageSize: 12, totalCount: 1, items: [turn] },
            }
          : { state: "linked", result, turn },
      };
    },
    <>
      <BrowserBack />
      <Activity />
    </>,
  );
});

test.each([0, 1])(
  "pending sessions expose partial candidate counts only alongside confirmed creations (%i)",
  async (created) => {
    const row = {
      ...capturedSession,
      turnCount: 3 + created,
      createdCount: created,
      reusedCount: 1,
      statusCounts: {
        noneAccepted: 1,
        reuseOnly: 1,
        waitingAssistant: 1,
        ...(created ? { created: 1 } : {}),
      },
    };
    await withActivity(
      async ({ container, query }) => {
        await switchActivityTab(container, "Session capture");
        const summary = query(".capture-session-outcomes").textContent!;
        expect(summary).toContain("Waiting for assistant reply");
        expect(summary.includes("1 excluded")).toBe(Boolean(created));
        expect(summary.includes("1 reused")).toBe(Boolean(created));
        expect(summary.includes("1 created")).toBe(Boolean(created));
        expect(summary).not.toContain("Knowledge conflict");
      },
      captureAdapter(async () => row),
    );
  },
);

test.each([12, 16])(
  "turn paging returns to the last visible page after retention shrinks the total to %i",
  async (remaining) => {
    const pages: number[] = [];
    const last = Math.ceil(remaining / 12);
    await withActivity(
      async ({ query }) => {
        for (let n = 1; n <= last; n++) {
          await act(() => query('button[aria-label="Next"]').click());
        }
        expect(pages).toEqual(last === 1 ? [1, 2, 1] : [1, 2, 3, 2]);
        expect(query(".capture-round").textContent).toContain(
          "Visible page " + last,
        );
        expect(Boolean(query('button[aria-label="Next"]'))).toBe(last === 2);
      },
      async (config) => {
        const { page, pageSize } = JSON.parse(config.data);
        pages.push(page);
        const totalCount = pages.length <= last ? 25 : remaining;
        const items = Array.from(
          {
            length: Math.min(
              pageSize,
              Math.max(0, totalCount - (page - 1) * pageSize),
            ),
          },
          (_, i) => ({
            turnRef: "turn-" + page + "-" + i,
            receivedAt: timestamp,
            workspaceLabel: "Visible page " + page,
            matched: false,
            phases: ["user"],
            result: { status: "waitingAssistant" },
          }),
        );
        return {
          config,
          status: 200,
          statusText: "OK",
          headers: {},
          data: {
            enabled: true,
            asOf: timestamp,
            currentDay: "2026-11-29",
            retentionHours: 24,
            data: { page, pageSize, totalCount, items },
          },
        };
      },
      <CaptureRounds
        sessionRef="session"
        invalidate={() => {
          throw new Error("Session still exists");
        }}
      />,
    );
  },
);

test.each(["Tool calls", "Session capture"])(
  "%s retries a failed key lookup independently of activity data",
  async (tab) => {
    let fail = tab === "Tool calls";
    const adapter = captureAdapter(async () => capturedSession);
    await withActivity(
      async ({ query, container, requests }) => {
        if (tab === "Session capture") {
          fail = true;
          await switchActivityTab(container, tab);
        }
        expect(query(".activity-key-error").textContent).toContain(
          "Could not load access key options",
        );
        const before = requests.length;
        fail = false;
        await act(() => query(".activity-key-error button").click());
        expect(requests.slice(before).map((r) => r.url)).toEqual([
          "/settings/access-keys",
        ]);
        expect(query(".activity-key-error")).toBeNull();
      },
      async (config) => {
        if (fail && config.url === "/settings/access-keys")
          throw { isAxiosError: true, response: { status: 503 } };
        return adapter(config);
      },
    );
  },
);

test("manual capture refresh keeps rows while pending and clears them on access loss", async () => {
  let finish!: () => void;
  const delayed = new Promise<void>((resolve) => {
    finish = resolve;
  });
  let revoked = false;
  await withActivity(
    async ({ container, query }) => {
      await switchActivityTab(container, "Session capture");
      const row = query("button.capture-session-trigger");
      expect(row.textContent).toContain("Vault");
      revoked = true;
      await act(() => query(".activity-refresh button").click());
      expect(query("button.capture-session-trigger")).toBe(row);
      expect(query(".activity-ledger-placeholder")).toBeNull();
      expect(query(".activity-refresh button").hasAttribute("disabled")).toBe(
        true,
      );
      await act(async () => {
        finish();
        await delayed;
      });
      expect(container.textContent).not.toContain("Vault");
      expect(query(".activity-refresh time")).toBeNull();
      expect(query(".activity-refresh button").hasAttribute("disabled")).toBe(
        false,
      );
    },
    captureAdapter(async () => {
      if (revoked) {
        await delayed;
        throw { isAxiosError: true, response: { status: 403 } };
      }
      return capturedSession;
    }),
  );
});

test.each(["visible", "expired", "disabled", "moved"])(
  "the capture tab rechecks expanded sessions (%s)",
  async (mode) => {
    let expanded = false;
    const root = "/activity/capture-sessions";
    const session = capturedSession;
    const moved = {
      ...session,
      lastTurnAt: new Date(2026, 10, 30, 12).toISOString(),
      sessionRef: "new-ref",
    };
    const turn = {
      turnRef: "round",
      receivedAt: timestamp,
      matched: true,
      phases: ["user", "assistant"],
      result: { status: "noneAccepted", reason: "conflict" },
    };
    await withActivity(
      async ({ container, requests }) => {
        await switchActivityTab(container, "Session capture");
        expect(
          container.querySelector('[role="tab"][aria-selected="true"]')
            ?.textContent,
        ).toBe("Session capture");
        expect(container.textContent).toContain("Vault");
        expect(requests.some((r) => r.url === root + "/turns")).toBe(false);
        const row = [...container.querySelectorAll("button")].find((b) =>
          b.textContent?.includes("Vault"),
        )!;
        expect(row.textContent).toContain("1 excluded");
        expect(row.textContent).toContain("Knowledge conflict");
        await act(() => row.click());
        if (mode === "moved") {
          expect(requests.filter((r) => r.url === root)).toHaveLength(2);
          expect(
            container
              .querySelector(".activity-day-tile time")
              ?.getAttribute("datetime"),
          ).toBe("2026-11-30");
          return;
        }
        if (mode !== "visible") {
          expect(container.textContent).not.toContain("Vault");
          expect(requests.filter((r) => r.url === root)).toHaveLength(2);
          return;
        }
        expect(container.textContent).toContain("Updated workspace");
        expect(container.textContent?.split("Knowledge conflict")).toHaveLength(
          2,
        );
        expect(
          container.querySelector(".capture-round")?.textContent,
        ).toContain("Knowledge conflict");
        await act(() => row.click());
        expect(row.textContent).toContain("Knowledge conflict");
      },
      async (config) => {
        if (config.url === root + "/turns") {
          expanded = true;
          if (mode === "expired")
            throw { isAxiosError: true, response: { status: 404 } };
        }
        return {
          config,
          status: 200,
          statusText: "OK",
          headers: {},
          data: config.url?.startsWith(root)
            ? {
                enabled: !expanded || mode !== "disabled",
                session:
                  expanded && mode === "moved"
                    ? moved
                    : expanded && mode === "visible"
                      ? { ...session, workspaceLabel: "Updated workspace" }
                      : undefined,
                asOf: timestamp,
                currentDay: "2026-11-29",
                retentionHours: 24,
                data: {
                  page: 1,
                  pageSize: 12,
                  totalCount: expanded && mode === "expired" ? 0 : 1,
                  items:
                    expanded && mode === "expired"
                      ? []
                      : [
                          config.url === root
                            ? expanded && mode === "moved"
                              ? moved
                              : session
                            : turn,
                        ],
                },
              }
            : response(config),
        };
      },
    );
  },
);

test("live candidates load on demand and discard evidence on collapse, navigation and access loss", async () => {
  const result = {
    status: "noneAccepted",
    candidates: [{ index: 0, outcome: "skipped", reason: "conflict" }],
  };
  const until = "2026-11-29T09:15:00Z";
  let revoked = false;
  let expired = false;
  const turn = {
    turnRef: "opaque",
    receivedAt: timestamp,
    matched: true,
    phases: ["user", "assistant"],
    result,
    timeline: {
      source: "codex",
      until,
      steps: [{ stage: "user", state: "done", at: timestamp }],
    },
  };
  await withActivity(
    async ({ container, query, requests, window }) => {
      const tab = async (index: number) => {
        await act(() => {
          container.querySelectorAll('[role="tab"]')[index]!.dispatchEvent(
            new window.KeyboardEvent("keydown", {
              bubbles: true,
              key: "Enter",
            }) as unknown as Event,
          );
        });
      };
      const open = () =>
        act(() => query(".diagnostic-candidates button").click());
      expect(query(".diagnostic-steps")).toBeTruthy();
      await tab(1);
      expect(requests).toHaveLength(1);
      await open();
      expect(JSON.parse(requests.at(-1)!.data)).toEqual({
        turnRef: "opaque",
        index: 0,
      });
      expect(container.textContent).toContain("private quote");
      expect(container.textContent).not.toContain("changed secret");
      await open();
      expect(container.textContent).not.toContain("private quote");
      await open();
      await act(() =>
        query(".activity-sheet-actions button[aria-label='Refresh']").click(),
      );
      expect(query(".diagnostic-candidates")).toBeTruthy();
      expect(container.textContent).not.toContain("private quote");
      await open();
      await tab(0);
      expect(container.textContent).not.toContain("private quote");
      await tab(1);
      expired = true;
      const beforeExpiry = requests.length;
      await open();
      expect(container.textContent).not.toContain("private quote");
      expect(requests.slice(beforeExpiry).map((x) => x.url)).toEqual([
        "/activity/capture-sessions/turn/candidate",
        "/activity/capture-sessions/turn",
      ]);
      expired = false;
      revoked = true;
      await open();
      expect(container.textContent).not.toContain("private quote");
      expect(requests.at(-1)?.url).toBe("/activity/capture-sessions/turn");
    },
    async (config) => {
      const candidate = config.url?.endsWith("/candidate");
      if (candidate && revoked)
        throw { isAxiosError: true, response: { status: 404, data: {} } };
      return {
        config,
        headers: {},
        status: 200,
        statusText: "OK",
        data: candidate
          ? {
              asOf: timestamp,
              until: expired ? timestamp : until,
              summary: "summary",
              quote: "private quote",
              targets: [
                {
                  updated: true,
                  targetRef: "target",
                  summary: "changed secret",
                },
              ],
            }
          : { asOf: timestamp, state: "linked", turn, result },
      };
    },
    <CaptureDetail target="ref" />,
  );
});

test("reason matches focus the candidate tab without reading evidence and require confirmation before discovery", async () => {
  const until = "2026-11-29T09:15:00Z";
  const result = {
    status: "noneAccepted",
    candidates: [{ index: 0, outcome: "skipped", reason: "conflict" }],
  };
  const turn = {
    turnRef: "turn",
    matched: true,
    receivedAt: timestamp,
    phases: ["user", "assistant"],
    result,
    matchedCandidateIndices: [0],
    matchedReasons: ["skipped.conflict"],
    timeline: { source: "codex", until, steps: [] },
  };
  await withActivity(
    async ({ container, query, requests }) => {
      expect(requests).toHaveLength(1);
      await act(() => query(".diagnostic-candidates button").click());
      const click = (text: string) =>
        act(() =>
          [...container.querySelectorAll("button")]
            .find((x) => x.textContent === text)!
            .click(),
        );
      await click("Request review");
      expect(container.textContent).toContain("Create or link");
      await click("Cancel");
      expect(requests).toHaveLength(2);
      await click("Request review");
      await click("Confirm");
      expect(requests.at(-1)?.url).toBe("/contexts/reviews/from-capture");
      expect(JSON.parse(requests.at(-1)!.data)).toEqual({
        requestRef: "opaque",
        requestId: id,
      });
      expect(container.textContent).toContain("Open review");
      expect(container.textContent).toContain("Review created");
      expect(container.textContent).not.toContain("Request review");
    },
    async (config) => ({
      config,
      headers: {},
      status: 200,
      statusText: "OK",
      data: config.url?.endsWith("/candidate")
        ? {
            asOf: timestamp,
            until,
            summary: "candidate summary",
            targets: [],
            review: {
              state: "eligible",
              candidateIndices: [0],
              requestRef: "opaque",
              requestId: id,
            },
          }
        : config.url?.endsWith("/from-capture")
          ? {
              outcome: "created",
              review: { state: "linked", status: "open", reviewRef: "linked" },
            }
          : { asOf: timestamp, state: "linked", turn, result },
    }),
    <CaptureDetail target="ref" />,
  );
});

test("quality flows into the session list without a retention note or a standalone session total", async () => {
  const base = captureAdapter(async () => capturedSession);
  const metric = { turnCount: 1, itemCount: 1 };
  await withActivity(
    async ({ container, query }) => {
      await switchActivityTab(container, "Session capture");
      expect(
        container.querySelectorAll(".quality-metrics button"),
      ).toHaveLength(5);
      expect(
        container.querySelector(".capture-panel > .capture-note"),
      ).toBeNull();
      expect(container.querySelector(".quality-selection")).toBeNull();
      expect(
        container.querySelector(".capture-panel")?.textContent,
      ).not.toContain("9 sessions");
      expect(container.querySelector(".capture-session-trigger")).toBeTruthy();
      const toggle = query(".capture-quality [aria-expanded]");
      await act(() => toggle.click());
      expect(toggle.getAttribute("aria-expanded")).toBe("false");
      await act(() => toggle.click());
      expect(toggle.getAttribute("aria-expanded")).toBe("true");
      await act(() =>
        container
          .querySelector<HTMLButtonElement>(".quality-reasons button")!
          .click(),
      );
      expect(
        container.querySelector(".quality-selection")?.textContent,
      ).toContain("1 matching turns");
      expect(
        container.querySelector(".quality-selection")?.textContent,
      ).not.toContain("9 sessions");
    },
    async (config) => {
      if (config.url === "/knowledge/workspaces")
        return { config, headers: {}, status: 200, statusText: "OK", data: [] };
      const result = await base(config);
      if (config.url === "/activity/capture-sessions") {
        result.data.data.totalCount = 9;
        Object.assign(result.data, {
          qualityVersion: 1,
          matchedTurnCount: 1,
          overview: {
            turnCount: 16,
            sessionCount: 9,
            created: metric,
            reused: metric,
            exclusions: metric,
            failures: { turnCount: 0, sessionCount: 0 },
            reasons: [{ code: "skipped.conflict", turnCount: 1 }],
          },
        });
      }
      return result;
    },
  );
});

const reviewTurn = {
  turnRef: "verified-turn",
  receivedAt: timestamp,
  phases: ["user", "assistant"],
  matched: true,
  matchedReasons: ["skipped.conflict", "rejected.insufficient_support"],
  matchedCandidateIndices: [0, 1],
  result: {
    status: "noneAccepted",
    candidates: [
      { index: 0, outcome: "skipped", reason: "conflict" },
      { index: 1, outcome: "rejected", reason: "insufficient_support" },
    ],
  },
  timeline: { source: "codex", until: "2026-11-29T09:15:00Z", steps: [] },
};
const reviewDetail = {
  asOf: timestamp,
  state: "linked",
  turn: reviewTurn,
  result: reviewTurn.result,
};

test.each(["retry", "linked", "offline", "conflict", "revoked"])(
  "review confirmation keeps feedback and reconciles the original request (%s)",
  async (mode) => {
    let checks = 0,
      submissions = 0;
    const linked = { state: "linked", status: "open", reviewRef: "sealed" };
    await withActivity(
      async ({ container, query, requests }) => {
        const click = (text: string) =>
          act(() =>
            [...container.querySelectorAll("button")]
              .find((b) => b.textContent === text)!
              .click(),
          );
        await act(() => query(".diagnostic-candidates button").click());
        await click("Request review");
        await click("Confirm");
        expect(submissions).toBe(1);
        if (mode === "revoked" || mode === "conflict") {
          expect(container.textContent).toContain(
            mode === "revoked"
              ? "Session details are no longer available"
              : "Review evidence changed",
          );
          expect(container.textContent).not.toContain("protected summary");
          expect(checks).toBe(1);
          return;
        }
        expect(checks).toBe(2);
        if (mode === "offline") {
          expect(container.textContent).toContain("Submission not confirmed");
          await click("Check review status");
          expect(checks).toBe(3);
          expect(submissions).toBe(1);
        }
        if (mode === "retry") {
          expect(container.textContent).toContain("No linked review found");
          await click("Request review");
          await click("Confirm");
          const posts = requests.filter((x) =>
            x.url?.endsWith("/from-capture"),
          );
          expect(posts).toHaveLength(2);
          expect(posts[1].data).toBe(posts[0].data);
        }
        expect(container.textContent).toContain("Open review");
      },
      async (config) => {
        let data: unknown = reviewDetail;
        if (config.url?.endsWith("/candidate")) {
          checks++;
          if (mode === "offline" && checks === 2) throw new Error("offline");
          data = {
            asOf: timestamp,
            until: reviewTurn.timeline.until,
            summary: "protected summary",
            targets: [],
            review:
              checks > 1 && mode !== "retry"
                ? linked
                : {
                    state: "eligible",
                    requestId: "id-" + checks,
                    requestRef: "token-" + checks,
                    candidateIndices: [0],
                  },
          };
        }
        if (config.url?.endsWith("/from-capture")) {
          submissions++;
          if (submissions === 1)
            throw {
              isAxiosError: true,
              response: {
                status:
                  mode === "revoked" ? 403 : mode === "conflict" ? 409 : 503,
              },
            };
          data = { outcome: "linked", review: linked };
        }
        return { config, headers: {}, status: 200, statusText: "OK", data };
      },
      <CaptureDetail target="source" />,
    );
  },
);

test("a completed turn refreshes list totals even if its reception time did not change", async () => {
  let reads = 0;
  const completed = {
    ...capturedSession,
    reason: undefined,
    createdCount: 1,
    statusCounts: { created: 1 },
    exclusionCount: 0,
  };
  const root = "/activity/capture-sessions";
  await withActivity(
    async ({ container, query }) => {
      await switchActivityTab(container, "Session capture");
      await act(() => query(".capture-session-trigger").click());
      expect(reads).toBe(2);
      expect(query(".capture-session-trigger").textContent).not.toContain(
        "Knowledge conflict",
      );
      expect(container.querySelector(".capture-round")).toBeNull();
    },
    async (config) => {
      const list = config.url === root;
      const data = config.url?.startsWith(root)
        ? {
            enabled: true,
            asOf: timestamp,
            currentDay: "2026-11-29",
            retentionHours: 24,
            session: list ? undefined : completed,
            data: {
              page: 1,
              pageSize: 12,
              totalCount: 1,
              items: [
                list
                  ? ++reads === 1
                    ? capturedSession
                    : completed
                  : reviewTurn,
              ],
            },
          }
        : response(config);
      return { config, headers: {}, status: 200, statusText: "OK", data };
    },
  );
});

function ActivityWithReviewBack() {
  const location = useLocation();
  const navigate = useNavigate();
  return location.pathname.startsWith("/reviews/issues/") ? (
    <button data-back onClick={() => void navigate(-1)}>
      Return
    </button>
  ) : (
    <Activity />
  );
}

test("review return reopens the authorized session and inner page with collapsed evidence", async () => {
  const inline = spyOn(sheet, "ActivityDetailSheet").mockImplementation(
    ({ children }) => <>{children}</>,
  );
  const root = "/activity/capture-sessions";
  let lists = 0;
  try {
    await withActivity(
      async ({ container, query, requests }) => {
        await switchActivityTab(container, "Session capture");
        await act(() => query(".capture-session-trigger").click());
        expect(query(".capture-round").textContent).toContain(
          "Knowledge conflict",
        );
        expect(query(".capture-round").textContent).toContain("2 reasons");
        await act(() => query(".capture-round").click());
        await act(() => query(".diagnostic-candidates button").click());
        await act(() =>
          [...container.querySelectorAll("button")]
            .find((x) => x.textContent === "Open review")!
            .click(),
        );
        await act(() => query("[data-back]").click());
        expect(
          query(".capture-session-trigger").getAttribute("aria-expanded"),
        ).toBe("true");
        const turns = requests.filter((x) => x.url === root + "/turns");
        expect(turns).toHaveLength(2);
        expect(JSON.parse(turns[1].data)).toEqual({
          sessionRef: "s2",
          focusTurnRef: reviewTurn.turnRef,
          page: 2,
          pageSize: 24,
        });
        expect(
          query(".diagnostic-candidates button").getAttribute("aria-expanded"),
        ).toBe("false");
        expect(
          requests.filter((x) => x.url?.endsWith("/candidate")),
        ).toHaveLength(1);
        expect(container.textContent).not.toContain("private summary");
      },
      async (config) => {
        const list = config.url === root;
        if (list) lists++;
        const row = {
          ...capturedSession,
          sessionRef: "s" + lists,
          turnCount: 25,
          statusCounts: { noneAccepted: 25 },
          reason: undefined,
        };
        const data =
          config.url === root + "/turn/candidate"
            ? {
                asOf: timestamp,
                until: reviewTurn.timeline.until,
                summary: "private summary",
                targets: [],
                review: {
                  state: "linked",
                  reviewRef: "linked",
                  status: "open",
                },
              }
            : config.url === root + "/turn"
              ? reviewDetail
              : config.url?.endsWith("/resolve-capture")
                ? { outcome: "resolved", issueId: id }
                : list || config.url === root + "/turns"
                  ? {
                      enabled: true,
                      asOf: timestamp,
                      currentDay: "2026-11-29",
                      retentionHours: 24,
                      session: list ? undefined : row,
                      focusIndex: list ? undefined : 0,
                      data: {
                        page: list ? 1 : 2,
                        pageSize: list ? 12 : 24,
                        totalCount: list ? 1 : 25,
                        items: [list ? row : reviewTurn],
                      },
                    }
                  : response(config);
        return { config, status: 200, statusText: "OK", headers: {}, data };
      },
      <ActivityWithReviewBack />,
    );
  } finally {
    inline.mockRestore();
  }
});

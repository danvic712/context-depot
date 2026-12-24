import { CaptureDetail } from "../../src/features/activity/CaptureDetail";
import { expect, test } from "bun:test";
import type { AxiosAdapter } from "axios";
import { Window } from "happy-dom";
import { act, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { ActivityCoverageNotice } from "../../src/features/activity/ActivityCoverageNotice";
import { ActivityCallsSkeleton } from "../../src/features/activity/activity-skeletons";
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

test("ActivityCallsSkeleton mirrors call rows and announces loading", () => {
  const markup = renderToStaticMarkup(
    <ActivityCallsSkeleton label="Loading calls" />,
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

test("expired capture still explains conflict inside the call without requesting a live session", async () => {
  await withActivity(
    async ({ container, requests }) => {
      expect(container.textContent).toContain("Historical result");
      expect(container.textContent).toContain(
        "Conflicts with existing knowledge",
      );
      expect(container.textContent).not.toContain("View session");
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

test("the capture tab groups sessions independently and loads rounds only on expansion", async () => {
  const root = "/activity/capture-sessions";
  const session = {
    sessionRef: "opaque",
    source: "codex",
    lastTurnAt: timestamp,
    workspaceCount: 1,
    workspaceLabel: "Vault",
    hasUnbound: false,
    turnCount: 1,
    createdCount: 0,
    reusedCount: 0,
    exclusionCount: 1,
    statusCounts: { noneAccepted: 1 },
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
      const tab = [...container.querySelectorAll("button")].find(
        (b) => b.textContent === "Session capture",
      )!;
      await act(() =>
        tab.dispatchEvent(
          new window.KeyboardEvent("keydown", { bubbles: true, key: "Enter" }),
        ),
      );
      expect(tab.getAttribute("aria-selected")).toBe("true");
      expect(container.textContent).toContain("Vault");
      expect(requests.some((r) => r.url === root + "/turns")).toBe(false);
      const row = [...container.querySelectorAll("button")].find((b) =>
        b.textContent?.includes("Vault"),
      )!;
      await act(() => row.click());
      expect(container.textContent).toContain(
        "Conflicts with existing knowledge",
      );
    },
    async (config) => ({
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: config.url?.startsWith(root)
        ? {
            enabled: true,
            asOf: timestamp,
            currentDay: "2026-11-29",
            retentionHours: 24,
            data: {
              page: 1,
              pageSize: 12,
              totalCount: 1,
              items: [config.url === root ? session : turn],
            },
          }
        : response(config),
    }),
  );
});

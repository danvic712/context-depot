import { expect, test } from "bun:test";
import { AxiosError, type AxiosAdapter } from "axios";
import { Window } from "happy-dom";
import { act } from "react";
import { createRoot } from "react-dom/client";
import { MemoryRouter } from "react-router";
import { HomeActivity } from "../../src/features/home/HomeActivity";
import { httpClient } from "../../src/lib/http-client";
import { initializeI18n } from "../../src/lib/i18n";
import { readMessages } from "../fixtures/read-messages";

const timestamp = "2026-11-29T09:00:00Z";
const calls = [
  "succeeded",
  "failed",
  "canceled",
  "succeeded",
  "failed",
  "canceled",
].map((outcome, index) => ({
  traceId: "0123456789abcdef0123456789abcdef",
  spanId: `1234567890abcde${index}`,
  startedAt: new Date(Date.parse(timestamp) - index * 60_000).toISOString(),
  toolName: index === 2 ? "unrecognized_tool" : "context_search",
  durationMs: 1,
  outcome,
  accessKey: {
    id: "019ae000-0000-7000-8000-000000000001",
    label: "Private key label",
  },
  agentSource: null,
}));

async function withActivity(
  options: {
    collectionEnabled?: boolean;
    items?: typeof calls;
    failFirstList?: boolean;
  },
  check: (
    container: HTMLElement,
    requests: Parameters<AxiosAdapter>[0][],
    release: () => void,
  ) => Promise<void> | void,
) {
  const window = new Window({ url: "http://localhost/" });
  const globals = Object.entries({
    window,
    document: window.document,
    IS_REACT_ACT_ENVIRONMENT: true,
  });
  const original = Object.getOwnPropertyDescriptors(globalThis);
  for (const [key, value] of globals) {
    Object.defineProperty(globalThis, key, { configurable: true, value });
  }
  const adapter = httpClient.defaults.adapter;
  const requests: Parameters<AxiosAdapter>[0][] = [];
  const listReady = Promise.withResolvers<void>();
  let failList = options.failFirstList;
  httpClient.defaults.adapter = async (config) => {
    requests.push(config);
    const availability = config.url === "/agent-calls/availability";
    if (!availability && failList) {
      failList = false;
      await listReady.promise;
      throw new AxiosError("Activity unavailable", AxiosError.ERR_NETWORK);
    }
    const items = options.items ?? calls;
    const pageSize = Number(config.params?.pageSize);
    return {
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: availability
        ? {
            collectionEnabled: options.collectionEnabled ?? true,
            currentDay: "2026-11-29",
            toolNames: [],
          }
        : {
            items: items.slice(0, pageSize),
            page: 1,
            pageSize,
            totalCount: items.length,
            asOf: timestamp,
            coverage: {
              status: "unknown",
              effectiveFrom: null,
              effectiveTo: null,
              reasons: [],
            },
          },
    };
  };
  const container = document.createElement("div");
  document.body.append(container);
  const root = createRoot(container);
  try {
    await initializeI18n("en", readMessages);
    await act(() =>
      root.render(
        <MemoryRouter>
          <HomeActivity />
        </MemoryRouter>,
      ),
    );
    await check(container, requests, listReady.resolve);
  } finally {
    await act(() => root.unmount());
    listReady.resolve();
    httpClient.defaults.adapter = adapter;
    for (const [key] of globals) {
      if (original[key]) Object.defineProperty(globalThis, key, original[key]);
      else Reflect.deleteProperty(globalThis, key);
    }
    await window.happyDOM.close();
  }
}

function expectActivityLink(container: HTMLElement) {
  const link = container.querySelector("a");
  expect(link?.textContent).toBe("View activity tracking");
  expect(link?.getAttribute("href")).toBe("/activity");
}

test("shows the five newest calls from the seven-day window without key labels", async () => {
  await withActivity({}, (container, requests) => {
    expect(requests.map(({ url }) => url)).toEqual([
      "/agent-calls/availability",
      "/agent-calls",
    ]);
    expect(requests[1]?.params).toMatchObject({
      fromDay: "2026-11-23",
      toDay: "2026-11-30",
      page: 1,
      pageSize: 5,
    });
    const rows = [...container.querySelectorAll("li")];
    expect(rows.map((row) => row.querySelector("strong")?.textContent)).toEqual(
      [
        "Search knowledge",
        "Search knowledge",
        "Other activity",
        "Search knowledge",
        "Search knowledge",
      ],
    );
    expect(
      rows.map((row) => row.querySelector(".status-badge")?.textContent),
    ).toEqual(["Succeeded", "Failed", "Canceled", "Succeeded", "Failed"]);
    expect(
      rows.map((row) => row.querySelector("time")?.getAttribute("datetime")),
    ).toEqual(calls.slice(0, 5).map(({ startedAt }) => startedAt));
    expect(container.textContent).not.toContain("Private key label");
    expectActivityLink(container);
  });
});

test("distinguishes no recorded calls from disabled collection", async () => {
  await withActivity({ items: [] }, (container) => {
    expect(container.textContent).toContain(
      "No recorded calls were found for this period.",
    );
    expect(container.textContent).not.toContain("Collection is off");
    expectActivityLink(container);
  });
  await withActivity({ collectionEnabled: false, items: [] }, (container) => {
    expect(container.textContent).toContain("Collection is off");
    expect(container.textContent).not.toContain("No recorded calls were found");
    expectActivityLink(container);
  });
});

test("shows saved calls when collection is disabled", async () => {
  await withActivity(
    { collectionEnabled: false, items: calls.slice(0, 1) },
    (container) => {
      expect(container.textContent).toContain("Collection is off");
      expect(container.querySelector("li strong")?.textContent).toBe(
        "Search knowledge",
      );
      expectActivityLink(container);
    },
  );
});

test("keeps the activity link while loading and recovers after a retry", async () => {
  await withActivity(
    { failFirstList: true },
    async (container, requests, release) => {
      expect(container.querySelector("[aria-busy=true]")?.textContent).toBe(
        "Loading",
      );
      expectActivityLink(container);
      await act(release);
      expect(container.querySelector("[role=status]")?.textContent).toBe(
        "Could not load recent activity.",
      );
      expectActivityLink(container);
      const retry = container.querySelector("button");
      expect(retry?.textContent).toBe("Retry");
      await act(() => retry?.click());
      expect(requests.filter(({ url }) => url === "/agent-calls")).toHaveLength(
        2,
      );
      expect(container.querySelectorAll("li")).toHaveLength(5);
      expect(container.textContent).not.toContain(
        "Could not load recent activity.",
      );
    },
  );
});

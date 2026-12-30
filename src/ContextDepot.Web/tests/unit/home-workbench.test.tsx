import { expect, test } from "bun:test";
import { AxiosError, type AxiosAdapter } from "axios";
import { ReviewProvider } from "../../src/features/reviews/Summary";
import { Window } from "happy-dom";
import { act } from "react";
import { createRoot } from "react-dom/client";
import { createMemoryRouter, RouterProvider } from "react-router";
import { Summary } from "../../src/features/reviews/summary-context";
import type { ReviewSummary } from "../../src/features/reviews/contracts";
import { initializeI18n } from "../../src/lib/i18n";
import { httpClient } from "../../src/lib/http-client";
import { Home } from "../../src/pages/home/Home";
import { readMessages } from "../fixtures/read-messages";

const timestamp = "2026-11-29T09:00:00Z";
const alpha = {
  id: "space-a",
  name: "Alpha",
  path: "alpha",
  description: null,
  contextCount: 1,
  documentCount: 1,
  activityAt: timestamp,
};
const beta = { ...alpha, id: "space-b", name: "Beta", path: "beta" };
function note(title: string, space = alpha) {
  return {
    id: title,
    type: "context",
    kind: "decision",
    indexStatus: null,
    title,
    workspace: { id: space.id, path: space.path },
    updatedAt: timestamp,
  };
}
const noReviews: ReviewSummary = {
  openCount: 0,
  highPriorityCount: 0,
  expiringWithin24hCount: 0,
  previewItems: [],
  workspaces: [],
};

async function withHome(
  state: {
    path?: string;
    empty?: boolean;
    reviews?: ReviewSummary;
    reviewRetry?: Promise<void>;
  },
  check: (
    host: HTMLElement,
    router: ReturnType<typeof createMemoryRouter>,
    requests: Parameters<AxiosAdapter>[0][],
  ) => Promise<void> | void,
) {
  const window = new Window({ url: "http://localhost/" });
  const globals = {
    window,
    document: window.document,
    IS_REACT_ACT_ENVIRONMENT: true,
  };
  const originalGlobals = Object.getOwnPropertyDescriptors(globalThis);
  for (const [key, value] of Object.entries(globals)) {
    Object.defineProperty(globalThis, key, { configurable: true, value });
  }
  const originalAdapter = httpClient.defaults.adapter;
  const requests: Parameters<AxiosAdapter>[0][] = [];
  let reviewAttempts = 0;
  httpClient.defaults.adapter = async (config) => {
    requests.push(config);
    let data: unknown;
    switch (config.url) {
      case "/contexts/reviews/summary":
        if (++reviewAttempts === 1)
          throw new AxiosError("Simulated offline", AxiosError.ERR_NETWORK);
        await state.reviewRetry;
        data = { ...noReviews, openCount: 1 };
        break;
      case "/workspaces":
        data = {
          asOf: timestamp,
          hasMore: false,
          items: state.empty ? [] : [alpha, beta],
        };
        break;
      case "/knowledge":
        data = {
          asOf: timestamp,
          hasMore: true,
          items: state.empty
            ? []
            : [
                note("Global result", beta),
                ...Array.from({ length: 7 }, (_, index) =>
                  note(`Recent knowledge ${index + 2}`, beta),
                ),
              ],
        };
        break;
      case "/knowledge/recent":
        data = {
          asOf: timestamp,
          hasMore: false,
          items:
            config.params.workspace === "alpha" ? [note("Scoped result")] : [],
        };
        break;
      case "/agent-calls/availability":
        data = {
          collectionEnabled: true,
          currentDay: "2026-11-29",
          toolNames: [],
        };
        break;
      case "/agent-calls":
        data = {
          items: [],
          totalCount: 0,
          page: 1,
          pageSize: 5,
          asOf: timestamp,
          coverage: {
            status: "complete",
            effectiveFrom: null,
            effectiveTo: null,
            reasons: [],
          },
        };
        break;
      default:
        throw new Error(`Unexpected request to ${config.url}`);
    }
    return { config, status: 200, statusText: "OK", headers: {}, data };
  };
  const host = document.createElement("div");
  document.body.append(host);
  const root = createRoot(host);
  const router = createMemoryRouter(
    [
      {
        path: "/",
        Component: state.reviewRetry
          ? () => (
              <ReviewProvider>
                <Home />
              </ReviewProvider>
            )
          : Home,
      },
      { path: "/activity", Component: () => <div>Activity route</div> },
    ],
    { initialEntries: [state.path ?? "/"] },
  );
  try {
    await initializeI18n("en", readMessages);
    await act(() =>
      root.render(
        <Summary.Provider
          value={{
            summary: state.reviews ?? noReviews,
            pending: false,
            refresh() {},
          }}
        >
          <RouterProvider router={router} />
        </Summary.Provider>,
      ),
    );
    await check(host, router, requests);
  } finally {
    await act(() => root.unmount());
    router.dispose();
    httpClient.defaults.adapter = originalAdapter;
    for (const key of Object.keys(globals)) {
      const descriptor = originalGlobals[key];
      if (descriptor) Object.defineProperty(globalThis, key, descriptor);
      else Reflect.deleteProperty(globalThis, key);
    }
    await window.happyDOM.close();
  }
}

function scopeLink(host: HTMLElement, text: string) {
  return [...host.querySelectorAll<HTMLAnchorElement>(".home-scopes a")].find(
    (link) => link.firstChild?.textContent === text,
  )!;
}

test("queries recent knowledge within the chosen space and restores the scope on Back", async () => {
  await withHome({}, async (host, router, requests) => {
    expect(scopeLink(host, "All spaces").getAttribute("aria-current")).toBe(
      "true",
    );
    expect(host.querySelector(".home-ledger")?.textContent).toContain(
      "Global result",
    );
    expect(host.querySelectorAll(".home-ledger tbody tr")).toHaveLength(8);
    expect(
      host.querySelector(".home-ledger tbody tr:last-child .home-ledger-title")
        ?.textContent,
    ).toBe("Recent knowledge 8");
    await act(() => scopeLink(host, "Alpha").click());
    expect(requests.find((r) => r.url === "/knowledge/recent")?.params).toEqual(
      { workspace: "alpha", limit: 8 },
    );
    expect(router.state.location.search).toBe("?workspace=alpha");
    expect(scopeLink(host, "Alpha").getAttribute("aria-current")).toBe("true");
    expect(
      scopeLink(host, "Alpha").querySelector(".home-scope-count")?.textContent,
    ).toBe("2");
    expect(host.querySelector(".home-ledger")?.textContent).toContain(
      "Scoped result",
    );
    expect(host.textContent).not.toContain("Global result");
    expect(
      host.querySelector<HTMLInputElement>("#knowledge-search")?.placeholder,
    ).toBe("Search knowledge across all spaces");
    expect(
      host.querySelector(".home-quick-links a")?.getAttribute("href"),
    ).toBe("/search?type=documents");
    await act(() => scopeLink(host, "Beta").click());
    expect(host.textContent).toContain(
      "No knowledge has been saved in this space yet.",
    );
    expect(host.textContent).not.toContain("Scoped result");
    await act(() => router.navigate(-1));
    expect(scopeLink(host, "Alpha").getAttribute("aria-current")).toBe("true");
    expect(
      host.querySelector(".home-knowledge-footer a")?.getAttribute("href"),
    ).toBe("/spaces/space-a");
    expect(host.textContent).toContain("Scoped result");
  });
});

test("keeps the create-space onboarding and removes the home guide", async () => {
  await withHome({ empty: true }, (host) => {
    expect(host.querySelector(".home-empty-spaces h3")?.textContent).toBe(
      "Create your first space",
    );
    expect(host.querySelector(".home-quick-links")).toBeNull();
    expect(host.querySelector(".review-home")).toBeNull();
    expect(host.textContent).not.toContain("Connect an MCP client");
    expect(host.textContent).not.toContain("Tips for saving knowledge");
  });
});

test("separates the review failure from Retry and recovers once the request succeeds", async () => {
  const retry = Promise.withResolvers<void>();
  await withHome(
    { reviewRetry: retry.promise },
    async (host, _router, requests) => {
      const alert = host.querySelector('.review-home [role="alert"]');
      expect(
        alert?.querySelector('[data-slot="alert-title"]')?.textContent,
      ).toBe("Could not load pending reviews");
      const button = alert?.querySelector("button");
      expect(
        button?.querySelector(".action-label > span:last-child")?.textContent,
      ).toBe("Retry");
      expect(button?.textContent).not.toContain(
        "Could not load pending reviews",
      );
      await act(() => button?.click());
      expect(button?.disabled).toBe(true);
      await act(() => button?.click());
      expect(
        requests.filter(
          (request) => request.url === "/contexts/reviews/summary",
        ),
      ).toHaveLength(2);
      await act(retry.resolve);
      expect(host.querySelector('.review-home [role="alert"]')).toBeNull();
      expect(
        host.querySelector(".review-home h2 [data-slot=badge]")?.textContent,
      ).toBe("1");
    },
  );
});

test("shows expiring evidence separately and opens the session capture tab", async () => {
  await withHome(
    { reviews: { ...noReviews, openCount: 2, expiringWithin24hCount: 1 } },
    async (host, router) => {
      expect(host.querySelector(".review-home h2")?.textContent).toContain("2");
      expect(host.querySelector(".home-review-warning")?.textContent).toBe(
        "Evidence for 1 review expires within 24 hours",
      );
      const capture = [
        ...host.querySelectorAll<HTMLAnchorElement>(".home-activity-footer a"),
      ].find((link) => link.textContent === "Session capture")!;
      await act(() => capture.click());
      expect(router.state.location.pathname).toBe("/activity");
      expect(router.state.location.state).toEqual({ captures: true });
    },
  );
});

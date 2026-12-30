import { knowledgePath } from "../../src/features/knowledge/knowledge-routes";
import { lazyPage } from "../../src/lib/lazy-page";
import { describe, expect, test } from "bun:test";
import { Glob } from "bun";
import { createMemoryRouter, RouterProvider } from "react-router";
import { renderToStaticMarkup } from "react-dom/server";
import { Header } from "../../src/components/layout/Header";
import { appRoutes as productionRoutes } from "../../src/routes";
import { AppLoading } from "../../src/components/feedback/RouteFeedback";
import { initializeI18n } from "../../src/lib/i18n";
import { KnowledgeEmptyState } from "../../src/features/home/KnowledgeEmptyState";
import { WorkspaceEmptyState } from "../../src/features/home/HomeCollections";
import { type WorkspaceSummary } from "../../src/features/spaces/workspace-summary";

// These route-layout tests use an existing installation; setup gating has its own API-boundary tests.
const appRoutes = productionRoutes.map((route) => ({
  ...route,
  loader: () => ({
    status: {
      state: "completed",
      workspace: null,
      nextStep: "review",
      mcpPath: "/mcp",
    },
    error: null,
  }),
}));

const workspaces: WorkspaceSummary[] = [
  {
    id: "projects",
    name: "Projects",
    description: null,
    path: "projects",
    contextCount: 0,
    documentCount: 0,
    activityAt: "2026-10-01T00:00:00Z",
  },
];

async function ready(router: ReturnType<typeof createMemoryRouter>) {
  if (router.state.initialized && router.state.navigation.state === "idle")
    return;
  await new Promise<void>((resolve) => {
    const unsubscribe = router.subscribe((state) => {
      if (state.initialized && state.navigation.state === "idle") {
        unsubscribe();
        resolve();
      }
    });
  });
}

async function english() {
  await initializeI18n("en", async () => {
    const directory = new URL("../../../../locales/en-US/", import.meta.url);
    const glob = new Glob(
      "{navigation-and-actions,home-overview,knowledge-search,workspace-browser,application-settings,ui-states,activity-log}.json",
    );
    const messages = [];
    for await (const file of glob.scan({ cwd: directory.pathname })) {
      messages.push(await Bun.file(new URL(file, directory)).json());
    }
    return Object.assign({}, ...messages);
  });
}

describe("Application routes", () => {
  test("scoped content addresses retain space navigation and a deterministic page return", async () => {
    await english();

    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/spaces/projects/documents/record?knowledgePage=2"],
    });
    try {
      await ready(router);
      expect(router.state.errors).toBeNull();
      expect(router.state.matches.at(-1)?.route.id).toBe("space-document");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(
        router.state.matches.some((match) => match.route.id === "space"),
      ).toBe(true);
      expect(html).toContain("spaces-workbench");
      expect(router.state.location.search).toBe("?knowledgePage=2");
      expect(selected(html, "/spaces")).toBe(true);
    } finally {
      router.dispose();
    }
  });
  test("context links use the existing space and removed addresses do not resolve", async () => {
    await english();
    expect(knowledgePath("context", "id", "space/a")).toBe("/spaces/space%2Fa");
    expect(knowledgePath("context", "id")).toBe("/search");
    const router = createMemoryRouter(appRoutes, { initialEntries: ["/"] });
    try {
      await ready(router);
      for (const path of [
        "/knowledge/contexts/decision",
        "/spaces/projects/contexts/decision",
      ]) {
        await router.navigate(path);
        expect(router.state.matches.at(-1)?.route.id).toBe("not-found");
        expect(
          renderToStaticMarkup(<AppLoading pathname={path} />),
        ).not.toContain("knowledge-reader");
      }
    } finally {
      router.dispose();
    }
  });
  test("archive is a distinct space address and old content addresses are not retained", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/spaces/projects/archived?archivePage=2"],
    });
    try {
      await ready(router);
      expect(router.state.matches.at(-1)?.route.id).toBe("space-archive");
      expect(
        renderToStaticMarkup(<RouterProvider router={router} />),
      ).not.toContain("Page not found");
      await router.navigate("/documents/old");
      expect(router.state.matches.at(-1)?.route.id).toBe("not-found");
    } finally {
      router.dispose();
    }
  });
  test("a direct search link preserves its query and filters while results load", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/search?q=notes&type=documents"],
    });
    try {
      await ready(router);
      expect(router.state.errors).toBeNull();
      expect(router.state.matches.at(-1)?.route.id).toBe("search");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain('value="notes"');
      expect(html).toContain('data-slot="skeleton"');
      expect(html).toContain('aria-label="Choose a content type"');
      expect(html).not.toContain("Working notes.md");
      expect(html).not.toContain("Architecture overview.md");
    } finally {
      router.dispose();
    }
  });

  test("detail routes load knowledge and preserve a deterministic return to the source", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: [
        {
          pathname: "/knowledge/documents/notes",
          state: { from: "/search?q=notes" },
        },
      ],
    });
    try {
      await ready(router);
      expect(router.state.errors).toBeNull();
      const document = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(document).toContain('href="/search?q=notes"');
      expect(document).toContain('class="knowledge-reader" aria-busy="true"');
      expect(document).toContain('data-slot="skeleton"');
      expect(document).not.toContain("Recent knowledge needs a Web read API.");
      expect(router.state.location.state).toEqual({
        from: "/search?q=notes",
      });
    } finally {
      router.dispose();
    }
  });
});

function menu(html: string) {
  return (
    html.match(
      /<nav[^>]*aria-label="Primary navigation"[^>]*>(.*?)<\/nav>/s,
    )?.[1] ?? ""
  );
}

describe("Home collection states", () => {
  test("initial loading announces progress and shows placeholders before empty content", async () => {
    await english();
    for (const path of ["/", "/?preview=1&state=empty"]) {
      const router = createMemoryRouter(appRoutes, { initialEntries: [path] });
      try {
        await ready(router);
        const html = renderToStaticMarkup(<RouterProvider router={router} />);
        expect(html).toContain('role="status">Loading');
        expect(html).toContain('class="home-scope-region" aria-busy="true"');
        expect(html).toContain('class="home-section-content" aria-busy="true"');
        expect(html).toContain('class="home-activity-body" aria-busy="true"');
        expect(html).toContain('class="home-scopes" aria-hidden="true"');
        expect(html).toContain('class="home-ledger" aria-hidden="true"');
        expect(html).not.toContain("Create your first space");
        expect(html).not.toContain("Start with your first piece of knowledge.");
        expect(html).not.toContain(
          "<h1>What knowledge are you looking for?</h1>",
        );
        expect(html).toContain(
          '<span class="invisible">What knowledge are you looking for?</span>',
        );
        expect(html).not.toContain("home-empty-spaces");
        expect(html).toContain('role="search"');
      } finally {
        router.dispose();
      }
    }
  });

  test("an empty workspace collection keeps the create entry", async () => {
    await english();
    const router = createMemoryRouter([
      {
        path: "/",
        Component: () => <WorkspaceEmptyState onCreated={() => {}} />,
      },
    ]);
    try {
      await ready(router);
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain("Create your first space");
      expect(html).toContain("home-create-action");
    } finally {
      router.dispose();
    }
  });

  test("knowledge onboarding uses an existing space and waits for space availability", async () => {
    await english();
    for (const spaces of [workspaces, [], undefined]) {
      const router = createMemoryRouter([
        {
          path: "/",
          Component: () => <KnowledgeEmptyState spaces={spaces} />,
        },
      ]);
      try {
        await ready(router);
        const html = renderToStaticMarkup(<RouterProvider router={router} />);
        if (spaces?.length) {
          expect(html).toContain('href="/spaces/projects"');
          expect(html).toContain(
            "Ask your agent to save knowledge to Projects (projects)",
          );
          expect(html).not.toContain("Create a space above");
        } else {
          expect(html).not.toContain("Open space");
          expect(html).toContain(
            spaces
              ? "Create a space above"
              : "Connect an MCP client and save knowledge",
          );
        }
      } finally {
        router.dispose();
      }
    }
  });
});

function selected(html: string, path: string) {
  const links = [...menu(html).matchAll(/<a\b([^>]+)>/g)];
  return links.some(([, attributes]) => {
    const href = attributes.match(/href="([^"]+)"/)?.[1];
    return (
      href?.split("?")[0] === path && attributes.includes('aria-current="page"')
    );
  });
}

describe("Sidebar navigation", () => {
  test("legacy sample links never expose a sample toggle or simulation controls", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/?preview=1&state=empty"],
    });
    try {
      await ready(router);
      for (const path of [
        "/",
        "/search?q=notes",
        "/spaces",
        "/spaces/projects",
        "/knowledge/documents/notes",
        "/settings",
      ]) {
        await router.navigate(
          `${path}${path.includes("?") ? "&" : "?"}preview=1&state=error`,
        );
        const html = renderToStaticMarkup(<RouterProvider router={router} />);
        expect(html).not.toContain("preview-control");
        expect(html).not.toContain("Preview sample data");
        expect(html).not.toContain("Showing sample data");
        expect(html).not.toContain("Working notes.md");
        expect(html).not.toContain("Simulate hash conflict");
        expect(menu(html)).not.toContain("preview=1");
      }
    } finally {
      router.dispose();
    }
  });
  test("all menu destinations navigate without sample-mode controls", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/"],
    });
    try {
      await ready(router);
      for (const path of [
        "/",
        "/search",
        "/spaces",
        "/activity",
        "/settings",
      ]) {
        const html = renderToStaticMarkup(<RouterProvider router={router} />);
        expect(menu(html)).toContain(`href="${path}"`);
        await router.navigate(`${path}`);
        expect(router.state.errors).toBeNull();
        const destination = renderToStaticMarkup(
          <RouterProvider router={router} />,
        );
        expect(selected(destination, path)).toBe(true);
        if (path === "/activity") {
          expect(destination).toContain('href="/settings#activity-records"');
          expect(destination).toContain('role="tablist"');
          expect(destination).toContain("Tool calls");
          expect(destination).toContain("Session capture");
          expect(destination).toContain("Activity trace");
          expect(destination).not.toContain('data-active="false"');
        }
      }
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(selected(html, "/")).toBe(false);
      expect(menu(html)).toMatch(
        /href="\/spaces".*href="\/activity".*href="\/settings"/,
      );
      expect(menu(html)).toContain(">Activity</span>");
      expect(menu(html)).not.toContain("Activity log");
      expect(menu(html)).not.toContain("Timeline");
      expect(html).toContain('class="rail-brand-link"');
      expect(html).toContain(
        'aria-label="ContextDepot · Home" title="Home" href="/"',
      );
    } finally {
      router.dispose();
    }
  });

  test("space details select Spaces and direct knowledge links select Search", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/spaces/personal"],
    });
    try {
      await ready(router);
      expect(
        selected(
          renderToStaticMarkup(<RouterProvider router={router} />),
          "/spaces",
        ),
      ).toBe(true);
      await router.navigate("/knowledge/documents/notes");
      expect(
        selected(
          renderToStaticMarkup(<RouterProvider router={router} />),
          "/search",
        ),
      ).toBe(true);
      await router.navigate("/knowledge/documents/notes", {
        state: { from: "/spaces/personal", navigation: "spaces" },
      });
      expect(
        selected(
          renderToStaticMarkup(<RouterProvider router={router} />),
          "/spaces",
        ),
      ).toBe(true);
      await router.navigate(-1);
      expect(
        selected(
          renderToStaticMarkup(<RouterProvider router={router} />),
          "/search",
        ),
      ).toBe(true);
    } finally {
      router.dispose();
    }
  });

  test("pending navigation keeps the current page and exposes busy feedback immediately", async () => {
    await english();
    let release!: () => void;
    const deferred = new Promise<void>((resolve) => {
      release = resolve;
    });
    const routes = appRoutes.map((route) => ({
      ...route,
      children: route.children?.map((child) =>
        child.id === "settings" ? { ...child, loader: () => deferred } : child,
      ),
    }));
    const router = createMemoryRouter(routes, {
      initialEntries: ["/search?q=notes"],
    });
    try {
      await ready(router);
      expect(
        renderToStaticMarkup(<RouterProvider router={router} />),
      ).toContain('class="search-workbench"');
      const navigation = router.navigate("/settings");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(menu(html)).toContain(
        'data-navigation-target="" class="rail-link selected pending rail-settings"',
      );
      expect(selected(html, "/search")).toBe(true);
      expect(selected(html, "/settings")).toBe(false);
      expect(menu(html)).toContain('role="status"');
      expect(html).toContain('aria-busy="true"');
      expect(html).toContain('class="search-workbench"');
      expect(html).not.toContain("data-settings-placeholder");
      release();
      await navigation;
      const loaded = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(selected(loaded, "/settings")).toBe(true);
      expect(menu(loaded)).not.toContain("pending");
    } finally {
      release();
      router.dispose();
    }
  });

  test("a replacement destination wins over an unfinished menu navigation", async () => {
    await english();
    let release!: () => void;
    const deferred = new Promise<null>((resolve) => {
      release = () => resolve(null);
    });
    const routes = appRoutes.map((route) => ({
      ...route,
      children: route.children?.map((child) =>
        child.id === "settings" ? { ...child, loader: () => deferred } : child,
      ),
    }));
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    try {
      await ready(router);
      const first = router.navigate("/settings");
      await router.navigate("/search");
      release();
      await first;
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(router.state.location.pathname).toBe("/search");
      expect(selected(html, "/search")).toBe(true);
      expect(menu(html)).toContain(
        'data-navigation-target="" class="rail-link selected" href="/search"',
      );
      expect(menu(html)).not.toContain("pending");
    } finally {
      release();
      router.dispose();
    }
  });

  test("review routes reserve the queue and only show editor placeholders for a detail", () => {
    for (const pathname of [
      "/reviews",
      "/reviews/context/context-id",
      "/reviews/issues/issue",
    ]) {
      const html = renderToStaticMarkup(<AppLoading pathname={pathname} />);
      expect(html).toContain("page reviews");
      const detail = pathname.includes("/issues/");
      expect(html.includes("review-rows-skeleton")).toBe(!detail);
      expect(html.includes("review-detail-skeleton")).toBe(detail);
      expect(html).not.toContain("review-empty-surface");
      expect(html.includes("review-columns")).toBe(!detail);
      expect(html).not.toContain("review-hint");
    }
  });

  test("startup skeleton provides navigation and page placeholders", () => {
    const html = renderToStaticMarkup(<AppLoading pathname="/" />);
    expect(html).toContain('class="rail"');
    expect(html).toContain('aria-busy="true"');
    expect(html).toContain('role="status"');
    expect(html).toContain('data-slot="skeleton"');
    expect(html).toContain('class="frame frame-home"');
    expect(html).toContain('class="page home"');
    expect(html).toContain('class="home-hero"');
    expect(html).toContain('class="home-hero-art" aria-hidden="true"');
    expect(html).toContain('class="home-dashboard"');
    expect(html).toContain('class="home-updates"');
    expect(html).toContain("header-search-skeleton");
    expect(html).toContain('class="rail-status"');
    expect(html).toContain('class="home-scopes" aria-hidden="true"');
    expect(html).not.toContain('class="home-guide-content"');
    expect(html).not.toContain("<button");
  });

  test("startup on another route does not show the home layout", () => {
    const html = renderToStaticMarkup(<AppLoading pathname="/settings" />);
    expect(html).not.toContain("home-dashboard");
    expect(html).toContain('role="status"');
  });

  test("direct knowledge startup shows a reading skeleton before translations initialize", () => {
    for (const pathname of [
      "/knowledge/documents/record",
      "/knowledge/documents/record/link",
    ]) {
      const html = renderToStaticMarkup(<AppLoading pathname={pathname} />);
      expect(html).toContain('class="knowledge-reader"');
      expect(html).toContain('aria-label="Loading / 加载中"');
      expect(html).not.toContain("home-dashboard");
      expect(html).not.toContain("<button");
    }
  });

  test("scoped reader startup preserves the space and drawer mode", () => {
    for (const pathname of [
      "/spaces/project/documents/record",
      "/spaces/project/documents/record/link",
    ]) {
      const html = renderToStaticMarkup(<AppLoading pathname={pathname} />);
      expect(html).toContain('class="page space"');
      expect(html).toContain("knowledge-reader-loading-overlay");
      expect(html).toContain("knowledge-reader-loading-sheet");
      expect(html).toContain("knowledge-reader-body");
      expect(html).not.toContain("knowledge-reader-toolbar");
      expect(html).not.toContain("<button");
    }
  });

  test("settings startup shares all ten section shells and the first three content layouts", () => {
    const html = renderToStaticMarkup(<AppLoading pathname="/settings" />);
    expect(html.match(/class="settings-section"/g)).toHaveLength(10);
    expect(
      html.match(/class="settings-nav-item" data-placeholder/g),
    ).toHaveLength(10);
    for (const layout of [
      "settings-sidebar",
      "settings-appearance-grid",
      "settings-storage-grid",
      "settings-retrieval-grid",
    ]) {
      expect(html).toContain(layout);
    }
  });

  test("children startup contains the space toolbar and workspace rows", () => {
    const html = renderToStaticMarkup(
      <AppLoading pathname="/spaces/project/children" />,
    );
    expect(html).toContain('class="page space"');
    expect(html).toContain("space-content-region");
    expect(html).toContain("workspace-list");
    expect(html).toContain("space-breadcrumb");
  });

  test("startup on Search preserves the filter, result and reader columns", () => {
    const html = renderToStaticMarkup(<AppLoading pathname="/search" />);
    expect(html).toContain('class="page search"');
    expect(html).toContain("search-page-skeleton");
    expect(html).not.toContain('class="search-page-heading"');
    expect(html).toContain('class="search-box"');
    expect(html).toContain('class="search-controls-pane"');
    expect(html).toContain('class="search-panes"');
    expect(html).toContain('class="search-results-pane"');
    expect(html).toContain('class="search-preview-pane"');
    expect(html.match(/search-result-skeleton/g)).toHaveLength(3);
    expect(html).not.toContain("<button");
  });

  test("navigation to Search does not replace the home layout immediately", async () => {
    await english();
    let release!: () => void;
    const deferred = new Promise<null>((resolve) => {
      release = () => resolve(null);
    });
    const routes = appRoutes.map((route) => ({
      ...route,
      children: route.children?.map((child) =>
        child.id === "search" ? { ...child, loader: () => deferred } : child,
      ),
    }));
    const router = createMemoryRouter(routes, {
      initialEntries: ["/"],
    });
    try {
      await ready(router);
      const navigation = router.navigate("/search?q=notes");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain('class="page home"');
      expect(html).toContain("home-dashboard");
      expect(html).not.toContain("search-page-skeleton");
      release();
      await navigation;
      const loaded = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(loaded).not.toContain("search-page-skeleton");
      expect(loaded).toContain('class="search-workbench"');
    } finally {
      release();
      router.dispose();
    }
  });

  test("navigation to home keeps the Search layout until the initial delay elapses", async () => {
    await english();
    let release!: () => void;
    const deferred = new Promise<null>((resolve) => {
      release = () => resolve(null);
    });
    const routes = appRoutes.map((route) => ({
      ...route,
      children: route.children?.map((child) =>
        child.id === "home" ? { ...child, loader: () => deferred } : child,
      ),
    }));
    const router = createMemoryRouter(routes, {
      initialEntries: ["/search?q=notes"],
    });
    try {
      await ready(router);
      const navigation = router.navigate("/");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain('class="page search"');
      expect(html).toContain('class="search-workbench"');
      expect(html).not.toContain('class="home-skeleton"');
      release();
      await navigation;
      const loaded = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(loaded).not.toContain('class="home-skeleton"');
      expect(loaded).toContain('class="home-dashboard"');
    } finally {
      release();
      router.dispose();
    }
  });
});

describe("Header preferences", () => {
  test("settings expose explicit browser preferences without deployment defaults", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/settings"],
    });
    try {
      await ready(router);
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain('aria-label="Theme: System"');
      expect(html).toContain('aria-label="Language: English"');
      expect(html).not.toContain("Use deployment default");
      expect(html).not.toContain("Following deployment default");
    } finally {
      router.dispose();
    }
  });

  test("the activity settings fragment targets the section after session memory", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/settings#activity-records"],
    });
    try {
      await ready(router);
      expect(router.state.location.hash).toBe("#activity-records");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain('href="#activity-records"');
      expect(html).toMatch(
        /id="session-memory".*id="activity-records".*id="access-keys"/,
      );
      expect(html).not.toContain('role="switch" id="activity-records-enabled"');
    } finally {
      router.dispose();
    }
  });

  test("language loading announces status and prevents duplicate selection", async () => {
    await english();
    const html = renderToStaticMarkup(
      <Header
        theme="dark"
        lang="en"
        languagePending
        onTheme={() => {}}
        onLanguage={() => {}}
      />,
    );
    const button = html.match(
      /<button[^>]*aria-label="Language: Loading"[^>]*>/,
    )?.[0];
    expect(button).toBeDefined();
    expect(button).toContain('disabled=""');
    expect(button).toContain('aria-busy="true"');
    expect(html).toContain('role="status"');
    expect(html).toContain('aria-label="Theme: Dark"');
  });
});

describe("Recoverable route states", () => {
  test("the explicit 404 route renders the same recoverable page without redirecting unknown addresses", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/404"],
    });
    try {
      await ready(router);
      expect(router.state.matches.at(-1)?.route.id).toBe("not-found-page");
      expect(router.state.location.pathname).toBe("/404");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain("Page not found");
      expect(html).toContain('data-layout="fullscreen"');
      expect(html).toContain('href="/search"');
      await router.navigate("/unknown/record?source=notes#details");
      expect(router.state.matches.at(-1)?.route.id).toBe("not-found");
      expect(router.state.location.pathname).toBe("/unknown/record");
      expect(router.state.location.search).toBe("?source=notes");
      expect(router.state.location.hash).toBe("#details");
      await router.navigate("/");
      expect(router.state.errors).toBeNull();
      expect(router.state.matches.at(-1)?.route.id).toBe("home");
    } finally {
      router.dispose();
    }
  });

  test("unknown addresses keep the address and provide a fullscreen state with a working return", async () => {
    await english();
    const router = createMemoryRouter(appRoutes, {
      initialEntries: ["/missing/page?q=notes"],
    });
    try {
      await ready(router);
      expect(router.state.location.pathname).toBe("/missing/page");
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain("Page not found");
      expect(html).toContain('data-layout="fullscreen"');
      expect(html).toContain("Return home");
      expect(menu(html)).toContain('href="/settings"');
      expect(html).toContain('class="topbar"');
      expect(html).not.toMatch(/<footer\b/);
      await router.navigate("/");
      expect(router.state.errors).toBeNull();
      expect(router.state.matches.at(-1)?.route.id).toBe("home");
    } finally {
      router.dispose();
    }
  });

  test.each([403, 404, 503])(
    "route HTTP %i exposes the appropriate layout and recovery actions",
    async (status) => {
      await english();
      const routes = appRoutes.map((route) => ({
        ...route,
        children: route.children?.map((child) =>
          child.id === "spaces"
            ? {
                ...child,
                loader: () => {
                  throw new Response(null, { status });
                },
              }
            : child,
        ),
      }));
      const router = createMemoryRouter(routes, {
        initialEntries: ["/spaces"],
      });
      try {
        await ready(router);
        const html = renderToStaticMarkup(<RouterProvider router={router} />);
        expect(html).toContain(
          status === 403
            ? "Access is unavailable"
            : status === 404
              ? "Page not found"
              : "Unable to load this page",
        );
        expect(html).toContain('class="topbar"');
        expect(html).toContain(
          `data-layout="${status === 403 ? "contained" : "fullscreen"}"`,
        );
        expect(menu(html)).toContain('href="/search"');
        expect(html).toContain("Return home");
        expect(html.includes("Reload page")).toBe(status === 503);
        await router.navigate("/search");
        expect(router.state.errors).toBeNull();
      } finally {
        router.dispose();
      }
    },
  );

  test("a failed lazy module uses the fullscreen state and another page remains usable", async () => {
    await english();
    const routes = appRoutes.map((route) => ({
      ...route,
      children: route.children?.map((child) =>
        child.id === "settings"
          ? {
              ...child,
              lazy: lazyPage(() =>
                Promise.reject(new Error("test module unavailable")),
              ),
            }
          : child,
      ),
    }));
    const router = createMemoryRouter(routes, {
      initialEntries: ["/settings"],
    });
    try {
      await ready(router);
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain("Unable to load this page");
      expect(html).toContain('data-layout="fullscreen"');
      expect(html).toContain('class="topbar"');
      expect(menu(html)).toContain('href="/spaces"');
      expect(html).not.toContain("test module unavailable");
      await router.navigate("/spaces");
      expect(router.state.errors).toBeNull();
    } finally {
      router.dispose();
    }
  });

  test("a root failure provides the fullscreen state with usable return actions", async () => {
    await english();
    let unavailable = true;
    const routes = appRoutes.map((route) => ({
      ...route,
      loader: () => {
        if (unavailable) throw new Response(null, { status: 503 });
        return null;
      },
    }));
    const router = createMemoryRouter(routes, { initialEntries: ["/"] });
    try {
      await ready(router);
      const html = renderToStaticMarkup(<RouterProvider router={router} />);
      expect(html).toContain("Unable to load this page");
      expect(html).toContain('data-layout="fullscreen"');
      // A root failure must not render the shell that may have caused it.
      expect(html).not.toContain('class="topbar"');
      expect(html).not.toContain('class="rail"');
      expect(html).toContain('href="/"');
      expect(html).toContain('href="/spaces"');
      expect(html).toContain("Reload page");
      unavailable = false;
      await router.navigate("/spaces");
      expect(router.state.errors).toBeNull();
      expect(
        renderToStaticMarkup(<RouterProvider router={router} />),
      ).toContain('class="topbar"');
    } finally {
      router.dispose();
    }
  });

  test.each(["/spaces", "/spaces/project", "/settings"])(
    "startup %s uses the destination layout before translations initialize",
    (pathname) => {
      const html = renderToStaticMarkup(<AppLoading pathname={pathname} />);
      expect(html).toContain(
        pathname === "/settings"
          ? "data-settings-placeholder"
          : "spaces-page-skeleton",
      );
      if (pathname === "/settings") {
        expect(html).toContain('inert="" data-settings-placeholder');
        for (const button of html.match(/<button\b[^>]*>/g) ?? []) {
          expect(button).toContain('disabled=""');
        }
      } else {
        expect(html).not.toContain("<button");
      }
      expect(html).not.toContain("home-dashboard");
    },
  );
});

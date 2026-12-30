import { MemoryRouter } from "react-router";
import {
  afterAll,
  afterEach,
  beforeAll,
  describe,
  expect,
  test,
} from "bun:test";
import { Window } from "happy-dom";
import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { Summary } from "../../src/features/reviews/summary-context";
import { renderToStaticMarkup } from "react-dom/server";
import { parseOutcomes } from "../../src/features/settings/settings-api";
import { SessionMemoryFields } from "../../src/features/settings/SessionMemoryFields";
import { SessionMemorySettings } from "../../src/features/settings/SessionMemorySettings";
import { httpClient } from "../../src/lib/http-client";
import captureStatistics from "../fixtures/capture-statistics.json";
import { initializeI18n } from "../../src/lib/i18n";

const window = new Window({ url: "http://localhost/settings" });
const originalGlobals = new Map<string, PropertyDescriptor | undefined>();
let root: Root;
let container: HTMLElement;
const qualityDefaults = {
  enableShortSummaries: false,
  enableDecisionReview: false,
  enableQuoteRecovery: false,
  enableEvidenceIds: false,
  enableIndependentAttributes: false,
  enableVectorGapRecovery: false,
};
let quality = { ...qualityDefaults };
let enabled = true;
let enableInlineProjectRouting = false;
let allowActivityEvidence = false;
let allowCaptureEvidence = false;
let captureEvidenceAvailable = true;
let refreshCount = 0;
let getFails = false;
let putFails = false;
let persistFailedPut = false;
let getCount = 0;
let puts: boolean[] = [];
let getGate: Promise<void> | undefined;
let putGate: Promise<void> | undefined;
let releaseGet: (() => void) | undefined;
let releasePut: (() => void) | undefined;
function holdGet() {
  getGate = new Promise((resolve) => {
    releaseGet = resolve;
  });
}
function holdPut() {
  putGate = new Promise((resolve) => {
    releasePut = resolve;
  });
}
const { outcomes, processing } = captureStatistics;
let queue = processing;
let outcomeRequests: string[] = [];
let qualityWrites = 0;
let processingRequests = 0;
let outcomeResponse: () => Response | Promise<Response> = () =>
  Response.json(outcomes);
const server = Bun.serve({
  port: 0,
  async fetch(request) {
    const url = new URL(request.url);
    if (url.pathname === "/api/settings/agent-sessions/outcomes") {
      outcomeRequests.push(request.method + " " + url.pathname + url.search);
      return outcomeResponse();
    }
    if (url.pathname === "/api/settings/agent-sessions/processing") {
      processingRequests++;
      return Response.json({ ...queue, enabled });
    }
    if (request.method === "PUT") {
      const entries = Object.entries(await request.json());
      const [field, value] = entries[0] ?? [];
      if (
        entries.length !== 1 ||
        typeof field !== "string" ||
        typeof value !== "boolean" ||
        request.headers.get("X-ContextDepot-Management") !== "web"
      )
        return new Response(null, { status: 400 });
      if (field === "enabled") puts.push(value);
      if (Object.hasOwn(quality, field)) qualityWrites++;
      await putGate;
      if (!putFails || persistFailedPut) {
        if (field === "enabled") enabled = value;
        else if (field === "enableInlineProjectRouting")
          enableInlineProjectRouting = value;
        else if (field === "allowActivityEvidence")
          allowActivityEvidence = value;
        else if (field === "allowCaptureEvidence") allowCaptureEvidence = value;
        else if (Object.hasOwn(quality, field))
          quality[field as keyof typeof quality] = value;
        else return new Response(null, { status: 400 });
      }
      if (putFails) return new Response(null, { status: 503 });
    } else {
      getCount++;
      await getGate;
      if (getFails) return new Response(null, { status: 503 });
    }
    return Response.json({
      enabled,
      allowActivityEvidence,
      allowCaptureEvidence,
      enableInlineProjectRouting,
      enableWorkspaceRecovery: false,
      workspaceRecoveryHours: 24,
      ...quality,
      captureEvidenceAvailable,
    });
  },
});
const baseURL = httpClient.defaults.baseURL;

async function language(lang: "en" | "zh") {
  await initializeI18n(lang, async (requested) => {
    const locale = requested === "zh" ? "zh-CN" : "en-US";
    return Object.assign(
      {},
      ...(await Promise.all(
        ["application-settings", "ui-states", "navigation-and-actions"].map(
          (file) =>
            Bun.file(
              new URL(
                `../../../../locales/${locale}/${file}.json`,
                import.meta.url,
              ),
            ).json(),
        ),
      )),
    );
  });
}
beforeAll(() => {
  for (const [key, value] of Object.entries({
    window,
    document: window.document,
    navigator: window.navigator,
    HTMLElement: window.HTMLElement,
    HTMLButtonElement: window.HTMLButtonElement,
    HTMLFormElement: window.HTMLFormElement,
    Node: window.Node,
    requestAnimationFrame: window.requestAnimationFrame.bind(window),
    cancelAnimationFrame: window.cancelAnimationFrame.bind(window),
    getComputedStyle: window.getComputedStyle.bind(window),
    IS_REACT_ACT_ENVIRONMENT: true,
  })) {
    originalGlobals.set(key, Object.getOwnPropertyDescriptor(globalThis, key));
    Object.defineProperty(globalThis, key, {
      configurable: true,
      writable: true,
      value,
    });
  }
  httpClient.defaults.baseURL = `${server.url}api`;
});
afterEach(async () => {
  releaseGet?.();
  releasePut?.();
  if (root) await act(() => root.unmount());
  container?.remove();
  enabled = true;
  quality = { ...qualityDefaults };
  enableInlineProjectRouting = false;
  allowActivityEvidence = false;
  allowCaptureEvidence = false;
  getFails = false;
  captureEvidenceAvailable = true;
  refreshCount = 0;
  putFails = false;
  persistFailedPut = false;
  queue = processing;
  outcomeRequests = [];
  qualityWrites = 0;
  processingRequests = 0;
  outcomeResponse = () => Response.json(outcomes);
  puts = [];
  getCount = 0;
  getGate = undefined;
  putGate = undefined;
  releaseGet = undefined;
  releasePut = undefined;
});
afterAll(() => {
  httpClient.defaults.baseURL = baseURL;
  server.stop(true);
  for (const [key, descriptor] of originalGlobals) {
    if (descriptor) Object.defineProperty(globalThis, key, descriptor);
    else Reflect.deleteProperty(globalThis, key);
  }
  void window.happyDOM.close();
});
async function mount(lang: "en" | "zh" = "en") {
  await language(lang);
  container = document.createElement("div");
  document.body.append(container);
  root = createRoot(container);
  await act(() =>
    root.render(
      <Summary.Provider
        value={{
          pending: false,
          refresh: () => {
            refreshCount++;
          },
        }}
      >
        <MemoryRouter>
          <SessionMemorySettings />
        </MemoryRouter>
      </Summary.Provider>,
    ),
  );
}
async function until(check: () => boolean) {
  for (let i = 0; i < 100; i++) {
    if (check()) return;
    await act(async () => {
      await Bun.sleep(10);
    });
  }
  throw new Error(`UI condition not reached: ${container.innerHTML}`);
}
const control = () =>
  container.querySelector<HTMLButtonElement>('[role="switch"]');
async function click(element: HTMLElement) {
  await act(() => element.click());
}
const retry = () =>
  Array.from(container.querySelectorAll("button")).find((button) =>
    button.textContent?.includes("Retry"),
  )!;

describe("Session memory settings", () => {
  test("route placeholder reserves all switches without exposing interactive controls", async () => {
    await language("zh");
    const placeholder = document.createElement("section");
    placeholder.innerHTML = renderToStaticMarkup(
      <SessionMemoryFields placeholder />,
    );
    expect(
      placeholder.querySelectorAll(".settings-session-memory-toggle"),
    ).toHaveLength(11);
    expect(
      placeholder.querySelector("#review-evidence-label")?.textContent,
    ).toContain("允许在知识审核中查看捕获证据");
    expect(placeholder.querySelector("button,a[href]")).toBeNull();
  });

  test("waits for the authoritative initial enabled value instead of guessing a default", async () => {
    holdGet();
    await mount();
    expect(control()).toBeNull();
    expect(container.textContent).toContain("Checking whether this is enabled");
    expect(container.querySelector('[aria-label="Loading"]')).not.toBeNull();
    releaseGet!();
    await until(() => control() !== null);
    expect(control()!.getAttribute("aria-checked")).toBe("true");
    expect(
      control()!.getAttribute("aria-labelledby") ?? control()!.id,
    ).toBeTruthy();
    expect(
      container.querySelector('label[for="session-memory-enabled"]')
        ?.textContent,
    ).toBe("Enable session memory");
    expect(puts).toEqual([]);
  });

  test("keeps scope with the switch and separates lifecycle guidance from setup requirements", async () => {
    await mount();
    await until(() => control() !== null);
    const scope = container.querySelector("#session-memory-scope");
    const toggle = container.querySelector(".settings-session-memory-toggle");
    expect(toggle?.contains(scope)).toBe(true);
    expect(control()!.getAttribute("aria-describedby")?.split(" ")).toEqual([
      "session-memory-state",
      "session-memory-scope",
    ]);
    const disabled = container.querySelector(
      'section[aria-labelledby="session-memory-disabled-title"]',
    );
    const requirements = container.querySelector(
      'section[aria-labelledby="session-memory-requirements-title"]',
    );
    expect(disabled?.querySelector("h3")?.textContent).toBe("When disabled");
    expect(disabled?.textContent).toContain(
      "only conversations still within their storage time limit",
    );
    expect(requirements?.querySelector("h3")?.textContent).toBe(
      "Before you start",
    );
    expect(requirements?.textContent).toContain("Chat model");
    const link = requirements?.querySelector('a[href="#inference"]');
    expect(link?.textContent).toBe("Set up chat model");
    expect(link?.querySelector('svg[aria-hidden="true"]')).not.toBeNull();
    expect(disabled?.querySelector("a")).toBeNull();
    expect(container.querySelector(".settings-inline-note")).toBeNull();
  });

  test("activity evidence needs its own permission and never enables review access", async () => {
    await mount("zh");
    const control = () =>
      container.querySelector<HTMLButtonElement>("#activity-evidence-enabled");
    await until(() => !!control());
    expect(control()?.getAttribute("aria-checked")).toBe("false");
    await click(control()!);
    await until(() => allowActivityEvidence);
    expect(allowCaptureEvidence).toBe(false);
  });

  test("quality controls persist independently across languages and leave permissions unchanged", async () => {
    await mount("zh");
    const controls = () =>
      Array.from(
        container.querySelectorAll<HTMLButtonElement>(
          '.settings-capture-quality [role="switch"]',
        ),
      );
    await until(() => controls().length === 6);
    expect(container.textContent).toContain("捕获质量优化");
    const fields = Object.keys(quality) as (keyof typeof quality)[];
    for (const [index, field] of fields.entries()) {
      await click(controls()[index]!);
      await until(
        () => controls()[index]?.getAttribute("aria-checked") === "true",
      );
      expect(quality[field]).toBe(true);
      expect(Object.values(quality).filter(Boolean)).toHaveLength(index + 1);
    }
    await act(() => root.unmount());
    container.remove();
    await mount("en");
    await until(() => controls().length === 6);
    expect(container.textContent).toContain("Capture quality");
    expect(
      controls().every((item) => item.getAttribute("aria-checked") === "true"),
    ).toBe(true);
    await click(controls()[0]!);
    await until(() => controls()[0]?.getAttribute("aria-checked") === "false");
    expect(Object.values(quality).filter(Boolean)).toHaveLength(5);
    expect(enabled).toBe(true);
    expect(allowCaptureEvidence).toBe(false);
    expect(enableInlineProjectRouting).toBe(false);
    expect(puts).toEqual([]);
  });

  for (const committed of [false, true]) {
    test(
      "quality save failure reloads the persisted value when committed is " +
        committed,
      async () => {
        quality.enableShortSummaries = true;
        await mount();
        const evidenceIds = () =>
          container.querySelector<HTMLButtonElement>("#evidence-ids-enabled");
        await until(() => !!evidenceIds());
        putFails = true;
        persistFailedPut = committed;
        await click(evidenceIds()!);
        await until(() => getCount === 2 && evidenceIds()?.disabled === false);
        expect(evidenceIds()?.getAttribute("aria-checked")).toBe(
          String(committed),
        );
        expect(
          container
            .querySelector("#short-summaries-enabled")
            ?.getAttribute("aria-checked"),
        ).toBe("true");
        expect(container.textContent).toContain(
          "Your change may already be saved",
        );
        expect(puts).toEqual([]);
      },
    );
  }

  test("inline routing saves independently and reconciles a lost acknowledgement", async () => {
    allowCaptureEvidence = true;
    await mount("zh");
    const routing = () =>
      container.querySelector<HTMLButtonElement>(
        "#inline-project-routing-enabled",
      );
    await until(() => !!routing());
    expect(container.textContent).toContain("识别反引号中的项目名");
    expect(routing()?.getAttribute("aria-checked")).toBe("false");
    await click(routing()!);
    await until(() => routing()?.getAttribute("aria-checked") === "true");
    await act(() => root.unmount());
    container.remove();
    await mount("en");
    await until(() => routing()?.getAttribute("aria-checked") === "true");
    expect(container.textContent).toContain(
      "Recognize project names in backticks",
    );
    putFails = persistFailedPut = true;
    await click(routing()!);
    await until(() => routing()?.getAttribute("aria-checked") === "false");
    expect(enabled).toBe(true);
    expect(allowCaptureEvidence).toBe(true);
    expect(puts).toEqual([]);
  });

  test("saves review evidence independently and restores both settings on reload", async () => {
    await mount("zh");
    const evidence = () =>
      container.querySelector<HTMLButtonElement>("#review-evidence-enabled");
    await until(() => !!evidence());
    expect(evidence()!.getAttribute("aria-checked")).toBe("false");
    await click(evidence()!);
    await until(() => evidence()?.getAttribute("aria-checked") === "true");
    expect(puts).toEqual([]);
    await click(control()!);
    await until(() => control()?.getAttribute("aria-checked") === "false");
    await act(() => root.unmount());
    container.remove();
    await mount("en");
    await until(() => evidence()?.getAttribute("aria-checked") === "true");
    expect(control()?.getAttribute("aria-checked")).toBe("false");
    await click(evidence()!);
    await until(() => evidence()?.getAttribute("aria-checked") === "false");
    expect(puts).toEqual([false]);
  });

  test("keeps revocation and session memory available when the key cannot be opened", async () => {
    allowCaptureEvidence = true;
    captureEvidenceAvailable = false;
    await mount();
    const evidence = () =>
      container.querySelector<HTMLButtonElement>("#review-evidence-enabled");
    await until(() => !!evidence());
    expect(container.querySelector("#review-evidence-state")?.textContent).toBe(
      "Evidence unavailable",
    );
    expect(evidence()!.disabled).toBe(false);
    await click(evidence()!);
    await until(() => evidence()?.getAttribute("aria-checked") === "false");
    expect(evidence()!.disabled).toBe(true);
    expect(control()!.disabled).toBe(false);
  });

  test("refreshes review counts after reconciling a lost evidence response", async () => {
    allowCaptureEvidence = true;
    await mount();
    const evidence = () =>
      container.querySelector<HTMLButtonElement>("#review-evidence-enabled");
    await until(() => !!evidence());
    putFails = true;
    persistFailedPut = true;
    await click(evidence()!);
    await until(
      () =>
        getCount === 2 && evidence()?.getAttribute("aria-checked") === "false",
    );
    expect(refreshCount).toBe(1);
  });

  test("auto-saves capture changes and blocks duplicate input while saving", async () => {
    await mount();
    await until(() => control() !== null);
    holdPut();
    // Two events in one React batch also exercise the synchronous request guard.
    await act(() => {
      control()!.click();
      control()!.click();
    });
    await until(() => puts.length === 1);
    expect(control()!.disabled).toBe(true);
    expect(container.textContent).toContain("Saving");
    await click(control()!);
    expect(puts).toEqual([false]);
    releasePut!();
    await until(
      () =>
        control()?.getAttribute("aria-checked") === "false" &&
        !control()!.disabled,
    );
    await click(control()!);
    await until(
      () =>
        control()?.getAttribute("aria-checked") === "true" &&
        !control()!.disabled,
    );
    expect(puts).toEqual([false, true]);
    expect(enabled).toBe(true);
  });

  test("initial load failure exposes retry and never offers a guessed switch", async () => {
    getFails = true;
    await mount();
    await until(() => retry() !== undefined);
    expect(control()).toBeNull();
    expect(container.querySelector('[role="alert"]')).not.toBeNull();
    getFails = false;
    await click(retry());
    await until(() => control() !== null);
    expect(control()!.getAttribute("aria-checked")).toBe("true");
    expect(getCount).toBe(2);
  });

  test("failed save reloads an authoritative persisted result before allowing another toggle", async () => {
    enabled = false;
    await mount();
    await until(() => control() !== null);
    expect(control()!.getAttribute("aria-checked")).toBe("false");
    putFails = true;
    persistFailedPut = true;
    holdGet();
    await click(control()!);
    await until(() => getCount === 2);
    expect(control()).toBeNull();
    expect(container.textContent).toContain("Your change may already be saved");
    expect(container.textContent).toContain("Checking whether this is enabled");
    releaseGet!();
    await until(() => control() !== null);
    expect(control()!.getAttribute("aria-checked")).toBe("true");
    expect(control()!.disabled).toBe(false);
    expect(puts).toEqual([true]);
  });

  test("failed reconciliation stays blocked and retry reloads without repeating the uncertain PUT", async () => {
    await mount();
    await until(() => control() !== null);
    putFails = true;
    getFails = true;
    await click(control()!);
    await until(
      () => getCount === 2 && retry() !== undefined && !retry().disabled,
    );
    expect(control()).toBeNull();
    getFails = false;
    await click(retry());
    await until(() => control() !== null);
    expect(control()!.getAttribute("aria-checked")).toBe("true");
    expect(getCount).toBe(3);
    expect(puts).toEqual([false]);
  });

  test("both locales explain global live scope, paused expiry, saved memory and client requirements with an inference link", async () => {
    // Guidance is visible while paused. Keep unrelated outcome requests out of the locale switch.
    enabled = false;
    for (const lang of ["en", "zh"] as const) {
      if (lang === "en") {
        await mount(lang);
        await until(() => control() !== null);
      } else
        await act(async () => {
          await language(lang);
        });
      const text = container.textContent!;
      for (const part of lang === "en"
        ? [
            "Session memory",
            "When disabled",
            "Before you start",
            "applies across the application without a restart",
            "Other instances may take a moment to update",
            "Supporting user quotes remain with saved knowledge long-term",
            "New conversations will no longer be recorded",
            "waiting to be turned into memories will be paused",
            "Work already started may still save memories",
            "Existing memories will not be deleted",
            "Pausing does not extend that limit",
            "only conversations still within their storage time limit",
            "Chat model",
            "configure capture in your client",
            "Use native MCP Hooks for Codex, the extension for Pi or ThinkRail",
            "an explicitly enabled Skill session workflow",
            "This switch alone does not start capture",
            "Automatic space selection is a preview",
            "vector-based space lookup also needs a search model",
          ]
        : [
            "会话记忆",
            "关闭后",
            "使用前",
            "此设置对整个应用生效，无需重启",
            "其他实例可能稍后生效",
            "用户原文片段会随知识长期保存",
            "不再记录新的对话",
            "尚未整理的内容会暂停处理",
            "已经开始整理的内容可能仍会保存",
            "已有记忆不会删除",
            "保存期限不会延长",
            "尚未超过保存期限",
            "对话模型",
            "按客户端配置捕获",
            "Codex 使用原生 MCP Hook，Pi 或 ThinkRail 使用扩展",
            "显式启用 Skill 会话工作流",
            "只打开这里的开关不会开始捕获",
            "自动选择空间仍处于预览阶段",
            "向量查找候选空间还需搜索模型",
          ])
        expect(text).toContain(part);
      expect(
        container.querySelector('a[href="#inference"]')?.textContent,
      ).toContain(lang === "en" ? "Set up chat model" : "设置对话模型");
      expect(control()!.getAttribute("aria-describedby")).toContain(
        "session-memory-scope",
      );
    }
  });
});

const outcomeRefresh = () =>
  container.querySelector<HTMLButtonElement>(".capture-outcomes header button");
const countShown = (amount: number) =>
  Array.from(container.querySelectorAll(".capture-counts h4 strong")).some(
    (dd) => dd.textContent?.trim() === String(amount),
  );

describe("Recent capture outcomes", () => {
  // Grouped signatures: 3 reuse-only pairs, 2 mixed pairs, 1 excluded pair, 1 invalid order.
  const partition = { reuseOnly: 3, reuseWithExclusions: 2, noneAccepted: 1 };
  const grouped = {
    ...outcomes,
    turns: {
      total: 7,
      failed: 0,
      withCreated: 0,
      withoutCreated: 6,
      noDurableKnowledge: 0,
      other: 1,
    },
    candidates: {
      total: 12,
      created: 0,
      reused: 8,
      rejected: 3,
      skipped: 1,
      rejectionReasons: {
        invalid_evidence: 2,
        semantic_mismatch: 0,
        insufficient_support: 1,
        safety_rejected: 0,
      },
      skipReasons: {
        conflict: 1,
        supersedes: 0,
        refinement: 0,
        uncertain_relation: 0,
        recall_incomplete: 0,
      },
    },
    withoutCreatedBreakdown: partition,
  };

  test("isolates bad breakdowns from valid base totals and supports legacy snapshots", () => {
    const legacy = parseOutcomes(outcomes);
    expect(legacy.enabled && legacy.withoutCreatedBreakdown).toBeUndefined();
    for (const value of [
      null,
      {},
      { ...partition, noneAccepted: 2 },
      { ...partition, noneAccepted: -1, reuseOnly: 5 },
      { ...partition, reuseOnly: 2.5, noneAccepted: 1.5 },
      { ...partition, reuseOnly: Number.MAX_SAFE_INTEGER + 1 },
      { ...partition, reuseOnly: 1, noneAccepted: 3 },
    ]) {
      const result = parseOutcomes({
        ...grouped,
        withoutCreatedBreakdown: value,
      });
      expect(result.enabled && result.withoutCreatedBreakdown).toBeNull();
      expect(result.enabled && result.turns.total).toBe(7);
    }
    const badReuse = parseOutcomes({
      ...grouped,
      candidates: { ...grouped.candidates, reused: 4, total: 8 },
    });
    expect(badReuse.enabled && badReuse.withoutCreatedBreakdown).toBeNull();
  });

  test("expands non-creation independently, preserves it on save and clears stale details on refresh", async () => {
    outcomeResponse = () => Response.json(grouped);
    await mount("zh");
    await until(() => countShown(12));
    const details = () =>
      container.querySelector<HTMLElement>("#capture-without-created");
    const toggle = container.querySelector<HTMLButtonElement>(
      '[aria-controls="capture-without-created"]',
    )!;
    expect(details()?.hidden).toBe(true);
    await click(toggle);
    expect(toggle.getAttribute("aria-expanded")).toBe("true");
    expect(
      Array.from(details()!.querySelectorAll("dl"), (item) => item.textContent),
    ).toEqual(["仅复用3", "部分复用2", "全部未采用1"]);
    await click(
      container.querySelector<HTMLButtonElement>(
        '[aria-controls="capture-rejected"]',
      )!,
    );
    const option = container.querySelector<HTMLButtonElement>(
      "#short-summaries-enabled",
    )!;
    const processingRefresh = container.querySelector<HTMLButtonElement>(
      ".capture-processing:not(.capture-outcomes) header button",
    )!;
    await until(() => !processingRefresh.disabled);
    await click(processingRefresh);
    await until(() => processingRequests === 2 && !processingRefresh.disabled);
    expect(details()?.hidden).toBe(false);
    option.focus();
    holdPut();
    try {
      await click(option);
      await until(() => qualityWrites === 1);
      expect(option.disabled).toBe(false);
      expect(option.getAttribute("aria-disabled")).toBe("true");
      expect(document.activeElement === option).toBe(true);
      await click(option);
      expect(details()?.hidden).toBe(false);
    } finally {
      releasePut!();
    }
    await until(() => option.getAttribute("aria-checked") === "true");
    expect(option.hasAttribute("aria-disabled")).toBe(false);
    expect(document.activeElement === option).toBe(true);
    expect(qualityWrites).toBe(1);
    expect(details()?.hidden).toBe(false);
    expect(
      container.querySelector<HTMLElement>("#capture-rejected")?.hidden,
    ).toBe(false);
    expect(outcomeRequests).toHaveLength(1);
    outcomeResponse = () =>
      Response.json({ ...grouped, withoutCreatedBreakdown: null });
    await click(outcomeRefresh()!);
    await until(() => !!container.textContent?.includes("暂时无法细分"));
    expect(details()).toBeNull();
    expect(countShown(12)).toBe(true);
  });

  test("keeps a valid zero breakdown as a plain count when all turns created items", async () => {
    outcomeResponse = () =>
      Response.json({
        ...grouped,
        turns: {
          ...grouped.turns,
          total: 7,
          withCreated: 6,
          withoutCreated: 0,
        },
        candidates: { ...grouped.candidates, created: 6, reused: 2 },
        withoutCreatedBreakdown: {
          reuseOnly: 0,
          reuseWithExclusions: 0,
          noneAccepted: 0,
        },
      });
    await mount("zh");
    await until(() => countShown(12));
    expect(
      container.querySelector('[aria-controls="capture-without-created"]'),
    ).toBeNull();
    expect(container.textContent).not.toContain("暂时无法细分");
    expect(container.textContent).toContain("有候选但未新增0");
  });

  test("clears a stale breakdown on refresh and access denial", async () => {
    outcomeResponse = () => Response.json(grouped);
    await mount();
    await until(() => countShown(12));
    const trigger = () =>
      container.querySelector<HTMLButtonElement>(
        '[aria-controls="capture-without-created"]',
      );
    await click(trigger()!);
    expect(
      container.querySelector("#capture-without-created")?.textContent,
    ).toContain("Partial reuse");
    const { promise, resolve } = Promise.withResolvers<Response>();
    outcomeResponse = () => promise;
    try {
      await click(outcomeRefresh()!);
      await until(() => outcomeRequests.length === 2);
      expect(trigger()).toBeNull();
      expect(container.querySelector("#capture-without-created")).toBeNull();
    } finally {
      resolve(new Response(null, { status: 403 }));
    }
    await until(
      () => !!container.querySelector(".capture-outcomes [role=alert]"),
    );
    expect(container.textContent).not.toContain("Partial reuse");
  });

  test("rejects inconsistent totals and omits counters when disabled", () => {
    expect(() =>
      parseOutcomes({ ...outcomes, turns: { ...outcomes.turns, total: 36 } }),
    ).toThrow();
    expect(() =>
      parseOutcomes({
        ...outcomes,
        candidates: {
          ...outcomes.candidates,
          skipReasons: { ...outcomes.candidates.skipReasons, conflict: 4 },
        },
      }),
    ).toThrow();
    expect(parseOutcomes({ ...outcomes, enabled: false })).toEqual({
      enabled: false,
      asOf: outcomes.asOf,
    });
  });

  test("does not request outcomes before settings load or when capture is off", async () => {
    enabled = false;
    holdGet();
    await mount("zh");
    expect(outcomeRequests).toEqual([]);
    releaseGet!();
    await until(() => control()?.getAttribute("aria-checked") === "false");
    expect(container.querySelector(".capture-outcomes")).toBeNull();
    expect(outcomeRequests).toEqual([]);
    await click(control()!);
    await until(() => countShown(64));
    expect(outcomeRequests).toHaveLength(1);
  });

  test("formats large counts and keeps refresh focus while preventing duplicate requests", async () => {
    outcomeResponse = () =>
      Response.json({
        ...outcomes,
        turns: { ...outcomes.turns, total: 12345, other: 12311 },
      });
    await mount("zh");
    await until(() => !!container.textContent?.includes("12,345"));
    const refresh = outcomeRefresh()!;
    const { promise, resolve } = Promise.withResolvers<Response>();
    outcomeResponse = () => promise;
    refresh.focus();
    try {
      await click(refresh);
      await until(() => outcomeRequests.length === 2);
      expect(refresh.getAttribute("aria-disabled")).toBe("true");
      expect(refresh.disabled).toBe(false);
      expect(container.textContent).not.toContain("12,345");
      await click(refresh);
      expect(outcomeRequests).toHaveLength(2);
    } finally {
      resolve(Response.json(outcomes));
    }
    await until(() => countShown(64));
    expect(document.activeElement === refresh).toBe(true);
    expect(outcomeRequests).toHaveLength(2);
  });

  test("shows an empty scope without implying a successful capture", async () => {
    const empty = JSON.parse(
      JSON.stringify(outcomes, (_, value) =>
        typeof value === "number" ? 0 : value,
      ),
    );
    queue = { ...processing, queued: 0, processing: 0, deferred: 0 };
    outcomeResponse = () => Response.json(empty);
    await mount("zh");
    await until(
      () => !!container.textContent?.includes("当前范围内没有可见的已结束回合"),
    );
    expect(container.querySelector(".capture-outcomes dd")).toBeNull();
    const help = container.querySelector<HTMLButtonElement>(
      '[aria-controls="capture-help"]',
    )!;
    await click(help);
    await until(
      () => !!container.textContent?.includes("两个快照范围内均无可见回合"),
    );
    // The empty hint disappears as soon as refresh starts, before the server receives it.
    const { promise, resolve } = Promise.withResolvers<Response>();
    outcomeResponse = () => promise;
    try {
      await click(outcomeRefresh()!);
      await until(() => outcomeRequests.length === 2);
      expect(
        container.querySelector(".capture-outcomes")?.getAttribute("aria-busy"),
      ).toBe("true");
      expect(container.textContent).not.toContain("两个快照范围内均无可见回合");
    } finally {
      resolve(new Response(null, { status: 503 }));
    }
    await until(
      () => !!container.querySelector(".capture-outcomes [role=alert]"),
    );
    expect(container.textContent).not.toContain("两个快照范围内均无可见回合");
    expect(outcomeRequests).toHaveLength(2);
  });

  test("keeps expanded statistics mounted while switching capture quality on and off", async () => {
    await mount("zh");
    await until(() => countShown(64));
    const reasons = container.querySelector<HTMLElement>("#capture-rejected")!;
    await click(
      container.querySelector<HTMLButtonElement>(
        '[aria-controls="capture-rejected"]',
      )!,
    );
    const option = container.querySelector<HTMLButtonElement>(
      "#short-summaries-enabled",
    )!;
    for (const checked of ["true", "false"]) {
      holdPut();
      try {
        await click(option);
        expect(option.getAttribute("aria-disabled")).toBe("true");
        expect(control()?.hasAttribute("data-pending")).toBe(true);
        expect(countShown(64)).toBe(true);
        expect(reasons.isConnected).toBe(true);
      } finally {
        releasePut!();
      }
      await until(
        () =>
          !option.hasAttribute("aria-disabled") &&
          option.getAttribute("aria-checked") === checked,
      );
      expect(container.querySelector("#capture-rejected")).toBe(reasons);
      expect(reasons.hidden).toBe(false);
      expect(outcomeRequests).toHaveLength(1);
    }
  });

  test("shows the example counts for all rejection and skip reasons", async () => {
    await mount("zh");
    await until(() => countShown(64));
    const details = container.querySelectorAll<HTMLElement>(".capture-reasons");
    expect(details).toHaveLength(2);
    for (const [i, reasons] of [
      outcomes.candidates.rejectionReasons,
      outcomes.candidates.skipReasons,
    ].entries()) {
      const toggle = container.querySelector<HTMLButtonElement>(
        `[aria-controls="${details[i].id}"]`,
      )!;
      expect(details[i].hidden).toBe(true);
      await click(toggle);
      expect(toggle.getAttribute("aria-expanded")).toBe("true");
      expect(details[i].hidden).toBe(false);
      const counts = Array.from(details[i].querySelectorAll("dd"), (field) =>
        Number(field.textContent),
      );
      expect(counts).toEqual(Object.values(reasons));
      if (i === 1)
        expect(container.textContent).toContain(
          "跳过的候选不会自动改变当前知识",
        );
      await click(toggle);
      expect(container.textContent).not.toContain(
        "跳过的候选不会自动改变当前知识",
      );
      expect(details[i].hidden).toBe(true);
    }
  });

  test("keeps zero counts visible without offering empty reason controls", async () => {
    const sample = structuredClone(outcomes);
    const { candidates } = sample;
    candidates.created += candidates.rejected + candidates.skipped;
    candidates.rejected = candidates.skipped = 0;
    for (const group of [candidates.rejectionReasons, candidates.skipReasons]) {
      for (const field of Object.keys(group))
        Object.assign(group, { [field]: 0 });
    }
    outcomeResponse = () => Response.json(sample);
    await mount("zh");
    await until(() => countShown(64));
    const group = container.querySelector(".capture-candidates")!;
    expect(group.querySelector("button")).toBeNull();
    expect(
      Array.from(group.querySelectorAll("dd"), (el) => el.textContent),
    ).toEqual(["45", "19", "0", "0"]);
  });

  test("omits zero reasons when only one reason occurs in each group", async () => {
    const sample = structuredClone(outcomes);
    const { candidates } = sample;
    candidates.rejectionReasons = {
      invalid_evidence: candidates.rejected,
      semantic_mismatch: 0,
      insufficient_support: 0,
      safety_rejected: 0,
    };
    candidates.skipReasons = {
      conflict: candidates.skipped,
      supersedes: 0,
      refinement: 0,
      uncertain_relation: 0,
      recall_incomplete: 0,
    };
    outcomeResponse = () => Response.json(sample);
    await mount("zh");
    await until(() => countShown(64));
    expect(
      Array.from(
        container.querySelectorAll(".capture-reasons dt"),
        (label) => label.textContent,
      ),
    ).toEqual(["引文或格式无效", "冲突"]);
  });

  test("rechecks settings once on conflicting snapshots without publishing stale counts", async () => {
    outcomeResponse = () =>
      Response.json({ enabled: false, asOf: outcomes.asOf });
    await mount("zh");
    await until(
      () =>
        getCount === 2 &&
        outcomeRequests.length === 2 &&
        !!container.textContent?.includes("捕获开关状态不一致"),
    );
    expect(container.querySelector(".capture-queue")).toBeNull();
    expect(container.textContent).not.toContain("两个快照范围内均无可见回合");
    expect(puts).toEqual([]);
    expect(getCount).toBe(2);
  });

  test("opens local diagnostics without refreshing or submitting a turn", async () => {
    await mount("zh");
    await until(() => countShown(64));
    const trigger = container.querySelector<HTMLButtonElement>(
      '[aria-controls="capture-help"]',
    )!;
    const help = container.querySelector<HTMLElement>("#capture-help")!;
    expect(help.hidden).toBe(true);
    await click(trigger);
    expect(help.hidden).toBe(false);
    expect(help.textContent).toContain("session_capture_status");
    expect(help.textContent).toContain("context_get");
    expect(help.textContent).toContain("无法确认本轮是否送达");
    expect(help.textContent).toContain("统计无法确认检索是否命中");
    expect(help.textContent).toContain("召回不完整");
    expect(help.textContent).not.toContain("两个快照范围内均无可见回合");
    await click(trigger);
    expect(help.hidden).toBe(true);
    expect(outcomeRequests).toHaveLength(1);
  });

  test("loads on entry and separates turns from candidates without an accordion", async () => {
    await mount("zh");
    await until(() => countShown(64));
    expect(outcomeRequests).toEqual([
      "GET /api/settings/agent-sessions/outcomes",
    ]);
    expect(container.querySelector(".capture-outcomes h3")?.textContent).toBe(
      "近期捕获结果",
    );
    expect(
      container.querySelector(".capture-outcomes header [aria-expanded]"),
    ).toBeNull();
    expect(
      container.querySelectorAll(".capture-counts [aria-expanded]"),
    ).toHaveLength(2);
    expect(countShown(35)).toBe(true);
    for (const [label, count] of [
      ["有新增", 20],
      ["新增", 33],
      ["复用", 19],
    ] as const) {
      const field = Array.from(container.querySelectorAll("dt")).find(
        (item) => item.textContent?.trim() === label,
      );
      expect(field?.nextElementSibling?.textContent?.trim()).toBe(
        String(count),
      );
    }
    expect(
      container.querySelector('[aria-controls="capture-rejected"]')
        ?.textContent,
    ).toContain("拒绝7");
    expect(
      container.querySelector('[aria-controls="capture-skipped"]')?.textContent,
    ).toContain("跳过5");
    expect(container.textContent).not.toContain("invalid_evidence");
    outcomeResponse = () => new Response(null, { status: 403 });
    await click(outcomeRefresh()!);
    await until(() => !!container.textContent?.includes("无权查看捕获结果"));
    expect(countShown(35)).toBe(false);
    expect(outcomeRequests).toHaveLength(2);
    expect(control()!.disabled).toBe(false);
  });

  test("clears hidden results, revalidates on return and retries a 503 independently", async () => {
    const setHidden = async (hidden: boolean) => {
      Object.defineProperties(document, {
        hidden: { configurable: true, value: hidden },
        visibilityState: {
          configurable: true,
          value: hidden ? "hidden" : "visible",
        },
      });
      await act(() => {
        window.document.dispatchEvent(new window.Event("visibilitychange"));
      });
    };
    const retryButton = () =>
      Array.from(container.querySelectorAll("button")).find((item) =>
        item.textContent?.includes("重试"),
      );
    try {
      await mount("zh");
      await until(() => countShown(64));
      await setHidden(true);
      expect(countShown(64)).toBe(false);
      expect(outcomeRequests).toHaveLength(1);
      outcomeResponse = () => new Response(null, { status: 503 });
      await setHidden(false);
      await until(() => !!retryButton());
      expect(countShown(64)).toBe(false);
      expect(outcomeRequests).toHaveLength(2);
      expect(control()!.disabled).toBe(false);
      outcomeResponse = () => Response.json(outcomes);
      await click(retryButton()!);
      await until(() => countShown(64));
      expect(outcomeRequests).toHaveLength(3);
      expect(getCount).toBe(1);
    } finally {
      Reflect.deleteProperty(document, "hidden");
      Reflect.deleteProperty(document, "visibilityState");
    }
  });

  test("drops a late result when the user disables capture during a request", async () => {
    const { promise, resolve } = Promise.withResolvers<Response>();
    outcomeResponse = () => promise;
    try {
      await mount("zh");
      await until(() => outcomeRequests.length === 1);
      await click(control()!);
      await until(() => control()?.getAttribute("aria-checked") === "false");
      resolve(Response.json(outcomes));
      await act(async () => {
        await Bun.sleep(20);
      });
      expect(countShown(64)).toBe(false);
      expect(container.querySelector(".capture-outcomes")).toBeNull();
      expect(puts).toEqual([false]);
    } finally {
      resolve(Response.json(outcomes));
    }
  });
});

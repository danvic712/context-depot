import { afterAll, beforeAll, expect, test } from "bun:test";
import { AxiosError, type AxiosAdapter } from "axios";
import { Window } from "happy-dom";
import { act } from "react";
import { createRoot } from "react-dom/client";
import { ActivityRecordsSettings } from "../../src/features/settings/ActivityRecordsSettings";
import { parseActivityRecordsSettings } from "../../src/features/settings/settings-api";
import { httpClient } from "../../src/lib/http-client";
import { initializeI18n } from "../../src/lib/i18n";

const window = new Window({
  url: "http://localhost/settings#activity-records",
});
const originalGlobals = new Map<string, PropertyDescriptor | undefined>();
beforeAll(() => {
  for (const [key, value] of Object.entries({
    window,
    document: window.document,
    navigator: window.navigator,
    HTMLElement: window.HTMLElement,
    HTMLButtonElement: window.HTMLButtonElement,
    HTMLFormElement: window.HTMLFormElement,
    Node: window.Node,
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
});
afterAll(() => {
  for (const [key, descriptor] of originalGlobals) {
    if (descriptor) Object.defineProperty(globalThis, key, descriptor);
    else Reflect.deleteProperty(globalThis, key);
  }
  void window.happyDOM.close();
});

test("validates the explicit collection flag and nullable update timestamp", () => {
  expect(
    parseActivityRecordsSettings({
      collectionEnabled: false,
      includeKnowledgeDetails: true,
      updatedAt: null,
    }),
  ).toEqual({
    collectionEnabled: false,
    includeKnowledgeDetails: true,
    updatedAt: null,
  });
  for (const data of [
    {
      collectionEnabled: "false",
      includeKnowledgeDetails: false,
      updatedAt: null,
    },
    { collectionEnabled: false, updatedAt: null },
    { collectionEnabled: false },
    {
      collectionEnabled: true,
      includeKnowledgeDetails: false,
      updatedAt: "not a timestamp",
    },
  ])
    expect(() => parseActivityRecordsSettings(data)).toThrow();
});

test("waits for a confirmed setting, keeps it after save failure, and retries the same value", async () => {
  await initializeI18n("en", async () =>
    Object.assign(
      {},
      ...(await Promise.all(
        ["application-settings", "ui-states", "navigation-and-actions"].map(
          (file) =>
            Bun.file(
              new URL(
                `../../../../locales/en-US/${file}.json`,
                import.meta.url,
              ),
            ).json(),
        ),
      )),
    ),
  );
  const requests: Parameters<AxiosAdapter>[0][] = [];
  let finish!: (
    result:
      { collectionEnabled: boolean; includeKnowledgeDetails?: boolean } | Error,
  ) => void;
  const originalAdapter = httpClient.defaults.adapter;
  httpClient.defaults.adapter = (config) => {
    requests.push(config);
    return new Promise((resolve, reject) => {
      finish = (result) => {
        if (result instanceof Error) reject(result);
        else
          resolve({
            config,
            status: 200,
            statusText: "OK",
            headers: {},
            data: {
              includeKnowledgeDetails: false,
              ...result,
              updatedAt: result.collectionEnabled
                ? "2026-11-29T09:00:00Z"
                : null,
            },
          });
      };
    });
  };
  const container = document.createElement("div");
  document.body.append(container);
  const root = createRoot(container);
  const control = () =>
    container.querySelector<HTMLButtonElement>("[role=switch]");
  try {
    await act(() => root.render(<ActivityRecordsSettings />));
    expect(control()).toBeNull();
    expect(requests[0]?.url).toBe("/settings/activity-records");
    expect(requests[0]?.method).toBe("get");
    await act(() => finish({ collectionEnabled: false }));
    expect(control()?.getAttribute("aria-checked")).toBe("false");
    expect(control()?.getAttribute("aria-describedby")).toBe(
      "activity-records-description",
    );
    expect(
      container.querySelector("#activity-records-description")?.textContent,
    ).toContain("existing records remain available");

    await act(() => {
      control()!.click();
      control()!.click();
    });
    expect(requests).toHaveLength(2);
    expect(requests[1]?.method).toBe("put");
    expect(requests[1]?.url).toBe("/settings/activity-records");
    expect(requests[1]?.headers.get("X-ContextDepot-Management")).toBe("web");
    expect(requests[1]?.data).toBe('{"collectionEnabled":true}');
    expect(control()?.disabled).toBe(true);
    expect(control()?.hasAttribute("data-pending")).toBe(true);
    expect(control()?.getAttribute("aria-checked")).toBe("false");

    await act(() => finish(new AxiosError("network unavailable")));
    expect(control()?.getAttribute("aria-checked")).toBe("false");
    expect(control()?.disabled).toBe(false);
    expect(control()?.hasAttribute("data-pending")).toBe(false);
    const alert = container.querySelector("[role=alert]");
    expect(alert?.textContent).toContain("The last confirmed setting is shown");
    await act(() => alert?.querySelector("button")?.click());
    expect(requests).toHaveLength(3);
    expect(requests[2]?.data).toBe(requests[1]?.data);
    // A successful response, not the submitted value, is authoritative.
    await act(() => finish({ collectionEnabled: false }));
    expect(control()?.getAttribute("aria-checked")).toBe("false");
    expect(container.querySelector("[role=alert]")).toBeNull();

    await act(() => control()!.click());
    await act(() => finish({ collectionEnabled: true }));
    expect(control()?.getAttribute("aria-checked")).toBe("true");
    await act(() => control()!.click());
    expect(requests.at(-1)?.data).toBe('{"collectionEnabled":false}');
    await act(() => finish({ collectionEnabled: false }));
    expect(control()?.getAttribute("aria-checked")).toBe("false");

    const details = container.querySelector<HTMLButtonElement>(
      "#activity-records-knowledge-details",
    )!;
    await act(() => details.click());
    expect(requests.at(-1)?.data).toBe('{"includeKnowledgeDetails":true}');
    expect(control()?.disabled).toBe(true);
    expect(details.disabled).toBe(true);
    await act(() =>
      finish({ collectionEnabled: false, includeKnowledgeDetails: true }),
    );
    expect(details.getAttribute("aria-checked")).toBe("true");
    expect(control()?.getAttribute("aria-checked")).toBe("false");
  } finally {
    await act(() => root.unmount());
    container.remove();
    httpClient.defaults.adapter = originalAdapter;
  }
});

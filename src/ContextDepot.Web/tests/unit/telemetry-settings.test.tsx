import { afterAll, beforeAll, expect, test } from "bun:test";
import { AxiosError, type AxiosAdapter } from "axios";
import { Window } from "happy-dom";
import { act } from "react";
import { createRoot } from "react-dom/client";
import { TelemetrySettings } from "../../src/features/settings/TelemetrySettings";
import { parseTelemetrySettings } from "../../src/features/settings/telemetry-settings-api";
import { httpClient } from "../../src/lib/http-client";
import { initializeI18n } from "../../src/lib/i18n";

const window = new Window({ url: "http://localhost/settings#telemetry" });
const globals = new Map<string, PropertyDescriptor | undefined>();
const configuration = {
  enabled: true,
  endpoint: "https://collector.example.invalid/prefix",
  tracesEnabled: true,
  metricsEnabled: false,
  hasCredential: true,
  revision: 2,
};
const unexpectedCredential = "fixture-response-must-not-be-shown";
const replacementValue = "fixture-explicit-replacement";

beforeAll(async () => {
  for (const [key, value] of Object.entries({
    window,
    document: window.document,
    navigator: window.navigator,
    HTMLElement: window.HTMLElement,
    HTMLFormElement: window.HTMLFormElement,
    HTMLInputElement: window.HTMLInputElement,
    HTMLButtonElement: window.HTMLButtonElement,
    getComputedStyle: window.getComputedStyle.bind(window),
    Node: window.Node,
    Event: window.Event,
    IS_REACT_ACT_ENVIRONMENT: true,
  })) {
    globals.set(key, Object.getOwnPropertyDescriptor(globalThis, key));
    Object.defineProperty(globalThis, key, {
      configurable: true,
      writable: true,
      value,
    });
  }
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
});
afterAll(() => {
  for (const [key, descriptor] of globals) {
    if (descriptor) Object.defineProperty(globalThis, key, descriptor);
    else Reflect.deleteProperty(globalThis, key);
  }
  void window.happyDOM.close();
});

test("accepts a public configuration without projecting credential data or a secret-bearing URL", () => {
  expect(
    parseTelemetrySettings({
      ...configuration,
      credential: unexpectedCredential,
    }),
  ).toEqual(configuration);
  expect(
    parseTelemetrySettings({ ...configuration, enabled: false, endpoint: null })
      .endpoint,
  ).toBeNull();
  for (const patch of [
    { hasCredential: "true" },
    { revision: -1 },
    { revision: "2" },
    { endpoint: undefined },
    { endpoint: "https://name:secret@collector.example.invalid" },
    { endpoint: "https://collector.example.invalid?token=secret" },
    { endpoint: "https://collector.example.invalid/v1/traces" },
  ])
    expect(() =>
      parseTelemetrySettings({ ...configuration, ...patch }),
    ).toThrow();
});

/** Drives real form events against a controllable Axios adapter, not a database. */
async function withForm(
  run: (form: {
    container: HTMLElement;
    requests: Parameters<AxiosAdapter>[0][];
    respond: (patch?: Partial<typeof configuration>) => Promise<void>;
    reject: (status: number) => Promise<void>;
    submit: () => Promise<void>;
    click: (text: string) => Promise<void>;
    edit: (id: string, value: string) => Promise<void>;
  }) => Promise<void>,
) {
  const requests: Parameters<AxiosAdapter>[0][] = [];
  const original = httpClient.defaults.adapter;
  let finish!: (value: Partial<typeof configuration>, status?: number) => void;
  httpClient.defaults.adapter = (config) => {
    requests.push(config);
    return new Promise((resolve, reject) => {
      finish = (value, status = 200) => {
        const response = {
          config,
          status,
          statusText: "fixture",
          headers: {},
          data: {
            ...configuration,
            ...value,
            credential: unexpectedCredential,
          },
        };
        if (status === 200) resolve(response);
        else
          reject(
            new AxiosError("fixture", undefined, config, undefined, response),
          );
      };
    });
  };
  const container = document.createElement("div");
  document.body.append(container);
  const root = createRoot(container);
  const submit = async () => {
    await act(() => {
      container
        .querySelector("form")!
        .dispatchEvent(
          new window.Event("submit", { bubbles: true, cancelable: true }),
        );
    });
  };
  const click = async (text: string) => {
    await act(() =>
      Array.from(container.querySelectorAll("button"))
        .find((button) => button.textContent === text)!
        .click(),
    );
  };
  const edit = async (id: string, value: string) => {
    await act(() => {
      const input = container.querySelector<HTMLInputElement>(`#${id}`)!;
      input.value = value;
      input.dispatchEvent(new window.Event("input", { bubbles: true }));
    });
  };
  try {
    await act(() => root.render(<TelemetrySettings />));
    expect(container.querySelector("form")).toBeNull();
    expect(requests[0]?.url).toBe("/settings/telemetry");
    expect(requests[0]?.method).toBe("get");
    await run({
      container,
      requests,
      submit,
      click,
      edit,
      respond: async (patch = {}) => {
        await act(() => finish(patch));
      },
      reject: async (status) => {
        await act(() => finish({}, status));
      },
    });
  } finally {
    await act(() => root.unmount());
    container.remove();
    httpClient.defaults.adapter = original;
  }
}

test("keeps without resubmitting a credential, and requires clear or replace for a different endpoint", async () => {
  await withForm(
    async ({ container, requests, respond, submit, click, edit }) => {
      await respond();
      expect(container.textContent).toContain("receipt is not verified");
      expect(container.innerHTML).not.toContain(unexpectedCredential);
      await submit();
      expect(requests[1]?.url).toBe("/settings/telemetry");
      expect(requests[1]?.method).toBe("put");
      expect(requests[1]?.headers.get("X-ContextDepot-Management")).toBe("web");
      expect(JSON.parse(requests[1]!.data)).toEqual({
        enabled: true,
        endpoint: configuration.endpoint,
        tracesEnabled: true,
        metricsEnabled: false,
        revision: 2,
        credentialAction: "keep",
      });
      await respond({ revision: 3 });
      await click("Replace credential");
      await edit("telemetry-replacement", replacementValue);
      const endpoint = "https://other.example.invalid";
      await edit("telemetry-endpoint", endpoint);
      expect(!!container.querySelector("input[type=password]")).toBe(false);
      await submit();
      expect(requests).toHaveLength(2);
      expect(container.textContent).toContain(
        "Clear or replace the saved credential",
      );
      await click("Clear credential");
      await submit();
      expect(JSON.parse(requests[2]!.data)).toEqual({
        enabled: true,
        endpoint,
        tracesEnabled: true,
        metricsEnabled: false,
        revision: 3,
        credentialAction: "clear",
      });
      await respond({ revision: 4, endpoint, hasCredential: false });
      expect(container.textContent).toContain("No credential saved");
    },
  );
});

test("wipes a submitted replacement on failure and reloads a 409 without resending it", async () => {
  await withForm(
    async ({ container, requests, respond, reject, submit, click, edit }) => {
      await respond();
      await click("Replace credential");
      expect(
        container.querySelector<HTMLInputElement>("input[type=password]")
          ?.value,
      ).toBe("");
      await edit("telemetry-replacement", replacementValue);
      await submit();
      expect(JSON.parse(requests[1]!.data)).toMatchObject({
        credentialAction: "replace",
        credential: replacementValue,
      });
      await reject(503);
      expect(
        container.querySelector<HTMLInputElement>("input[type=password]")
          ?.value,
      ).toBe("");
      await submit();
      expect(requests).toHaveLength(2);
      await edit("telemetry-replacement", replacementValue);
      await submit();
      await reject(409);
      expect(!!container.querySelector("input[type=password]")).toBe(false);
      await submit();
      expect(requests).toHaveLength(3);
      await click("Reload and discard edits");
      expect(requests[3]?.method).toBe("get");
      await respond({ revision: 6 });
      await submit();
      expect(JSON.parse(requests[4]!.data)).toMatchObject({
        revision: 6,
        credentialAction: "keep",
      });
      expect(requests[4]!.data).not.toContain('"credential":');
      expect(requests[4]!.data).not.toContain(replacementValue);
      await respond({ revision: 7 });
    },
  );
});

test("requires a selected signal and clears the replacement after confirmed success", async () => {
  await withForm(
    async ({ container, requests, respond, submit, click, edit }) => {
      await respond({ tracesEnabled: false });
      await submit();
      expect(requests).toHaveLength(1);
      expect(container.textContent).toContain("Choose at least one signal");
      await act(() =>
        container
          .querySelector<HTMLButtonElement>("#telemetry-metrics")!
          .click(),
      );
      await click("Replace credential");
      await edit("telemetry-replacement", replacementValue);
      expect(
        container
          .querySelector<HTMLInputElement>("input[type=password]")
          ?.getAttribute("value"),
      ).toBeNull();
      await submit();
      expect(JSON.parse(requests[1]!.data)).toEqual({
        enabled: true,
        endpoint: configuration.endpoint,
        tracesEnabled: false,
        metricsEnabled: true,
        revision: 2,
        credentialAction: "replace",
        credential: replacementValue,
      });
      await respond({
        revision: 3,
        tracesEnabled: false,
        metricsEnabled: true,
      });
      expect(container.textContent).toContain("Telemetry settings saved");
      expect(container.innerHTML).not.toContain(unexpectedCredential);
      expect(container.innerHTML).not.toContain(replacementValue);
      await submit();
      expect(JSON.parse(requests[2]!.data)).toEqual({
        enabled: true,
        endpoint: configuration.endpoint,
        tracesEnabled: false,
        metricsEnabled: true,
        revision: 3,
        credentialAction: "keep",
      });
      await respond({
        revision: 4,
        tracesEnabled: false,
        metricsEnabled: true,
      });
    },
  );
});

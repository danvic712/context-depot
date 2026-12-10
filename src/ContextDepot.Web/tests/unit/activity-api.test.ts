import { expect, test } from "bun:test";
import type { AxiosAdapter } from "axios";
import {
  getActivityAvailability,
  getAgentCalls,
  getCallDeliveries,
  getCallDetail,
} from "../../src/features/activity/activity-api";
import {
  activityEventKey,
  activitySpanKey,
} from "../../src/features/activity/activity-identity";
import { httpClient } from "../../src/lib/http-client";

const call = {
  traceId: "0123456789abcdef0123456789abcdef",
  spanId: "1234567890abcdef",
};
const uuid = "019ae000-0000-7000-8000-000000000001";
const timestamp = "2026-11-29T09:00:00Z";
const delivery = {
  ...call,
  eventIndex: 0,
  servedAt: timestamp,
  toolName: "context_get",
  knowledge: {
    type: "context",
    id: uuid,
    title: null,
    workspace: { id: uuid, path: null, label: null },
  },
  presentation: "contextDetail",
  versions: [],
};

test("uses native detail paths and parses the event identity for returned knowledge", async () => {
  const original = httpClient.defaults.adapter;
  const requests: Parameters<AxiosAdapter>[0][] = [];
  let eventIndex: unknown = 0;
  let detailTraceId = call.traceId;
  httpClient.defaults.adapter = async (config) => {
    requests.push(config);
    return {
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data: config.url?.endsWith("/deliveries")
        ? {
            items: [{ ...delivery, eventIndex }],
            page: 1,
            pageSize: 12,
            totalCount: 1,
          }
        : {
            ...call,
            traceId: detailTraceId,
            startedAt: timestamp,
            toolName: "context_get",
            durationMs: 1,
            outcome: "succeeded",
            accessKey: { id: uuid, label: null },
            agentSource: null,
            errorCategory: null,
          },
    };
  };
  const signal = new AbortController().signal;
  try {
    expect(await getCallDetail(call, signal)).toMatchObject(call);
    expect((await getCallDeliveries(call, 1, 12, signal)).items).toEqual([
      delivery,
    ]);
    expect(requests.map(({ url }) => url)).toEqual([
      `/agent-calls/${call.traceId}/${call.spanId}`,
      `/agent-calls/${call.traceId}/${call.spanId}/deliveries`,
    ]);
    detailTraceId = "0".repeat(32);
    await expect(getCallDetail(call, signal)).rejects.toThrow();
    for (eventIndex of [-1, 0.5, "0", undefined, 2_147_483_648])
      await expect(getCallDeliveries(call, 1, 12, signal)).rejects.toThrow();
    expect(() => getCallDetail({ ...call, spanId: uuid }, signal)).toThrow();
  } finally {
    httpClient.defaults.adapter = original;
  }
});

test("availability and call pagination submit the browser zone with unshifted calendar dates", async () => {
  const original = httpClient.defaults.adapter;
  const requests: Parameters<AxiosAdapter>[0][] = [];
  httpClient.defaults.adapter = async (config) => {
    requests.push(config);
    return {
      config,
      status: 200,
      statusText: "OK",
      headers: {},
      data:
        config.url === "/agent-calls/availability"
          ? {
              collectionEnabled: true,
              currentDayUtc: "2026-11-30",
              currentDay: "2026-11-29",
              toolNames: [],
            }
          : {
              items: [],
              totalCount: 0,
              page: 1,
              pageSize: 12,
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
  try {
    const signal = new AbortController().signal;
    const availability = await getActivityAvailability(signal);
    expect(availability.currentDay).toBe("2026-11-29");
    const dates = { fromDay: availability.currentDay, toDay: "2026-11-30" };
    await getAgentCalls(dates, {}, 1, 12, signal);
    const timeZone =
      new Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";
    expect(requests.map(({ url, params }) => ({ url, params }))).toEqual([
      { url: "/agent-calls/availability", params: { timeZone } },
      {
        url: "/agent-calls",
        params: { ...dates, timeZone, page: 1, pageSize: 12 },
      },
    ]);
  } finally {
    httpClient.defaults.adapter = original;
  }
});

test("row and focus keys distinguish calls in a trace and events within and across calls", () => {
  const otherCall = { ...call, spanId: "0123456789abcdef" };
  const otherTrace = { ...call, traceId: "f".repeat(32) };
  expect(
    new Set([
      activitySpanKey(call),
      activitySpanKey(otherCall),
      activitySpanKey(otherTrace),
    ]).size,
  ).toBe(3);
  expect(
    new Set([
      activityEventKey(delivery),
      activityEventKey({ ...delivery, eventIndex: 1 }),
      activityEventKey({ ...delivery, ...otherCall }),
      activityEventKey({ ...delivery, ...otherTrace }),
    ]).size,
  ).toBe(4);
});

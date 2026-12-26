import { describe, expect, test } from "bun:test";
import {
  activityLinkState,
  activityPath,
  activityViewKey,
  editActivityDate,
  parseActivityState,
  recentActivityDates,
  validActivityDates,
  type ActivityQuery,
} from "../../src/features/activity/activity-query";

const id = "019ae000-0000-7000-8000-000000000001";
const call = {
  traceId: "0123456789abcdef0123456789abcdef",
  spanId: "0123456789abcdef",
};
const today = "2026-11-29";
const availability = { currentDay: today, toolNames: ["context_search"] };
const parse = (value: unknown) => parseActivityState(value, availability);

describe("Activity view state", () => {
  test("uses an exclusive UTC end and allows old windows of at most 90 days", () => {
    expect(recentActivityDates(today)).toEqual({
      fromDay: "2026-11-23",
      toDay: "2026-11-30",
    });
    expect(recentActivityDates("2024-03-01")).toEqual({
      fromDay: "2024-02-24",
      toDay: "2024-03-02",
    });
    expect(
      validActivityDates({ fromDay: "2026-01-01", toDay: "2026-04-01" }, today),
    ).toBe(true);
    expect(
      validActivityDates({ fromDay: "2026-01-01", toDay: "2026-04-02" }, today),
    ).toBe(false);
    expect(
      validActivityDates({ fromDay: "2026-11-30", toDay: "2026-12-01" }, today),
    ).toBe(false);
    expect(
      parse({ dates: { fromDay: "2026-02-29", toDay: "2026-03-01" } }),
    ).toBeNull();
  });

  test("editing one field preserves the other and uses the day after an inclusive end", () => {
    const original = recentActivityDates("2024-03-12");
    const reversed = editActivityDate(original, "toDay", "2024-02-29");
    expect(reversed).toEqual({ fromDay: "2024-03-06", toDay: "2024-03-01" });
    expect(validActivityDates(reversed)).toBe(false);
    const single = editActivityDate(reversed, "fromDay", "2024-02-29");
    expect(single).toEqual({ fromDay: "2024-02-29", toDay: "2024-03-01" });
    expect(validActivityDates(single)).toBe(true);
    expect(editActivityDate(single, "toDay", "2024-12-31").toDay).toBe(
      "2025-01-01",
    );
  });

  test("rejects malformed states, filters, dates and identifiers", () => {
    for (const input of [
      null,
      undefined,
      7,
      "tab=calls",
      ["tab"],
      { tab: "other" },
      { dates: { fromDay: "2026-11-01" } },
      { dates: { fromDay: "2026-11-29", toDay: "2026-11-28" } },
      { tab: "calls", filters: { agentSource: "bad tag" } },
      { tab: "calls", filters: { agentSource: "é" } },
      { tab: "calls", filters: { agentSource: "" } },
      { tab: "calls", filters: { accessKeyId: "record" } },
      { callId: id },
      { call: id },
      { call: null },
      { call: { traceId: call.traceId } },
      { call: { ...call, spanId: "0".repeat(16) } },
      { call: { ...call, spanId: call.spanId.toUpperCase() } },
      { call: { ...call, traceId: "0".repeat(32) } },
      { call: { ...call, traceId: call.traceId + "\n" } },
      { tab: "calls", filters: { outcome: "running" } },
      { tab: "calls", filters: { toolName: "unregistered" } },
    ])
      expect(parse(input)).toBeNull();
  });

  test("preserves an unknown source and drops inactive fields", () => {
    const calls = parse({
      tab: "calls",
      filters: {
        agentSource: "\tUNKNOWN ",
        toolName: "context_search",
        accessKeyId: id,
      },
      page: "4",
    });
    expect(calls).toEqual({
      filters: {
        accessKeyId: id,
        agentSource: "unknown",
        toolName: "context_search",
      },
    });
    expect(activityPath).toBe("/activity");
    expect(activityLinkState(calls as ActivityQuery)).toEqual({
      activityQuery: calls,
    });
  });

  test("ignores legacy knowledge scopes without affecting dates, filters, or detail", () => {
    const original = {
      dates: { fromDay: "2026-11-23", toDay: "2026-11-30" },
      filters: { toolName: "context_search", outcome: "failed" },
      call,
    };
    const current = parse(original)!;
    expect(current).toEqual(original);
    for (const scope of [
      { selection: { type: "document", id }, version: "unknown" },
      { tab: "knowledge", selection: { type: "context", id }, version: "bad" },
      { tab: "calls", selection: { type: "document", id: "" } },
      { tab: "knowledge", version: "unknown" },
      { tab: "knowledge", selection: false, version: { stale: true } },
    ]) {
      const restored = parse({ ...original, ...scope })!;
      expect(Object.keys(restored)).toEqual(["dates", "call", "filters"]);
      expect(restored).toEqual(current);
      expect(activityViewKey(restored)).toBe(activityViewKey(current));
      expect(activityLinkState(restored)).toEqual({ activityQuery: current });
    }
  });

  test("view keys separate dates and filters, but not details", () => {
    const calls: ActivityQuery = {
      dates: { fromDay: "2026-11-23", toDay: "2026-11-30" },
      filters: { toolName: "context_search" },
    };
    expect(activityViewKey(calls)).not.toBe(
      activityViewKey({ ...calls, filters: { outcome: "failed" } }),
    );
    expect(activityViewKey(calls)).not.toBe(
      activityViewKey({ ...calls, dates: recentActivityDates(today, 30) }),
    );
    expect(activityViewKey({ ...calls, call })).toBe(activityViewKey(calls));
  });
});

import { httpRequest } from "@/lib/http-client";
import { responseCount, responseRecord } from "@/lib/response-values";

/** Non-secret, revisioned configuration confirmed by the server. */
export interface TelemetrySettings {
  enabled: boolean;
  endpoint: string | null;
  tracesEnabled: boolean;
  metricsEnabled: boolean;
  hasCredential: boolean;
  revision: number;
}

/** A credential value is write-only and belongs only to an explicit replacement. */
export type TelemetryCredentialChange =
  | { credentialAction: "keep" | "clear" }
  | { credentialAction: "replace"; credential: string };

/** Writable settings plus the revision they were edited against. */
export type TelemetrySettingsUpdate = Omit<TelemetrySettings, "hasCredential"> &
  TelemetryCredentialChange;

/** Validate an HTTPS OTLP base URL without enforcing deployment-specific origin policy. */
export function isTelemetryEndpoint(value: string): boolean {
  if (!/^https:\/\/[^/\\]/i.test(value) || /[\s?#\\]/.test(value)) return false;
  try {
    const url = new URL(value);
    const authority = value.slice(8).split("/", 1)[0];
    return (
      !authority.includes("@") &&
      !/\/v1\/(traces|metrics|logs)\/?$/i.test(url.pathname)
    );
  } catch {
    return false;
  }
}

/** Project only the public response envelope, even if an unexpected field is sent. */
export function parseTelemetrySettings(value: unknown): TelemetrySettings {
  const {
    enabled,
    endpoint,
    tracesEnabled,
    metricsEnabled,
    hasCredential,
    revision,
  } = responseRecord(value);
  if (
    typeof enabled !== "boolean" ||
    (endpoint !== null &&
      (typeof endpoint !== "string" || !isTelemetryEndpoint(endpoint))) ||
    typeof tracesEnabled !== "boolean" ||
    typeof metricsEnabled !== "boolean" ||
    typeof hasCredential !== "boolean"
  )
    throw new Error("Invalid telemetry settings response");
  return {
    enabled,
    endpoint,
    tracesEnabled,
    metricsEnabled,
    hasCredential,
    revision: responseCount(revision),
  };
}

/** Read telemetry configuration without reading any stored credential. */
export function getTelemetrySettings(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/telemetry",
    signal,
    parse: parseTelemetrySettings,
  });
}

/** Send only writable fields; keep/clear never carry a replacement header or value. */
export function saveTelemetrySettings(
  update: TelemetrySettingsUpdate,
  signal: AbortSignal,
) {
  const {
    enabled,
    endpoint,
    tracesEnabled,
    metricsEnabled,
    revision,
    credentialAction,
  } = update;
  return httpRequest({
    url: "/settings/telemetry",
    method: "PUT",
    headers: { "X-ContextDepot-Management": "web" },
    signal,
    data: {
      enabled,
      endpoint,
      tracesEnabled,
      metricsEnabled,
      revision,
      credentialAction,
      ...(credentialAction === "replace"
        ? { credential: update.credential }
        : {}),
    },
    parse: parseTelemetrySettings,
  });
}

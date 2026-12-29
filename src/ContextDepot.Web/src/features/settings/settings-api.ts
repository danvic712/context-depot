import { httpRequest } from "@/lib/http-client";

/** Stored session switches and the server-reported readiness of review evidence. */
export interface AgentSessionSettings {
  enabled: boolean;
  allowCaptureEvidence: boolean;
  workspaceRecoveryHours: number;
  enableWorkspaceRecovery: boolean;
  enableInlineProjectRouting: boolean;
  enableShortSummaries: boolean;
  enableDecisionReview: boolean;
  enableQuoteRecovery: boolean;
  enableEvidenceIds: boolean;
  enableIndependentAttributes: boolean;
  allowActivityEvidence: boolean;
  enableVectorGapRecovery: boolean;
  captureEvidenceAvailable: boolean;
}
/** Writable fields accepted individually by the session settings endpoint. */
export type SessionSettingSwitch = Exclude<
  keyof AgentSessionSettings,
  "captureEvidenceAvailable" | "workspaceRecoveryHours"
>;

/** Enforce the same retention bounds as the server. */
function recoveryHours(value: unknown) {
  if (
    typeof value !== "number" ||
    !Number.isInteger(value) ||
    value < 1 ||
    value > 24
  )
    throw new Error("Invalid confirmation window");
  return value;
}
/** Require all stored switches and server readiness. Discard any additional fields. */
export function parseAgentSessionSettings(data: unknown): AgentSessionSettings {
  const settings = object(data);
  return {
    enabled: boolean(settings.enabled),
    allowCaptureEvidence: boolean(settings.allowCaptureEvidence),
    workspaceRecoveryHours: recoveryHours(settings.workspaceRecoveryHours),
    enableWorkspaceRecovery: boolean(settings.enableWorkspaceRecovery),
    enableInlineProjectRouting: boolean(settings.enableInlineProjectRouting),
    enableShortSummaries: boolean(settings.enableShortSummaries),
    enableDecisionReview: boolean(settings.enableDecisionReview),
    enableQuoteRecovery: boolean(settings.enableQuoteRecovery),
    enableEvidenceIds: boolean(settings.enableEvidenceIds),
    enableIndependentAttributes: boolean(settings.enableIndependentAttributes),
    allowActivityEvidence: boolean(settings.allowActivityEvidence),
    enableVectorGapRecovery: boolean(settings.enableVectorGapRecovery),
    captureEvidenceAvailable: boolean(settings.captureEvidenceAvailable),
  };
}
/** Load the authoritative session settings without a client-side default. */
export function getAgentSessionSettings(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/agent-sessions",
    signal,
    parse: parseAgentSessionSettings,
  });
}
/** Submit exactly one switch and read back the confirmed settings. */
export function saveAgentSessionSettings(
  enabled: boolean | number,
  signal: AbortSignal,
  field: SessionSettingSwitch | "workspaceRecoveryHours" = "enabled",
) {
  return httpRequest({
    method: "PUT",
    headers: { "X-ContextDepot-Management": "web" },
    url: "/settings/agent-sessions",
    data: { [field]: enabled },
    signal,
    parse: parseAgentSessionSettings,
  });
}

/** Confirmed activity settings; updatedAt tracks only local collection changes. */
export interface ActivityCollectionSettings {
  collectionEnabled: boolean;
  includeKnowledgeDetails: boolean;
  updatedAt: string | null;
}

/** Validates the activity collection settings response without guessing a default. */
export function parseActivityRecordsSettings(
  data: unknown,
): ActivityCollectionSettings {
  const value = object(data);
  return {
    collectionEnabled: boolean(value.collectionEnabled),
    includeKnowledgeDetails: boolean(value.includeKnowledgeDetails),
    updatedAt: value.updatedAt === null ? null : date(value.updatedAt),
  };
}

/** Reads the global activity collection setting. */
export function getActivityRecordsSettings(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/activity-records",
    signal,
    parse: parseActivityRecordsSettings,
  });
}

/** A partial activity update must include at least one of the two independent settings. */
export type ActivityRecordsUpdate =
  | { collectionEnabled: boolean; includeKnowledgeDetails?: boolean }
  | { collectionEnabled?: boolean; includeKnowledgeDetails: boolean };

/** Saves only the supplied settings and returns the server-confirmed result. */
export function saveActivityRecordsSettings(
  update: ActivityRecordsUpdate,
  signal: AbortSignal,
) {
  return httpRequest({
    method: "PUT",
    headers: { "X-ContextDepot-Management": "web" },
    url: "/settings/activity-records",
    data: update,
    signal,
    parse: parseActivityRecordsSettings,
  });
}

export interface SettingsOverview {
  databaseState: string;
  markdownState: string;
  semanticState: string;
  indexState: string;
  indexedCount: number | null;
  totalCount: number | null;
  mcpPath: string;
}
export interface AccessKey {
  id: string;
  name: string;
  prefix: string;
  createdAt: string;
  lastUsedAt: string | null;
  revokedAt: string | null;
  workspaceIds: string[];
  canCreateRootWorkspaces: boolean;
  accessVersion: string;
}
export interface KeyWorkspace {
  id: string;
  name: string;
  path: string;
}
export interface AccessKeyList {
  items: AccessKey[];
  workspaces: KeyWorkspace[];
}
export interface IssuedKey {
  key: AccessKey;
  secret: string;
}
export interface InferenceRoute {
  providerId: string | null;
  capability: "embedding" | "chat";
  providerName: string | null;
  protocol: string;
  endpoint: string | null;
  model: string | null;
  dimensions: number | null;
  timeoutSeconds: number;
  hasApiKey: boolean;
  updatedAt: string;
  runtimeState: string;
  indexState: string;
  isApplied: boolean;
}
export interface InferenceProvider {
  id: string;
  name: string;
  protocol: string;
  endpoint: string | null;
  hasApiKey: boolean;
  updatedAt: string;
  kind: InferenceProviderKind;
}
export type InferenceProviderKind =
  "openai" | "azure-openai" | "deepseek" | "custom";
export interface InferenceProviderPreset {
  kind: InferenceProviderKind;
  name: string;
  endpoint: string | null;
  endpointPlaceholder: string;
  supportsEmbedding: boolean;
}
export interface InferenceProviderSettings {
  providers: InferenceProvider[];
  routes: InferenceRoute[];
  presets: InferenceProviderPreset[];
}
export interface InferenceModelDraft {
  enabled: boolean;
  model: string;
  dimensions: number | null;
  timeoutSeconds: number;
}
export interface InferenceProviderDraft {
  id: string | null;
  name: string;
  kind: InferenceProviderKind;
  endpoint: string;
  apiKey: string;
  updatedAt: string | null;
  embedding: InferenceModelDraft;
  chat: InferenceModelDraft;
  embeddingUpdatedAt: string;
  chatUpdatedAt: string;
}
export interface InferenceDraft {
  providerName: string;
  endpoint: string;
  model: string;
  dimensions: number | null;
  timeoutSeconds: number;
  apiKey: string;
  updatedAt: string;
}
export interface InferenceRouteDraft {
  providerId: string | null;
  providerUpdatedAt: string | null;
  model: string;
  dimensions: number | null;
  timeoutSeconds: number;
  updatedAt: string;
}
function object(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value))
    throw new Error("Invalid settings response");
  return value as Record<string, unknown>;
}
function string(value: unknown): string {
  if (typeof value !== "string") throw new Error("Invalid settings text");
  return value;
}
function nullable(value: unknown): string | null {
  return value === null ? null : string(value);
}
function number(value: unknown): number {
  if (typeof value !== "number" || !Number.isSafeInteger(value) || value < 0)
    throw new Error("Invalid settings number");
  return value;
}
function boolean(value: unknown): boolean {
  if (typeof value !== "boolean") throw new Error("Invalid settings flag");
  return value;
}
function array<T>(value: unknown, parse: (item: unknown) => T): T[] {
  if (!Array.isArray(value)) throw new Error("Invalid settings list");
  return value.map(parse);
}
function date(value: unknown): string {
  const result = string(value);
  if (!Number.isFinite(Date.parse(result)))
    throw new Error("Invalid settings date");
  return result;
}
function state(value: unknown, allowed: readonly string[]): string {
  const result = string(value);
  if (!allowed.includes(result)) throw new Error("Invalid settings state");
  return result;
}
export function parseOverview(data: unknown): SettingsOverview {
  const v = object(data);
  if (v.mcpPath !== "/mcp") throw new Error("Invalid MCP path");
  return {
    databaseState: state(v.databaseState, ["available", "unavailable"]),
    markdownState: state(v.markdownState, ["available", "unavailable"]),
    semanticState: state(v.semanticState, [
      "configured",
      "unconfigured",
      "degraded",
    ]),
    indexState: state(v.indexState, [
      "complete",
      "repairing",
      "unknown",
      "unconfigured",
    ]),
    indexedCount: v.indexedCount === null ? null : number(v.indexedCount),
    totalCount: v.totalCount === null ? null : number(v.totalCount),
    mcpPath: string(v.mcpPath),
  };
}
export function parseAccessKey(data: unknown): AccessKey {
  const v = object(data);
  const accessVersion = string(v.accessVersion);
  if (
    !/^(0|[1-9][0-9]*)$/.test(accessVersion) ||
    accessVersion.length > 19 ||
    BigInt(accessVersion) > 9223372036854775807n
  )
    throw new Error("Invalid access version");
  return {
    id: string(v.id),
    name: string(v.name),
    prefix: string(v.prefix),
    createdAt: date(v.createdAt),
    lastUsedAt: v.lastUsedAt === null ? null : date(v.lastUsedAt),
    revokedAt: v.revokedAt === null ? null : date(v.revokedAt),
    workspaceIds: array(v.workspaceIds, string),
    canCreateRootWorkspaces: boolean(v.canCreateRootWorkspaces),
    accessVersion,
  };
}
export function parseKeys(data: unknown): AccessKeyList {
  const v = object(data);
  return {
    items: array(v.items, parseAccessKey),
    workspaces: array(v.workspaces, (item) => {
      const w = object(item);
      return { id: string(w.id), name: string(w.name), path: string(w.path) };
    }),
  };
}
export function parseIssuedKey(data: unknown): IssuedKey {
  const v = object(data);
  const key = parseAccessKey(v.key),
    secret = string(v.secret);
  if (
    !secret.startsWith(`${key.prefix}.`) ||
    secret.length < key.prefix.length + 32
  )
    throw new Error("Invalid issued key");
  return { key, secret };
}
export function parseInferenceRoute(data: unknown): InferenceRoute {
  const v = object(data);
  if (v.capability !== "embedding" && v.capability !== "chat")
    throw new Error("Invalid Inference capability");
  if (v.protocol !== "openai-compatible")
    throw new Error("Invalid Inference protocol");
  return {
    providerId: v.providerId == null ? null : string(v.providerId),
    capability: v.capability,
    providerName: nullable(v.providerName),
    protocol: string(v.protocol),
    endpoint: nullable(v.endpoint),
    model: nullable(v.model),
    dimensions: v.dimensions === null ? null : number(v.dimensions),
    timeoutSeconds: number(v.timeoutSeconds),
    hasApiKey: boolean(v.hasApiKey),
    updatedAt: date(v.updatedAt),
    runtimeState: state(v.runtimeState, [
      "active",
      "pending",
      "unconfigured",
      "configured",
    ]),
    indexState: string(v.indexState),
    isApplied: boolean(v.isApplied),
  };
}
export function parseInferenceProviders(
  data: unknown,
): InferenceProviderSettings {
  const value = object(data);
  const kinds = ["openai", "azure-openai", "deepseek", "custom"] as const;
  const presets = array(value.presets, (item) => {
    const preset = object(item);
    return {
      kind: state(preset.kind, kinds) as InferenceProviderKind,
      name: string(preset.name),
      endpoint: nullable(preset.endpoint),
      endpointPlaceholder: string(preset.endpointPlaceholder),
      supportsEmbedding: boolean(preset.supportsEmbedding),
    };
  });
  if (
    presets.length !== kinds.length ||
    new Set(presets.map((p) => p.kind)).size !== kinds.length
  )
    throw new Error("Invalid provider presets");
  const providers = array(value.providers, (item) => {
    const provider = object(item);
    if (provider.protocol !== "openai-compatible")
      throw new Error("Invalid provider protocol");
    return {
      id: string(provider.id),
      name: string(provider.name),
      protocol: string(provider.protocol),
      endpoint: nullable(provider.endpoint),
      hasApiKey: boolean(provider.hasApiKey),
      updatedAt: date(provider.updatedAt),
      kind: state(provider.kind, kinds) as InferenceProviderKind,
    };
  });
  const routes = array(value.routes, parseInferenceRoute);
  if (
    routes.length !== 2 ||
    new Set(routes.map((route) => route.capability)).size !== 2 ||
    new Set(providers.map((provider) => provider.id)).size !==
      providers.length ||
    routes.some(
      (route) =>
        route.providerId &&
        !providers.some((provider) => provider.id === route.providerId),
    )
  )
    throw new Error("Invalid provider settings");
  return { providers, routes, presets };
}
export function applyInferenceProviderPreset(
  draft: InferenceProviderDraft,
  preset: InferenceProviderPreset,
): InferenceProviderDraft {
  return {
    ...draft,
    kind: preset.kind,
    name: preset.kind === "custom" ? "" : preset.name,
    endpoint: preset.endpoint ?? "",
    apiKey: "",
    embedding: {
      enabled: false,
      model: "",
      dimensions: null,
      timeoutSeconds: 30,
    },
    chat: { enabled: false, model: "", dimensions: null, timeoutSeconds: 30 },
  };
}
export function getInferenceProviders(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/inference/providers",
    signal,
    parse: parseInferenceProviders,
  });
}
export function saveInferenceProvider(
  draft: InferenceProviderDraft,
  signal: AbortSignal,
) {
  const model = ({ enabled, ...value }: InferenceModelDraft) =>
    enabled ? value : null;
  return httpRequest({
    method: "PUT",
    headers: { "X-ContextDepot-Management": "web" },
    url: "/settings/inference/providers",
    signal,
    timeout: 60_000,
    data: {
      ...draft,
      embedding: model(draft.embedding),
      chat: model(draft.chat),
    },
    parse: parseInferenceProviders,
  });
}
export function validateInferenceProviderDraft(
  draft: InferenceProviderDraft,
  hasApiKey: boolean,
) {
  const errors = new Set<string>();
  if (!["openai", "azure-openai", "deepseek", "custom"].includes(draft.kind))
    errors.add("kind");
  if (draft.kind === "deepseek" && draft.embedding.enabled)
    errors.add("embedding.unsupported");
  if (draft.kind === "azure-openai") {
    try {
      if (
        !new URL(draft.endpoint).pathname
          .replace(/\/$/, "")
          .toLowerCase()
          .endsWith("/openai/v1")
      )
        errors.add("endpoint");
    } catch {
      errors.add("endpoint");
    }
  }
  for (const capability of ["embedding", "chat"] as const) {
    const model = draft[capability];
    const issues = validateInferenceDraft(
      {
        providerName: draft.name,
        endpoint: draft.endpoint,
        apiKey: draft.apiKey,
        updatedAt: draft.updatedAt ?? draft.embeddingUpdatedAt,
        model: model.enabled ? model.model : "unused",
        dimensions: model.enabled ? model.dimensions : 1,
        timeoutSeconds: model.enabled ? model.timeoutSeconds : 30,
      },
      capability,
      hasApiKey,
    );
    for (const issue of issues)
      errors.add(
        issue === "providerName"
          ? "name"
          : ["model", "dimensions", "timeoutSeconds"].includes(issue)
            ? `${capability}.${issue}`
            : issue,
      );
  }
  return [...errors];
}
export function getSettingsOverview(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/overview",
    signal,
    parse: parseOverview,
  });
}
export function getAccessKeys(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/access-keys",
    signal,
    parse: parseKeys,
  });
}
export function getInferenceSettings(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/inference",
    signal,
    parse: (data) => {
      const routes = array(data, parseInferenceRoute);
      if (
        routes.length !== 2 ||
        new Set(routes.map((route) => route.capability)).size !== 2
      )
        throw new Error("Invalid Inference routes");
      return routes;
    },
  });
}
export function createAccessKey(
  name: string,
  workspaceIds: string[],
  signal: AbortSignal,
  canCreateRootWorkspaces = false,
) {
  return httpRequest({
    method: "POST",
    headers: { "X-ContextDepot-Management": "web" },
    url: "/settings/access-keys",
    data: { name, workspaceIds, canCreateRootWorkspaces },
    signal,
    parse: parseIssuedKey,
  });
}
export function rotateAccessKey(id: string, signal: AbortSignal) {
  return httpRequest({
    method: "POST",
    headers: { "X-ContextDepot-Management": "web" },
    url: `/settings/access-keys/${encodeURIComponent(id)}/rotate`,
    signal,
    parse: parseIssuedKey,
  });
}
export function revokeAccessKey(id: string, signal: AbortSignal) {
  return httpRequest({
    method: "POST",
    headers: { "X-ContextDepot-Management": "web" },
    url: `/settings/access-keys/${encodeURIComponent(id)}/revoke`,
    signal,
    parse: parseAccessKey,
  });
}
export function updateAccessKeyGrants(
  id: string,
  workspaceIds: string[],
  signal: AbortSignal,
  canCreateRootWorkspaces: boolean,
  expectedAccessVersion: string,
) {
  return httpRequest({
    method: "PUT",
    headers: { "X-ContextDepot-Management": "web" },
    url: `/settings/access-keys/${encodeURIComponent(id)}/grants`,
    data: { workspaceIds, canCreateRootWorkspaces, expectedAccessVersion },
    signal,
    parse: parseAccessKey,
  });
}
export function saveInferenceRoute(
  capability: InferenceRoute["capability"],
  draft: InferenceRouteDraft,
  signal: AbortSignal,
) {
  return httpRequest({
    method: "PUT",
    headers: { "X-ContextDepot-Management": "web" },
    url: `/settings/inference/${capability}`,
    data: {
      ...draft,
      model: draft.providerId ? draft.model.trim() : null,
      dimensions: draft.providerId ? draft.dimensions : null,
    },
    signal,
    timeout: 60_000,
    parse: parseInferenceRoute,
  });
}
export function validateInferenceRouteDraft(
  draft: InferenceRouteDraft,
  capability: InferenceRoute["capability"],
  settings: InferenceProviderSettings,
) {
  const errors: string[] = [];
  if (draft.providerId) {
    const provider = settings.providers.find(
      (item) => item.id === draft.providerId,
    );
    const preset = settings.presets.find(
      (item) => item.kind === provider?.kind,
    );
    if (
      !provider?.hasApiKey ||
      !provider.endpoint ||
      !draft.providerUpdatedAt ||
      !preset ||
      (capability === "embedding" && !preset.supportsEmbedding)
    )
      errors.push("providerId");
    if (!draft.model.trim() || draft.model.trim().length > 300)
      errors.push("model");
    if (
      capability === "embedding" &&
      (!Number.isInteger(draft.dimensions) ||
        !draft.dimensions ||
        draft.dimensions < 1 ||
        draft.dimensions > 16000)
    )
      errors.push("dimensions");
    if (capability === "chat" && draft.dimensions !== null)
      errors.push("dimensions");
  }
  if (
    !Number.isInteger(draft.timeoutSeconds) ||
    draft.timeoutSeconds < 1 ||
    draft.timeoutSeconds > 300
  )
    errors.push("timeoutSeconds");
  return errors;
}
export function validateInferenceDraft(
  draft: InferenceDraft,
  capability: InferenceRoute["capability"],
  hasApiKey: boolean,
) {
  const errors: string[] = [];
  if (!draft.providerName.trim() || draft.providerName.trim().length > 200)
    errors.push("providerName");
  if (!draft.model.trim() || draft.model.trim().length > 300)
    errors.push("model");
  try {
    const url = new URL(draft.endpoint);
    if (
      !["http:", "https:"].includes(url.protocol) ||
      url.username ||
      url.password ||
      url.search ||
      url.hash ||
      draft.endpoint.length > 2000
    )
      errors.push("endpoint");
  } catch {
    errors.push("endpoint");
  }
  if (
    capability === "embedding" &&
    (!Number.isInteger(draft.dimensions) ||
      !draft.dimensions ||
      draft.dimensions < 1 ||
      draft.dimensions > 16000)
  )
    errors.push("dimensions");
  if (
    !Number.isInteger(draft.timeoutSeconds) ||
    draft.timeoutSeconds < 1 ||
    draft.timeoutSeconds > 300
  )
    errors.push("timeoutSeconds");
  if ((!hasApiKey && !draft.apiKey.trim()) || draft.apiKey.length > 8192)
    errors.push("apiKey");
  return errors;
}

/** Validate a queue snapshot without treating missing counts as zero. */
export function parseProcessing(data: unknown) {
  const row = object(data);
  const asOf = date(row.asOf);
  if (!boolean(row.enabled)) return { asOf, enabled: false as const };
  return {
    asOf,
    enabled: true as const,
    queued: number(row.queued),
    processing: number(row.processing),
    deferred: number(row.deferred),
  };
}

/** Load the current queue separately from completed capture outcomes. */
export function getProcessing(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/agent-sessions/processing",
    signal,
    parse: parseProcessing,
  });
}

function counts<const T extends string>(
  input: unknown,
  fields: readonly T[],
  expected?: number,
) {
  const row = object(input);
  const values = Object.fromEntries(
    fields.map((key) => [key, number(row[key])]),
  ) as Record<T, number>;
  if (
    fields.reduce((sum, key) => sum + values[key], 0) !==
    (expected ?? number(row.total))
  )
    throw new Error("Invalid capture totals");
  return values;
}

/** Missing on older servers. A malformed extension must not discard the base snapshot. */
function parseWithoutCreated(
  row: Record<string, unknown>,
  total: number,
  actions: { reused: number; rejected: number; skipped: number },
) {
  if (!Object.hasOwn(row, "withoutCreatedBreakdown")) return undefined;
  try {
    const result = counts(
      row.withoutCreatedBreakdown,
      ["reuseOnly", "reuseWithExclusions", "noneAccepted"],
      total,
    );
    if (
      result.reuseOnly + result.reuseWithExclusions > actions.reused ||
      result.noneAccepted + result.reuseWithExclusions >
        actions.rejected + actions.skipped
    )
      return null;
    return result;
  } catch {
    return null;
  }
}

/** Validate both denominators and allow only known reason keys. */
export function parseOutcomes(input: unknown) {
  const row = object(input);
  const asOf = date(row.asOf);
  if (!boolean(row.enabled)) return { enabled: false as const, asOf };
  const windowStart = date(row.windowStart);
  if (Date.parse(asOf) - Date.parse(windowStart) !== 86400000)
    throw new Error("Invalid capture window");
  const turns = object(row.turns);
  const candidates = object(row.candidates);
  const actions = counts(candidates, [
    "created",
    "reused",
    "rejected",
    "skipped",
  ]);
  return {
    enabled: true as const,
    asOf,
    windowStart,
    turns: {
      total: number(turns.total),
      ...counts(turns, [
        "withCreated",
        "withoutCreated",
        "noDurableKnowledge",
        "failed",
        "other",
      ]),
    },
    withoutCreatedBreakdown: parseWithoutCreated(
      row,
      number(turns.withoutCreated),
      actions,
    ),
    candidates: { total: number(candidates.total), ...actions },
    rejectionReasons: counts(
      candidates.rejectionReasons,
      [
        "invalid_evidence",
        "semantic_mismatch",
        "insufficient_support",
        "safety_rejected",
      ],
      actions.rejected,
    ),
    skipReasons: counts(
      candidates.skipReasons,
      [
        "conflict",
        "supersedes",
        "refinement",
        "uncertain_relation",
        "recall_incomplete",
      ],
      actions.skipped,
    ),
  };
}

/** Request a fresh management snapshot only while the section is visible. */
export function getOutcomes(signal: AbortSignal) {
  return httpRequest({
    url: "/settings/agent-sessions/outcomes",
    signal,
    parse: parseOutcomes,
  });
}

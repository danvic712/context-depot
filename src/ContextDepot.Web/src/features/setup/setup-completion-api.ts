import { httpRequest } from "@/lib/http-client";
import {
  parseInferenceProviders,
  parseIssuedKey,
  type IssuedKey,
} from "@/features/settings/settings-api";
import type { setupProviderRequests } from "./setup-inference-draft";
import { type CreateWorkspace } from "@/features/spaces/workspace-management-api";

import { responseRecord } from "@/lib/response-values";
import { parseSetup, type SetupStatus } from "./setup-api";

export interface CompleteSetupDraft {
  workspace: CreateWorkspace;
  providers: ReturnType<typeof setupProviderRequests>;
  accessKeyName: string | null;
}
export interface SetupCompletion {
  status: SetupStatus;
  accessKey: IssuedKey | null;
}
/** Validate the final workspace and any newly issued key together. */
export function parseSetupCompletion(data: unknown): SetupCompletion {
  const value = responseRecord(data);
  const status = parseSetup(value.status);
  const accessKey =
    value.accessKey === null ? null : parseIssuedKey(value.accessKey);
  if (
    status.state !== "completed" ||
    (accessKey &&
      (!status.workspace ||
        accessKey.key.workspaceIds.length !== 1 ||
        !accessKey.key.workspaceIds.includes(status.workspace.id)))
  )
    throw new Error("Invalid setup completion");
  return { status, accessKey };
}
/** Read the provider catalog only inside the setup flow. */
export function getSetupInference(signal: AbortSignal) {
  return httpRequest({
    url: "/setup/inference",
    signal,
    parse: parseInferenceProviders,
  });
}
/** Confirm the workspace, providers and optional key in one request. */
export function completeSetup(draft: CompleteSetupDraft, signal: AbortSignal) {
  return httpRequest({
    method: "POST",
    url: "/setup/complete",
    headers: { "X-ContextDepot-Management": "web" },
    data: draft,
    signal,
    timeout: 60_000,
    parse: parseSetupCompletion,
  });
}

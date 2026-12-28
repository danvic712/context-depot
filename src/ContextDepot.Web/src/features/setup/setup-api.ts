import { httpRequest } from "@/lib/http-client";

export const setupSteps = [
  "workspace",
  "inference",
  "accessKey",
  "review",
] as const;
export type SetupStep = (typeof setupSteps)[number];
export interface SetupWorkspace {
  id: string;
  name: string;
  path: string;
  description: string | null;
}
export interface SetupStatus {
  state: "pending" | "inProgress" | "completed";
  workspace: SetupWorkspace | null;
  nextStep: SetupStep;
  mcpPath: "/mcp";
}

function object(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value))
    throw new Error("Invalid setup response");
  return value as Record<string, unknown>;
}
function text(value: unknown): string {
  if (typeof value !== "string" || !value.trim())
    throw new Error("Invalid setup text");
  return value;
}
export function isSetupStep(value: unknown): value is SetupStep {
  return setupSteps.some((step) => step === value);
}
export function parseSetup(data: unknown): SetupStatus {
  const value = object(data);
  if (
    !["pending", "inProgress", "completed"].some(
      (state) => state === value.state,
    ) ||
    !isSetupStep(value.nextStep) ||
    value.mcpPath !== "/mcp"
  )
    throw new Error("Invalid setup state");
  let workspace: SetupWorkspace | null = null;
  if (value.workspace !== null) {
    const item = object(value.workspace);
    if (item.description !== null && typeof item.description !== "string")
      throw new Error("Invalid setup description");
    workspace = {
      id: text(item.id),
      name: text(item.name),
      path: text(item.path),
      description: item.description,
    };
  }
  if (
    (value.state === "pending" &&
      (workspace || value.nextStep !== "workspace")) ||
    (value.state === "inProgress" && !workspace) ||
    (value.state === "completed" && value.nextStep !== "review")
  )
    throw new Error("Inconsistent setup state");
  return {
    state: value.state as SetupStatus["state"],
    workspace,
    nextStep: value.nextStep,
    mcpPath: "/mcp",
  };
}
export function getSetup(signal?: AbortSignal) {
  return httpRequest({ url: "/setup", signal, parse: parseSetup });
}

export function currentSetupStep(
  status: SetupStatus,
  requested: string | null,
): SetupStep {
  if (!status.workspace) return "workspace";
  if (
    isSetupStep(requested) &&
    setupSteps.indexOf(requested) <= setupSteps.indexOf(status.nextStep)
  )
    return requested;
  return status.nextStep;
}

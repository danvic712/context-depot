import type { TFunction } from "i18next";

/** Resolves the shared activity copy without inventing information for unknown tools. */
export function activityToolCopy(t: TFunction<"activity">, tool: string) {
  const title = t(`calls.operations.${tool}`, { defaultValue: "" });
  return {
    title: title || undefined,
    description: title
      ? t(`calls.operationDescriptions.${tool}`, { defaultValue: "" }) ||
        undefined
      : undefined,
  };
}

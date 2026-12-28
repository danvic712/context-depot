import { useLoadingLabels } from "@/hooks/use-loading-labels";
import type { DirectoryFilters } from "./directory-query";
import { WorkspaceContentType, WorkspaceUpdateWindow } from "./directory-enums";

const contentLabels = {
  [WorkspaceContentType.Contexts]: "spacesFilterContexts",
  [WorkspaceContentType.Documents]: "spacesFilterDocuments",
  [WorkspaceContentType.Both]: "spacesFilterBoth",
} as const;

/** Keep the applied chips and their loading placeholders the same width. */
export function useDirectoryFilterLabels(filters: DirectoryFilters) {
  const { t } = useLoadingLabels();
  return {
    keyword: filters.query
      ? t("spacesFilterKeyword", { query: filters.query })
      : undefined,
    content:
      filters.content === WorkspaceContentType.All
        ? undefined
        : t(contentLabels[filters.content]),
    updated:
      filters.updated === WorkspaceUpdateWindow.All
        ? undefined
        : filters.updated === WorkspaceUpdateWindow.Custom
          ? t("spacesFilterRange", {
              from: filters.from || t("spacesFilterAnyTime"),
              to: filters.to || t("spacesFilterAnyTime"),
            })
          : t("spacesFilterDays", { days: filters.updated }),
  };
}

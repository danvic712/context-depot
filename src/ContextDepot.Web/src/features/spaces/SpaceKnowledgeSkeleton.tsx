import { LayoutGroup } from "@/components/layout/LayoutGroup";
import { useTranslation } from "react-i18next";
import { Skeleton } from "@/components/ui/skeleton";
import { paginationDefaults } from "@/lib/pagination";
import configuredI18n from "@/lib/i18n";

/** Keep column labels aligned while translations load. */
export function SpaceKnowledgeColumns({
  loading = false,
}: {
  loading?: boolean;
}) {
  const { t, ready } = useTranslation(undefined, {
    i18n: configuredI18n,
    useSuspense: false,
  });
  return (
    <LayoutGroup className="space-knowledge-columns" aria-hidden="true">
      {loading && !ready ? (
        <>
          <Skeleton className="h-3 w-12" />
          <Skeleton className="h-3 w-10" />
          <Skeleton className="h-3 w-16" />
        </>
      ) : (
        <>
          <span>{t("spacesColumnTitle")}</span>
          <span>{t("spacesColumnType")}</span>
          <span>{t("spacesActivity")}</span>
        </>
      )}
    </LayoutGroup>
  );
}

/** Reserve the selected list or card layout before records arrive. */
export function SpaceKnowledgeSkeleton({
  layout = "list",
  count = paginationDefaults.pageSize,
}: {
  layout?: "list" | "cards";
  count?: number;
}) {
  return (
    <LayoutGroup
      className="space-knowledge-panel"
      data-layout={layout}
      aria-hidden="true"
    >
      <SpaceKnowledgeColumns loading />
      <ul className="space-knowledge-list" data-layout={layout}>
        {Array.from({ length: count }, (_, index) => (
          <li key={index}>
            <LayoutGroup className="space-knowledge-row space-knowledge-row-skeleton">
              <Skeleton className="space-knowledge-icon" />
              <span className="space-knowledge-title">
                <Skeleton as="span" className="block h-4 w-3/4" />
              </span>
              <Skeleton className="space-knowledge-type h-3 w-16" />
              <Skeleton className="space-knowledge-date h-3 w-20" />
              <Skeleton className="space-knowledge-arrow" />
            </LayoutGroup>
          </li>
        ))}
      </ul>
    </LayoutGroup>
  );
}

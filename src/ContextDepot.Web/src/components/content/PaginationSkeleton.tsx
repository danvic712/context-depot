import { useTranslation } from "react-i18next";
import { Skeleton } from "@/components/ui/skeleton";
import configuredI18n from "@/lib/i18n";
import { cn } from "@/lib/utils";
import "@/styles/pagination.css";

/** Reserve the pager without importing the interactive page-size picker. */
export function PaginationSkeleton({
  compact,
  className,
}: {
  compact?: boolean;
  className?: string;
}) {
  const { ready } = useTranslation(undefined, {
    i18n: configuredI18n,
    useSuspense: false,
  });
  return (
    <section
      className={cn(
        "pagination-bar",
        compact && "pagination-bar-compact",
        className,
      )}
      aria-hidden={!ready || undefined}
    >
      {!compact && <Skeleton className="pagination-summary-skeleton" />}
      <section className="pagination-controls">
        {ready && !compact && <Skeleton className="pagination-size-skeleton" />}
        <Skeleton className="pagination-navigation-skeleton" />
      </section>
    </section>
  );
}

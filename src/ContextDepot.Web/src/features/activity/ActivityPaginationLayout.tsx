import type { ReactNode } from "react";
import { PaginationSkeleton } from "@/components/content/PaginationSkeleton";
import "./activity-calls.css";

/** The timeline pager sits inside the record card, below its date groups. */
export function ActivityRecordPagination({
  children,
}: {
  children: ReactNode;
}) {
  return <section className="border-t px-3 py-2">{children}</section>;
}

/** Keep pagination and request feedback in the same footer. */
export function ActivityPaginationFooter({
  children,
}: {
  children: ReactNode;
}) {
  return (
    <footer className="activity-list-pagination space-y-2">{children}</footer>
  );
}

/** Unknown totals reserve the pagination layout without exposing fake controls. */
export function ActivityPaginationSkeleton() {
  return (
    <ActivityPaginationFooter>
      <PaginationSkeleton className="activity-pagination-skeleton" />
    </ActivityPaginationFooter>
  );
}

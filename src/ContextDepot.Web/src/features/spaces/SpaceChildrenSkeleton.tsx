import { paginationDefaults } from "@/lib/pagination";
import { SpaceListSkeleton } from "./SpaceListSkeleton";
import type { ReactNode } from "react";
import { PaginationSkeleton } from "@/components/content/PaginationSkeleton";
import { WorkspaceListPanel } from "./WorkspaceListPanel";

/** Keep known child counts when the parent already has pagination metadata. */
export function SpaceChildrenSkeleton({
  page = 1,
  totalCount,
  footer,
}: {
  page?: number;
  totalCount?: number;
  /** Supply the disabled pager for known totals. Omit it to reserve the startup layout. */
  footer?: ReactNode;
}) {
  const { pageSize } = paginationDefaults;
  const count =
    totalCount === undefined
      ? pageSize
      : Math.min(pageSize, Math.max(1, totalCount - (page - 1) * pageSize));
  return (
    <section className="space-children-skeleton" aria-hidden="true" inert>
      <WorkspaceListPanel>
        <ul className="workspace-list">
          <SpaceListSkeleton count={count} />
        </ul>
      </WorkspaceListPanel>
      {footer ?? <PaginationSkeleton className="space-directory-footer" />}
    </section>
  );
}

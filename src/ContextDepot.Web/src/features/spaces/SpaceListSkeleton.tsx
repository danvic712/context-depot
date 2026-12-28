import { LayoutGroup } from "@/components/layout/LayoutGroup";
import { Skeleton } from "@/components/ui/skeleton";
import { paginationDefaults } from "@/lib/pagination";
import { WorkspaceTreeItem, WorkspaceTreeLine } from "./WorkspaceTreeLine";

function WorkspaceRowSkeleton() {
  return (
    <LayoutGroup
      className="workspace-row workspace-row-skeleton"
      aria-hidden="true"
    >
      <Skeleton className="workspace-row-icon" />
      <LayoutGroup className="workspace-row-identity">
        <LayoutGroup className="workspace-row-title">
          <Skeleton className="workspace-title-skeleton" />
        </LayoutGroup>
        <Skeleton className="workspace-description-skeleton" />
      </LayoutGroup>
      <Skeleton className="workspace-row-summary workspace-summary-skeleton" />
      <Skeleton className="workspace-row-arrow" />
    </LayoutGroup>
  );
}

/** Reserve the nested tree gutter while loading a branch. */
export function WorkspaceTreeEntrySkeleton({ depth = 0 }: { depth?: number }) {
  return (
    <WorkspaceTreeItem depth={depth} placeholder>
      <WorkspaceTreeLine depth={depth}>
        <span className="workspace-tree-leaf">
          <span className="workspace-tree-glyph" />
        </span>
        <WorkspaceRowSkeleton />
      </WorkspaceTreeLine>
    </WorkspaceTreeItem>
  );
}

/** Keep list and tree placeholders independent of data fetching and row actions. */
export function SpaceListSkeleton({
  count = paginationDefaults.pageSize,
  tree = false,
}: {
  count?: number;
  tree?: boolean;
}) {
  return (
    <>
      {Array.from({ length: count }, (_, index) =>
        tree ? (
          <WorkspaceTreeEntrySkeleton key={index} />
        ) : (
          <li key={index} className="workspace-list-entry" aria-hidden="true">
            <WorkspaceRowSkeleton />
          </li>
        ),
      )}
    </>
  );
}

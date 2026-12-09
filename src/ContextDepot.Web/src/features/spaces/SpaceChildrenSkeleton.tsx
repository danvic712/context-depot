import { paginationDefaults } from "@/lib/pagination";
import { SpaceListSkeleton } from "./SpaceDirectory";
import {
  SpaceDirectoryFooter,
  WorkspaceListPanel,
} from "./SpaceDirectoryLayout";

export function SpaceChildrenSkeleton({
  page = 1,
  totalCount,
}: {
  page?: number;
  totalCount?: number;
}) {
  const { pageSize } = paginationDefaults;
  const count =
    totalCount === undefined
      ? pageSize
      : Math.min(pageSize, Math.max(1, totalCount - (page - 1) * pageSize));
  return (
    <div className="space-children-skeleton" aria-hidden="true" inert>
      <WorkspaceListPanel>
        <ul className="workspace-list">
          <SpaceListSkeleton count={count} />
        </ul>
      </WorkspaceListPanel>
      <SpaceDirectoryFooter
        page={page}
        pageSize={pageSize}
        totalCount={totalCount}
        loading
        onPageChange={totalCount === undefined ? undefined : () => {}}
      />
    </div>
  );
}

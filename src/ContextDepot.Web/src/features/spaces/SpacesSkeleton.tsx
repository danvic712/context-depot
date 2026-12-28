import { LayoutGroup } from "@/components/layout/LayoutGroup";
import { PlusIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useDisplayPreference } from "@/lib/display-preferences";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { PaginationSkeleton } from "@/components/content/PaginationSkeleton";
import { SpaceKnowledgeSkeleton } from "./SpaceKnowledgeSkeleton";
import { WorkspaceListPanel } from "./WorkspaceListPanel";
import { SpaceListSkeleton } from "./SpaceListSkeleton";
import { SpaceDirectoryFiltersSkeleton } from "./SpaceDirectoryFiltersSkeleton";
import { SpaceDetailHeadingSkeleton } from "./SpaceDetailHeading";
import {
  SpaceArchiveNote,
  ArchivedDocumentsSkeleton,
} from "./ArchivedDocumentsSkeleton";
import { SpaceBreadcrumbsSkeleton } from "./SpaceBreadcrumbsSkeleton";
import { SpaceChildrenSkeleton } from "./SpaceChildrenSkeleton";
import {
  SpaceContentsSkeletonToolbar,
  type SpaceDetailView,
} from "./SpaceContentsSkeleton";
import { SpaceActionSkeleton } from "./SpaceActionSkeleton";
import { hasDirectoryFilters, readDirectoryFilters } from "./directory-query";
import "@/styles/spaces.css";

export interface SpacesSkeletonProps {
  view?: "directory" | SpaceDetailView;
  search?: string;
}

export function SpacesSkeleton({
  detail = false,
  archived = false,
  view = detail ? (archived ? "archived" : "knowledge") : "directory",
  search = "",
}: SpacesSkeletonProps & { detail?: boolean; archived?: boolean }) {
  const params = new URLSearchParams(search);
  return view === "directory" ? (
    <SpaceDirectorySkeleton params={params} />
  ) : (
    <SpaceDetailSkeleton view={view} />
  );
}

function SpaceDirectorySkeleton({ params }: { params: URLSearchParams }) {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  const [pageSize] = useDisplayPreference("directoryPageSize");
  const filters = readDirectoryFilters(params);
  return (
    <LayoutGroup
      className="spaces-workbench spaces-directory-page spaces-page-skeleton"
      aria-hidden="true"
      inert
    >
      <PageHeaderSkeleton
        title={ready ? t("spacesTitle") : undefined}
        description={ready ? t("spacesSub") : undefined}
        actions={
          <SpaceActionSkeleton className="home-create-action">
            <PlusIcon data-icon="inline-start" />
            <span>{ready ? t("newSpace") : "\u00a0\u00a0\u00a0\u00a0"}</span>
          </SpaceActionSkeleton>
        }
      />
      <SpaceDirectoryFiltersSkeleton filters={filters} />
      <section className="space-directory">
        <WorkspaceListPanel>
          <ul className="workspace-list">
            <SpaceListSkeleton
              count={pageSize}
              tree={!hasDirectoryFilters(filters)}
            />
          </ul>
        </WorkspaceListPanel>
        <PaginationSkeleton className="space-directory-footer" />
      </section>
    </LayoutGroup>
  );
}

function SpaceDetailSkeleton({ view }: { view: SpaceDetailView }) {
  const archived = view === "archived";
  const [layout] = useDisplayPreference("knowledgeLayout");
  const [pageSize] = useDisplayPreference(
    archived ? "archivePageSize" : "knowledgePageSize",
  );
  return (
    <LayoutGroup
      className="spaces-workbench spaces-page-skeleton"
      aria-hidden="true"
      inert
    >
      <LayoutGroup className="space-browser">
        <LayoutGroup className="space-browser-main">
          <LayoutGroup className="space-detail-header">
            <SpaceBreadcrumbsSkeleton />
            <SpaceDetailHeadingSkeleton />
          </LayoutGroup>
          <SpaceContentsSkeletonToolbar view={view} />
          <LayoutGroup className="space-content-region">
            {view === "children" ? (
              <SpaceChildrenSkeleton />
            ) : (
              <section
                className={`space-knowledge-content${archived ? " archived-documents" : ""}`}
              >
                <LayoutGroup className="space-knowledge-workbench">
                  <LayoutGroup className="space-knowledge-list-pane">
                    {archived ? (
                      <>
                        <SpaceArchiveNote />
                        <ArchivedDocumentsSkeleton count={pageSize} />
                      </>
                    ) : (
                      <SpaceKnowledgeSkeleton
                        layout={layout}
                        count={pageSize}
                      />
                    )}
                    <PaginationSkeleton />
                  </LayoutGroup>
                </LayoutGroup>
              </section>
            )}
          </LayoutGroup>
        </LayoutGroup>
      </LayoutGroup>
    </LayoutGroup>
  );
}

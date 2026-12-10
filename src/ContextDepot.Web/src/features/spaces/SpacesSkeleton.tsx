import { PlusIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useDisplayPreference } from "@/lib/display-preferences";
import { PageHeaderSkeleton } from "@/components/content/PageHeader";
import { PaginationBar } from "@/components/content/PaginationBar";
import { SpaceKnowledgeSkeleton } from "./SpaceKnowledgeList";
import {
  SpaceDirectoryFooter,
  WorkspaceListPanel,
} from "./SpaceDirectoryLayout";
import { SpaceListSkeleton } from "./SpaceDirectory";
import { SpaceDirectoryFiltersSkeleton } from "./SpaceDirectoryFilters";
import { SpaceDetailHeadingSkeleton } from "./SpaceDetailHeading";
import {
  SpaceArchiveNote,
  ArchivedDocumentsSkeleton,
} from "./ArchivedDocumentsSkeleton";
import { SpaceBreadcrumbsSkeleton } from "./SpaceBreadcrumbs";
import { SpaceChildrenSkeleton } from "./SpaceChildrenSkeleton";
import {
  SpaceContentsSkeletonToolbar,
  type SpaceDetailView,
} from "./SpaceContentsSkeleton";
import { SpaceActionSkeleton } from "./SpaceActionSkeleton";
import {
  directoryPage,
  hasDirectoryFilters,
  readDirectoryFilters,
} from "./directory-query";
import { readSpacePanelPage } from "./space-route-loader";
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
    <SpaceDetailSkeleton view={view} params={params} />
  );
}

function SpaceDirectorySkeleton({ params }: { params: URLSearchParams }) {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  const [pageSize] = useDisplayPreference("directoryPageSize");
  const filters = readDirectoryFilters(params);
  return (
    <div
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
        <SpaceDirectoryFooter
          loading
          page={directoryPage(params)}
          pageSize={pageSize}
        />
      </section>
    </div>
  );
}

function SpaceDetailSkeleton({
  view,
  params,
}: {
  view: SpaceDetailView;
  params: URLSearchParams;
}) {
  const archived = view === "archived";
  const [layout] = useDisplayPreference("knowledgeLayout");
  const [pageSize] = useDisplayPreference(
    archived ? "archivePageSize" : "knowledgePageSize",
  );
  return (
    <div
      className="spaces-workbench spaces-page-skeleton"
      aria-hidden="true"
      inert
    >
      <div className="space-browser">
        <div className="space-browser-main">
          <div className="space-detail-header">
            <SpaceBreadcrumbsSkeleton />
            <SpaceDetailHeadingSkeleton />
          </div>
          <SpaceContentsSkeletonToolbar view={view} />
          <div className="space-content-region">
            {view === "children" ? (
              <SpaceChildrenSkeleton
                page={readSpacePanelPage(params, "childrenPage")}
              />
            ) : (
              <section
                className={`space-knowledge-content${archived ? " archived-documents" : ""}`}
              >
                <div className="space-knowledge-workbench">
                  <div className="space-knowledge-list-pane">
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
                    <PaginationBar
                      loading
                      page={readSpacePanelPage(
                        params,
                        archived ? "archivePage" : "knowledgePage",
                      )}
                      pageSize={pageSize}
                    />
                  </div>
                </div>
              </section>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

import { useTranslation } from "react-i18next";
import {
  ArchiveIcon,
  FilesIcon,
  FolderIcon,
  LayoutGridIcon,
  ListIcon,
  PlusIcon,
} from "lucide-react";
import { Separator } from "@/components/ui/separator";
import { Skeleton } from "@/components/ui/skeleton";
import { SpaceActionSkeleton } from "./SpaceActionSkeleton";

export type SpaceDetailView = "knowledge" | "children" | "archived";

export function SpaceContentsSkeletonToolbar({
  view,
}: {
  view: SpaceDetailView;
}) {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <div className="space-content-toolbar" aria-hidden="true">
      <div className="space-content-view">
        <span className="space-content-tab-skeleton">
          <FilesIcon />
          <span>{ready ? t("spacesKnowledgeTab") : "\u00a0"}</span>
          <Skeleton as="span" className="space-content-count w-[1ch] h-3" />
        </span>
        <span className="space-content-tab-skeleton">
          <FolderIcon />
          <span>{ready ? t("spacesChildrenTab") : "\u00a0"}</span>
          <Skeleton as="span" className="space-content-count w-[1ch] h-3" />
        </span>
      </div>
      <div className="space-content-actions">
        {view === "knowledge" && (
          <>
            <div className="space-layout-switch">
              <span
                className="space-layout-item-skeleton"
                data-slot="toggle-group-item"
              >
                <ListIcon />
              </span>
              <span
                className="space-layout-item-skeleton"
                data-slot="toggle-group-item"
              >
                <LayoutGridIcon />
              </span>
            </div>
            <Separator
              orientation="vertical"
              className="space-toolbar-divider"
            />
          </>
        )}
        <div className="space-toolbar-commands">
          {view === "knowledge" && (
            <SpaceActionSkeleton variant="outline" size="sm">
              <ArchiveIcon data-icon="inline-start" />
              <span>{ready ? t("spacesArchiveView") : "\u00a0"}</span>
            </SpaceActionSkeleton>
          )}
          {view === "archived" && (
            <SpaceActionSkeleton variant="outline" size="sm">
              <span>{ready ? t("spacesBackToKnowledge") : "\u00a0"}</span>
            </SpaceActionSkeleton>
          )}
          {view === "children" && (
            <SpaceActionSkeleton className="home-create-action">
              <PlusIcon data-icon="inline-start" />
              <span>{ready ? t("newChildSpace") : "\u00a0"}</span>
            </SpaceActionSkeleton>
          )}
        </div>
      </div>
    </div>
  );
}

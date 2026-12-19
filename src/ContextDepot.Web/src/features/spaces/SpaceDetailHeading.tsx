import {
  PageHeader,
  PageHeaderSkeleton,
} from "@/components/content/PageHeader";
import type { ReactNode } from "react";
import {
  ChevronDownIcon,
  FolderIcon,
  SearchIcon,
  Trash2Icon,
} from "lucide-react";
import { useTranslation } from "react-i18next";
import { SpaceActionSkeleton } from "./SpaceActionSkeleton";
import type { WorkspaceSummary } from "./workspace-summary";

/** Shows the selected space and its page-level actions below the breadcrumbs. */
export function SpaceDetailHeading({
  space,
  actions,
}: {
  space: WorkspaceSummary;
  actions: ReactNode;
}) {
  return (
    <PageHeader
      title={space.name}
      description={space.description ?? undefined}
      actions={actions}
      focusable
    />
  );
}

/** Mirrors the page header while the selected space is loading. */
export function SpaceDetailHeadingSkeleton() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  return (
    <PageHeaderSkeleton
      actions={
        <>
          <SpaceActionSkeleton
            className="space-browser-trigger"
            size="sm"
            variant="outline"
          >
            <FolderIcon />
            <span className="space-browser-trigger-label">
              {ready ? t("spacesSwitchSpace") : "\u00a0\u00a0\u00a0\u00a0"}
            </span>
            <ChevronDownIcon className="space-browser-trigger-chevron" />
          </SpaceActionSkeleton>
          <SpaceActionSkeleton
            className="space-search-action"
            size="sm"
            variant="outline"
          >
            <SearchIcon data-icon="inline-start" />
            <span>
              {ready ? t("spacesSearchAction") : "\u00a0\u00a0\u00a0\u00a0"}
            </span>
          </SpaceActionSkeleton>
          <SpaceActionSkeleton
            className="space-delete-action"
            variant="outline"
            size="icon"
          >
            <Trash2Icon />
          </SpaceActionSkeleton>
        </>
      }
    />
  );
}

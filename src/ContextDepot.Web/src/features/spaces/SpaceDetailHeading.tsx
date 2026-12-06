import {
  PageHeader,
  PageHeaderSkeleton,
} from "@/components/content/PageHeader";
import type { ReactNode } from "react";
import { Skeleton } from "@/components/ui/skeleton";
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
  return (
    <PageHeaderSkeleton
      actions={
        <>
          <Skeleton className="h-11 w-28" />
          <Skeleton className="h-11 w-24" />
        </>
      }
    />
  );
}

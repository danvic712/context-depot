import { Card } from "@/components/ui/card";
import { Fragment } from "react";
import { Separator } from "@/components/ui/separator";
import { Skeleton } from "@/components/ui/skeleton";
import {
  ActivityPaginationSkeleton,
  ActivityRecordPagination,
} from "./ActivityListPagination";
import "@/styles/activity.css";
import "@/styles/activity-skeleton.css";

const placeholderRows = [0, 1, 2];

function RowsSkeleton() {
  return (
    <Card aria-hidden="true" className="activity-record-surface gap-0 p-0">
      <ol className="activity-folios">
        <li className="activity-day">
          <header className="activity-day-stamp">
            <span className="activity-day-tile">
              <span className="activity-day-month">
                <Skeleton as="span" className="block h-2 w-5" />
              </span>
              <span className="activity-day-number">
                <Skeleton as="span" className="block h-[0.75em] w-[1em]" />
              </span>
              <span className="activity-day-weekday">
                <Skeleton as="span" className="mx-auto block h-2 w-5" />
              </span>
            </span>
          </header>
          <ol className="activity-day-items">
            {placeholderRows.map((row) => (
              <li key={row} className="activity-trace-entry">
                <span className="activity-trace-row">
                  <span className="activity-entry-time activity-skeleton-line">
                    <Skeleton as="span" className="h-3 w-8 max-w-full" />
                  </span>
                  <Skeleton as="span" className="activity-trace-marker" />
                  <span className="activity-trace-operation">
                    <span className="activity-operation-title activity-skeleton-line">
                      <Skeleton as="span" className="h-4 w-28 max-w-full" />
                    </span>
                    <span className="activity-operation-description activity-skeleton-line">
                      <Skeleton as="span" className="h-3 w-48 max-w-full" />
                    </span>
                    <span className="activity-operation-meta">
                      <span className="activity-skeleton-line">
                        <Skeleton as="span" className="h-3 w-24 max-w-full" />
                      </span>
                      <span className="activity-operation-source activity-skeleton-line">
                        <Skeleton as="span" className="h-3 w-20 max-w-full" />
                      </span>
                    </span>
                  </span>
                  <span className="activity-trace-result activity-skeleton-line">
                    <Skeleton as="span" className="h-3 w-8" />
                  </span>
                  <span className="activity-trace-duration activity-skeleton-line">
                    <Skeleton as="span" className="h-3 w-9" />
                  </span>
                </span>
              </li>
            ))}
          </ol>
        </li>
      </ol>
      <ActivityRecordPagination>
        <ActivityPaginationSkeleton />
      </ActivityRecordPagination>
    </Card>
  );
}

/** Status and coverage during an availability request with the settings link already live. */
export function ActivityAvailabilityStatusSkeleton() {
  return (
    <>
      <Skeleton as="span" aria-hidden="true" className="activity-collect-dot" />
      <Skeleton as="span" aria-hidden="true" className="h-3 w-16" />
      <span className="activity-coverage-slot" aria-hidden="true">
        <span className="activity-coverage-status">
          <Skeleton as="span" className="inline-block h-3 w-20 align-middle" />
        </span>
      </span>
    </>
  );
}

/** Page-header actions for the route placeholder before the settings link is live. */
export function ActivityAvailabilitySkeleton() {
  return (
    <p className="activity-collect" aria-hidden="true">
      <ActivityAvailabilityStatusSkeleton />
      <span className="activity-collect-settings-skeleton">
        <Skeleton as="span" className="h-3 w-20" />
      </span>
    </p>
  );
}

/** Full ledger placeholder while availability and filters are still loading. */
export function ActivityLedgerSkeleton({ label }: { label: string }) {
  return (
    <section
      role={label ? "status" : undefined}
      aria-label={label || undefined}
      aria-hidden={label ? undefined : true}
      className="grid min-w-0 gap-3"
    >
      <section aria-hidden="true" className="activity-filter-row">
        <Skeleton className="w-40 max-w-full" />
        <Skeleton className="w-24" />
        <Skeleton className="w-24" />
        <Skeleton className="w-40 max-w-full" />
        <Skeleton className="w-24" />
        <Skeleton className="w-16" />
      </section>
      <RowsSkeleton />
    </section>
  );
}

/** Results placeholder while a call page is loading; the toolbar is already live. */
export function ActivityCallsSkeleton({ label }: { label: string }) {
  return (
    <section role="status" aria-label={label} className="activity-call-results">
      <RowsSkeleton />
    </section>
  );
}

function DeliveriesPlaceholder({ inline = false }: { inline?: boolean }) {
  return (
    <div aria-hidden="true" className="space-y-2">
      <ul className="activity-return-events">
        {placeholderRows.map((row) => (
          <li key={row}>
            <section className="grid min-w-0 gap-0.5">
              <span className="activity-skeleton-line">
                <Skeleton as="span" className="h-4 w-48 max-w-full" />
              </span>
              <span className="activity-skeleton-line text-xs">
                <Skeleton as="span" className="h-3 w-36 max-w-full" />
              </span>
            </section>
          </li>
        ))}
      </ul>
      {!inline && (
        <>
          <Separator />
          <ActivityPaginationSkeleton />
        </>
      )}
    </div>
  );
}

/** Compact list placeholder for returned knowledge in the sheet or inline disclosure. */
export function ActivityDeliveriesSkeleton({
  label,
  inline,
}: {
  label: string;
  inline?: boolean;
}) {
  return (
    <section role="status" aria-label={label}>
      <DeliveriesPlaceholder inline={inline} />
    </section>
  );
}

/** Detail placeholder mirroring the metadata pairs and the knowledge section. */
export function ActivityDetailSkeleton({ label }: { label: string }) {
  return (
    <section role="status" aria-label={label} className="space-y-5">
      <section
        aria-hidden="true"
        className="grid grid-cols-[minmax(0,1fr)_minmax(0,2fr)] gap-x-3 gap-y-2 text-sm"
      >
        {Array.from({ length: 6 }, (_, pair) => (
          <Fragment key={pair}>
            <span className="activity-skeleton-line">
              <Skeleton as="span" className="h-3.5 w-20 max-w-full" />
            </span>
            <span className="activity-skeleton-line">
              <Skeleton as="span" className="h-3.5 w-40 max-w-full" />
            </span>
          </Fragment>
        ))}
      </section>
      <Separator aria-hidden="true" />
      <section aria-hidden="true" className="space-y-2">
        <span className="activity-skeleton-line">
          <Skeleton as="span" className="h-4 w-24" />
        </span>
        <DeliveriesPlaceholder />
      </section>
    </section>
  );
}

import { Card } from "@/components/ui/card";
import { ChevronRight } from "lucide-react";
import { Separator } from "@/components/ui/separator";
import { Skeleton } from "@/components/ui/skeleton";
import {
  ActivityPaginationSkeleton,
  ActivityRecordPagination,
} from "./ActivityPaginationLayout";
import "@/styles/activity.css";
import "@/styles/activity-skeleton.css";

const placeholderRows = [0, 1, 2];

function RowsSkeleton({ captures = false }: { captures?: boolean }) {
  return (
    <Card
      aria-hidden="true"
      className="activity-record-surface activity-ledger-placeholder gap-0 p-0"
    >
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
            {captures
              ? [0, 1, 2, 3, 4].map((row) => (
                  <li
                    key={row}
                    className="activity-trace-entry capture-session"
                  >
                    <span className="activity-trace-row capture-session-trigger">
                      <Skeleton
                        as="span"
                        className="activity-entry-time h-3 w-8"
                      />
                      <Skeleton as="span" className="activity-trace-marker" />
                      <span className="capture-identity">
                        <Skeleton as="span" className="h-3.5 w-28 max-w-full" />
                        <Skeleton as="span" className="h-2.5 w-20 max-w-full" />
                      </span>
                      <span className="capture-session-outcomes">
                        <Skeleton
                          as="span"
                          className="h-6 w-24 max-w-full rounded-full"
                        />
                      </span>
                      <ChevronRight className="capture-chevron" />
                    </span>
                  </li>
                ))
              : placeholderRows.map((row) => (
                  <li key={row} className="activity-trace-entry">
                    <span className="activity-trace-row">
                      <span className="activity-entry-time activity-skeleton-line">
                        <Skeleton as="span" className="h-3 w-8 max-w-full" />
                      </span>
                      <Skeleton as="span" className="activity-trace-marker" />
                      <span className="activity-trace-operation">
                        <span className="activity-operation-title activity-skeleton-line">
                          <Skeleton
                            as="span"
                            className="h-3.5 w-28 max-w-full"
                          />
                        </span>
                        <span className="activity-operation-description activity-skeleton-line w-full">
                          <Skeleton as="span" className="h-3 w-full" />
                          <Skeleton as="span" className="h-3 w-2/3" />
                        </span>
                        <span className="activity-operation-meta">
                          <span className="activity-skeleton-line">
                            <Skeleton
                              as="span"
                              className="h-3 w-24 max-w-full"
                            />
                          </span>
                          <span className="activity-operation-source activity-skeleton-line">
                            <Skeleton
                              as="span"
                              className="h-2.5 w-20 max-w-full"
                            />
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

/** Collection status during an availability request with the settings link already live. */
export function ActivityAvailabilityStatusSkeleton() {
  return (
    <>
      <Skeleton as="span" aria-hidden="true" className="activity-collect-dot" />
      <Skeleton as="span" aria-hidden="true" className="h-3 w-20" />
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

/** Reserve the time and action slots before the refresh control can mount. */
export function ActivityRefreshSkeleton() {
  return (
    <>
      <Skeleton as="span" aria-hidden="true" className="h-3 w-20" />
      <Skeleton
        as="span"
        aria-hidden="true"
        className="activity-refresh-action h-3 w-16"
      />
    </>
  );
}

/** Full ledger placeholder while availability and filters are still loading. */
export function ActivityLedgerSkeleton({ label }: { label: string }) {
  return (
    <section
      role={label ? "status" : undefined}
      aria-label={label || undefined}
      aria-hidden={label ? undefined : true}
      className="min-w-0"
    >
      <section aria-hidden="true" className="activity-filter-row mb-4">
        <Skeleton className="activity-date-trigger" />
        <Skeleton className="activity-date-trigger" />
        <Skeleton className="w-26" />
        <Skeleton className="w-26" />
        <Skeleton className="w-40 max-w-full" />
        <Skeleton className="w-26" />
        <Skeleton className="activity-call-submit w-18" />
      </section>
      <RowsSkeleton />
    </section>
  );
}

/** Match the active timeline while keeping the filters available. */
export function ActivityResultsSkeleton({
  label,
  captures,
}: {
  label: string;
  captures?: boolean;
}) {
  return (
    <section role="status" aria-label={label} className="activity-call-results">
      <RowsSkeleton captures={captures} />
    </section>
  );
}

function DeliveriesPlaceholder({ inline = false }: { inline?: boolean }) {
  return (
    <section
      aria-hidden="true"
      className="activity-deliveries-placeholder space-y-2"
    >
      <ul className="activity-return-events">
        {placeholderRows.map((row) => (
          <li key={row}>
            <section className="grid min-w-0 gap-0.5">
              <span className="activity-skeleton-line">
                <Skeleton as="span" className="h-3.5 w-48 max-w-full" />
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
    </section>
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

/** Reserve the same label column and line heights as the loaded facts. */
function FactsPlaceholder({ rows }: { rows: number }) {
  return (
    <section className="activity-detail-facts" aria-hidden="true">
      {Array.from({ length: rows }, (_, index) => (
        <span key={index} className="activity-fact-placeholder">
          <Skeleton as="span" className="h-3 w-14 max-w-full" />
          <Skeleton as="span" className="h-3 w-40 max-w-full" />
        </span>
      ))}
    </section>
  );
}

/** Reserve only the summary when the capture panel loads independently. */
export function ActivityDetailSkeleton({
  label,
  summaryOnly = false,
}: {
  label: string;
  summaryOnly?: boolean;
}) {
  return (
    <section role="status" aria-label={label}>
      <section aria-hidden="true" className="activity-call-summary pb-5">
        <header>
          <Skeleton as="span" className="me-auto h-4 w-36 max-w-full" />
          <Skeleton as="span" className="h-3 w-12" />
          <Skeleton as="span" className="h-[26px] w-14" />
        </header>
        <FactsPlaceholder rows={3} />
      </section>
      <Separator aria-hidden="true" />
      {!summaryOnly && (
        <section aria-hidden="true" className="capture-view">
          <Skeleton className="my-1 h-3.5 w-20" />
          <Skeleton className="h-3 w-3/5" />
          <Skeleton className="h-3 w-2/5" />
        </section>
      )}
    </section>
  );
}

/** The decision and processing facts occupy different slots from a list of turns. */
export function CaptureResultSkeleton({ label }: { label: string }) {
  return (
    <section role="status" aria-label={label} className="capture-detail">
      <span className="capture-decision" aria-hidden="true">
        <Skeleton as="span" className="h-6 w-20 rounded-full" />
        <Skeleton as="span" className="h-3.5 w-28 max-w-full" />
      </span>
      <Skeleton aria-hidden="true" className="my-1 h-3 w-2/3" />
      <FactsPlaceholder rows={4} />
    </section>
  );
}

/** One responsive row reserves the disclosure without guessing the number of turns. */
export function CaptureRoundsSkeleton({
  label,
  inSheet,
}: {
  label: string;
  inSheet: boolean;
}) {
  return (
    <section
      role="status"
      aria-label={label}
      className="capture-rounds"
      data-inline={inSheet}
    >
      {inSheet && (
        <p
          className="capture-retention activity-skeleton-line"
          aria-hidden="true"
        >
          <Skeleton as="span" className="h-3 w-32 max-w-full" />
        </p>
      )}
      <ol aria-hidden="true" className="capture-round-list">
        <li>
          <span className="capture-round">
            <span className="capture-context">
              <span className="activity-skeleton-line text-xs">
                <Skeleton as="span" className="h-3 w-36 max-w-full" />
              </span>
              <span className="activity-skeleton-line">
                <Skeleton as="span" className="h-3 w-20 max-w-full" />
              </span>
            </span>
            <span className="capture-decision">
              <Skeleton as="span" className="h-6 w-20 rounded-full" />
              <Skeleton as="span" className="h-3 w-24 max-w-full" />
            </span>
            <ChevronRight className="size-4" />
          </span>
        </li>
      </ol>
    </section>
  );
}

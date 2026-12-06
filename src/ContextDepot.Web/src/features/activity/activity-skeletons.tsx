import { Card } from "@/components/ui/card";
import { Fragment } from "react";
import { Skeleton } from "@/components/ui/skeleton";
import "@/styles/activity-skeleton.css";

function RowsSkeleton() {
  return (
    <Card aria-hidden="true" className="gap-0 p-0 shadow-none">
      <section className="activity-skeleton-folio">
        <header className="activity-skeleton-date">
          <Skeleton as="span" className="activity-skeleton-date-tile" />
        </header>
        <ol className="m-0 min-w-0 list-none divide-y p-0">
          {Array.from({ length: 3 }, (_, row) => (
            <li key={row} className="activity-skeleton-row">
              <Skeleton className="h-3 w-8 max-w-full" />
              <Skeleton className="size-1.5 justify-self-center rounded-full" />
              <div className="activity-skeleton-operation">
                <Skeleton className="h-4 w-28 max-w-full" />
                <Skeleton className="h-3 w-48 max-w-full" />
                <Skeleton className="h-3 w-36 max-w-full" />
              </div>
              <Skeleton className="activity-skeleton-result h-3 w-8" />
              <Skeleton className="activity-skeleton-duration h-3 w-9 justify-self-end" />
            </li>
          ))}
        </ol>
      </section>
    </Card>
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
    <section role="status" aria-label={label} className="grid min-w-0 gap-3">
      <RowsSkeleton />
    </section>
  );
}

/** Compact list placeholder for returned knowledge inside the call sheet. */
export function ActivityDeliveriesSkeleton({ label }: { label: string }) {
  return (
    <section role="status" aria-label={label} className="grid gap-2">
      {Array.from({ length: 3 }, (_, row) => (
        <section
          key={row}
          aria-hidden="true"
          className="grid gap-2 border-b py-2"
        >
          <Skeleton className="h-4 w-48 max-w-full" />
          <Skeleton className="h-3 w-36 max-w-full" />
        </section>
      ))}
    </section>
  );
}

/** Detail placeholder mirroring the metadata pairs and the knowledge section. */
export function ActivityDetailSkeleton({ label }: { label: string }) {
  return (
    <section role="status" aria-label={label} className="grid gap-5">
      <section
        aria-hidden="true"
        className="grid grid-cols-[minmax(0,1fr)_minmax(0,2fr)] gap-3"
      >
        {Array.from({ length: 6 }, (_, pair) => (
          <Fragment key={pair}>
            <Skeleton className="h-3.5 w-20 max-w-full" />
            <Skeleton className="h-3.5 w-40 max-w-full" />
          </Fragment>
        ))}
      </section>
      <section aria-hidden="true" className="grid gap-2 border-t pt-4">
        <Skeleton className="h-4 w-24" />
        <Skeleton className="h-3.5 w-56 max-w-full" />
        <Skeleton className="h-3.5 w-36 max-w-full" />
      </section>
    </section>
  );
}

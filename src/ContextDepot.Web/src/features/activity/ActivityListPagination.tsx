import type { ReactNode } from "react";
import {
  PaginationBar,
  type PaginationBarProps,
} from "@/components/content/PaginationBar";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import type { RequestFailure } from "@/lib/request-failure";
import "./activity-calls.css";

interface ActivityListPaginationProps extends PaginationBarProps {
  error?: RequestFailure;
  errorTitle: string;
  onRetry(): void;
}

/** The timeline pager sits inside the record card, below its date groups. */
export function ActivityRecordPagination({
  children,
}: {
  children: ReactNode;
}) {
  return <section className="border-t px-3 py-2">{children}</section>;
}

function ActivityPaginationFooter({ children }: { children: ReactNode }) {
  return (
    <footer className="activity-list-pagination space-y-2">{children}</footer>
  );
}

/** Unknown totals reserve the pagination layout without exposing fake controls. */
export function ActivityPaginationSkeleton() {
  return (
    <ActivityPaginationFooter>
      <PaginationBar loading className="activity-pagination-skeleton" />
    </ActivityPaginationFooter>
  );
}

/** Paginates the committed activity results, with feedback for a failed page request. */
export function ActivityListPagination({
  error,
  errorTitle,
  onRetry,
  ...props
}: ActivityListPaginationProps) {
  return (
    <ActivityPaginationFooter>
      <PaginationBar
        {...props}
        disabled={props.loading}
        pageSizeDisabled={false}
      />
      {error && (
        <RequestFeedback
          compact
          stale
          title={errorTitle}
          failure={error}
          pending={props.loading}
          onRetry={onRetry}
        />
      )}
    </ActivityPaginationFooter>
  );
}

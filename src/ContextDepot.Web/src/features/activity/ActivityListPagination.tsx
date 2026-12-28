import {
  PaginationBar,
  type PaginationBarProps,
} from "@/components/content/PaginationBar";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import type { RequestFailure } from "@/lib/request-failure";
import { ActivityPaginationFooter } from "./ActivityPaginationLayout";

interface ActivityListPaginationProps extends PaginationBarProps {
  error?: RequestFailure;
  errorTitle: string;
  onRetry(): void;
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

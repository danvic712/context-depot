import { useEffect, useState, useCallback, type ReactNode } from "react";
import { Link, useLocation } from "react-router";
import {
  ArrowRight,
  ClipboardCheck,
  CheckCircle,
  ChevronRight,
  Clock,
  TriangleAlert,
  Copy,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import {
  Item,
  ItemContent,
  ItemTitle,
  ItemDescription,
} from "@/components/ui/item";
import { Skeleton } from "@/components/ui/skeleton";
import { reviews, title, useReviewText } from "./api";
import type { ReviewRow, ReviewSummary } from "./contracts";
import { reviewIssuePath } from "./review-filters";
import "./reviews.css";

import { Summary, useReviewSummary } from "./summary-context";
/** Share one authorized snapshot between navigation, workspace directory and home. */
export function ReviewProvider({ children }: { children: ReactNode }) {
  const [summary, set] = useState<ReviewSummary>();
  const [failed, fail] = useState(false);
  const [epoch, bump] = useState(0);
  const refresh = useCallback(() => bump((x) => x + 1), []);
  const { pathname } = useLocation();
  useEffect(() => {
    const c = new AbortController();
    function clear() {
      set(undefined);
      fail(true);
    }
    if (!document.hidden)
      reviews
        .summary(c.signal)
        .then((x) => {
          if (!c.signal.aborted) {
            set(x);
            fail(false);
          }
        })
        .catch(() => {
          if (!c.signal.aborted) clear();
        });
    const timer = setTimeout(refresh, 30000);
    function visibility() {
      if (document.hidden) {
        c.abort();
        set(undefined);
      } else refresh();
    }
    window.addEventListener("focus", refresh);
    document.addEventListener("visibilitychange", visibility);
    return () => {
      clearTimeout(timer);
      c.abort();
      window.removeEventListener("focus", refresh);
      document.removeEventListener("visibilitychange", visibility);
    };
  }, [epoch, pathname, refresh]);
  return (
    <Summary.Provider value={{ summary, failed, refresh }}>
      {children}
    </Summary.Provider>
  );
}
export function ReviewCount({ workspaceId }: { workspaceId?: string }) {
  const { summary } = useReviewSummary();
  const n = workspaceId
    ? summary?.workspaces.find((w) => w.workspaceId === workspaceId)?.openCount
    : summary?.openCount;
  return n ? <Badge className="review-count">{n}</Badge> : null;
}
/** No candidate text or quotes appear in navigation. */
function ReviewLink({ row }: { row: ReviewRow }) {
  const t = useReviewText();
  const Icon = row.evidenceExpiresAt
    ? Clock
    : row.kind === "duplicate"
      ? Copy
      : TriangleAlert;
  const heading =
    title(row, t("unknownTitle")) +
    (row.targetCount > 1 ? " × " + row.targetCount : "");
  return (
    <Item asChild variant="default" size="sm">
      <Link
        to={reviewIssuePath(row.id)}
        state={{ home: true }}
        className="review-link"
      >
        <Icon
          size={18}
          aria-label={t(row.kind)}
          className={row.priority === "high" ? "urgent" : ""}
        />
        <ItemContent>
          <ItemTitle>{heading}</ItemTitle>
          <ItemDescription>
            {row.workspaceName} · {t(row.kind)}
          </ItemDescription>
          {row.evidenceExpiresAt && row.status === "open" && (
            <small className="urgent">
              {t("expires")} ·{" "}
              {new Date(row.evidenceExpiresAt).toLocaleString()}
            </small>
          )}
          {row.status === "snoozed" && row.remindAt && (
            <small>{new Date(row.remindAt).toLocaleString()}</small>
          )}
        </ItemContent>
        <ChevronRight size={15} />
      </Link>
    </Item>
  );
}
export function HomeReviews() {
  const { summary: s, failed, refresh } = useReviewSummary();
  const t = useReviewText();
  return (
    <aside className="review-home">
      <Card className="review-card">
        {failed ? (
          <Button variant="outline" onClick={refresh}>
            {t("failure")} {t("retry")}
          </Button>
        ) : !s ? (
          <Skeleton className="h-16" />
        ) : s.openCount === 0 ? (
          <Button asChild variant="ghost">
            <Link to="/reviews">
              <CheckCircle />
              {t("noIssues")}
              <ChevronRight />
            </Link>
          </Button>
        ) : (
          <>
            <h2>
              <ClipboardCheck />
              {t("pending")} <Badge>{s.openCount}</Badge>
            </h2>
            <small>
              {t("totals", {
                high: s.highPriorityCount,
                due: s.expiringWithin24hCount,
              })}
            </small>
            {s.previewItems.map((r) => (
              <ReviewLink key={r.id} row={r} />
            ))}
            <Button asChild>
              <Link to="/reviews">
                {t("all")}
                <ArrowRight />
              </Link>
            </Button>
          </>
        )}
      </Card>
    </aside>
  );
}

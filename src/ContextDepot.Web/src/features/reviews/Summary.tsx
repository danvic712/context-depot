import { useEffect, useState, useCallback, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import { ClipboardCheck, Clock, TriangleAlert, Copy } from "lucide-react";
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
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import { requestFailure, type RequestFailure } from "@/lib/request-failure";
import { reviews, title, useReviewText } from "./api";
import type { ReviewRow, ReviewSummary } from "./contracts";
import { reviewIssuePath } from "./review-filters";
import "./reviews.css";

import { Summary, useReviewSummary } from "./summary-context";
/** Share one authorized snapshot between navigation, workspace directory and home. */
export function ReviewProvider({ children }: { children: ReactNode }) {
  const [snapshot, setSnapshot] = useState<{
    epoch: number;
    pathname: string;
    summary?: ReviewSummary;
    failure?: RequestFailure;
  }>();
  const [epoch, bump] = useState(0);
  const refresh = useCallback(() => bump((x) => x + 1), []);
  const { pathname } = useLocation();
  useEffect(() => {
    const c = new AbortController();
    if (!document.hidden)
      reviews
        .summary(c.signal)
        .then((summary) => {
          if (!c.signal.aborted) setSnapshot({ epoch, pathname, summary });
        })
        .catch((error: unknown) => {
          if (!c.signal.aborted)
            setSnapshot({ epoch, pathname, failure: requestFailure(error) });
        });
    const timer = setTimeout(refresh, 30000);
    function visibility() {
      if (document.hidden) {
        c.abort();
        setSnapshot(undefined);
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
    <Summary.Provider
      value={{
        summary: snapshot?.summary,
        failure: snapshot?.failure,
        pending: snapshot?.epoch !== epoch || snapshot?.pathname !== pathname,
        refresh,
      }}
    >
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
            {row.priority === "high" && ` · ${t("high")}`}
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
      </Link>
    </Item>
  );
}
export function HomeReviews() {
  const { summary: s, failure, pending, refresh } = useReviewSummary();
  const t = useReviewText();
  const { t: homeText } = useTranslation();
  if (failure) {
    return (
      <section className="review-home" aria-label={t("pending")}>
        <RequestFeedback
          title={homeText("homeReviewLoadError")}
          failure={failure}
          onRetry={refresh}
          pending={pending}
          compact
        />
      </section>
    );
  }
  if (s?.openCount === 0) return null;
  const first = s?.previewItems[0];
  return (
    <section className="review-home" aria-label={t("pending")}>
      <Card className="review-card">
        {!s ? (
          <Skeleton className="h-16" />
        ) : (
          <>
            <div className="home-review-header">
              <h2>
                <ClipboardCheck aria-hidden="true" />
                {t("pending")} <Badge>{s.openCount}</Badge>
              </h2>
              <Button variant="link" asChild>
                <Link to="/reviews">{t("all")}</Link>
              </Button>
            </div>
            {s.expiringWithin24hCount > 0 && (
              <p className="home-review-warning">
                <TriangleAlert aria-hidden="true" />
                {homeText("homeEvidenceExpiring", {
                  count: s.expiringWithin24hCount,
                })}
              </p>
            )}
            {first && <ReviewLink row={first} />}
          </>
        )}
      </Card>
    </section>
  );
}

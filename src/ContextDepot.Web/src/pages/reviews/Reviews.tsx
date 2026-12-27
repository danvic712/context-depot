import { useRef, useEffect, useState, useCallback } from "react";
import {
  ChevronDown,
  ClipboardCheck,
  SearchX,
  CircleAlert,
  FilterX,
  ArrowLeft,
  ListChecks,
} from "lucide-react";
import { useCaptureText } from "@/features/activity/use-capture-text";
import { hasActivityReturn } from "@/features/activity/capture-return";
import {
  Link,
  useNavigate,
  useLocation,
  useParams,
  useSearchParams,
} from "react-router";
import "@/styles/pagination.css";
import { PageHeader } from "@/components/content/PageHeader";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ReviewRowsSkeleton } from "@/features/reviews/ReviewSkeleton";
import {
  Empty,
  EmptyHeader,
  EmptyTitle,
  EmptyDescription,
  EmptyMedia,
  EmptyContent,
} from "@/components/ui/empty";
import { ReviewFilters } from "@/features/reviews/ReviewFilters";
import {
  reviewFilters,
  contextReviewsPath,
} from "@/features/reviews/review-filters";
import {
  getSearchWorkspaces,
  type SearchWorkspace,
} from "@/features/knowledge/search-api";
import { ReviewDisclosure } from "@/features/reviews/ReviewDisclosure";
import { useReviewSummary } from "@/features/reviews/summary-context";
import { Scan } from "@/features/reviews/Discovery";
import { ReviewEditor } from "@/features/reviews/ReviewEditor";
import { failure, reviews, useReviewText } from "@/features/reviews/api";
import type { ReviewPage } from "@/features/reviews/contracts";

/** A direct issue never starts queue polling or scrolls through placeholders. */
export function Reviews() {
  const { issueId, contextId } = useParams();
  const location = useLocation();
  return (
    <Workbench
      key={issueId ?? location.pathname + location.search}
      issueId={issueId}
      contextId={contextId}
    />
  );
}
function Workbench({
  issueId,
  contextId,
}: {
  issueId?: string;
  contextId?: string;
}) {
  const [expanded, expand] = useState<string>();
  const id = issueId ?? expanded;
  const location = useLocation();
  const from = location.state?.searchReturn;
  const searchReturn =
    typeof from === "string" && /^\/search(?:\?|$)/.test(from)
      ? from
      : undefined;
  const [params] = useSearchParams();
  const t = useReviewText();
  const { refresh } = useReviewSummary();
  const [spaces, setSpaces] = useState<SearchWorkspace[]>([]);
  const [spaceState, setSpaceState] = useState<"loading" | "ready" | "failed">(
    "loading",
  );
  const depth = useRef(1);
  const [page, set] = useState<ReviewPage>(),
    [cursor, more] = useState(""),
    [epoch, reload] = useState(0);
  const [error, fail] = useState(""),
    [busy, pending] = useState(true);
  const query = params.toString(),
    status = params.get("status") || "open";
  const reviewStatus = ["resolved", "obsolete", "dismissed"].includes(status)
    ? "closed"
    : status;
  const update = useCallback(() => {
    pending(true);
    fail("");
    more("");
    reload((n) => n + 1);
    refresh();
  }, [refresh]);
  useEffect(() => {
    const c = new AbortController();
    getSearchWorkspaces(c.signal)
      .then((rows) => {
        if (c.signal.aborted) return;
        setSpaces(rows);
        setSpaceState("ready");
      })
      .catch(() => {
        if (c.signal.aborted) return;
        setSpaces([]);
        setSpaceState("failed");
      });
    return () => c.abort();
  }, [epoch]);

  useEffect(() => {
    const c = new AbortController();
    if (issueId) return;
    const filters = reviewFilters(new URLSearchParams(query));
    if (contextId) filters.contextId = contextId;
    async function read() {
      if (cursor) return reviews.list(c.signal, { ...filters, cursor });
      // Rebuild from fresh cursors. Never merge authorized results with a stale window.
      let current = await reviews.list(c.signal, filters);
      for (let n = 1; n < depth.current && current.nextCursor; n++) {
        const more = await reviews.list(c.signal, {
          ...filters,
          cursor: current.nextCursor,
        });
        current = {
          items: [
            ...new Map(
              [...current.items, ...more.items].map((row) => [row.id, row]),
            ).values(),
          ],
          nextCursor: more.nextCursor,
        };
      }
      return current;
    }
    read()
      .then((r) => {
        if (!c.signal.aborted) {
          if (cursor) depth.current++;
          set((old) =>
            !cursor || !old
              ? r
              : {
                  ...r,
                  items: [
                    ...new Map(
                      [...old.items, ...r.items].map((x) => [x.id, x]),
                    ).values(),
                  ],
                },
          );
        }
      })
      .catch((e) => {
        if (!c.signal.aborted) {
          if (failure(e) !== "failure" || !cursor) set(undefined);
          fail(failure(e));
        }
      })
      .finally(() => {
        if (!c.signal.aborted) pending(false);
      });
    return () => c.abort();
  }, [query, cursor, epoch, issueId, contextId]);
  useEffect(() => {
    if (issueId) return;
    window.addEventListener("focus", update);
    const timer = setInterval(() => {
      if (!document.hidden) update();
    }, 30000);
    return () => {
      window.removeEventListener("focus", update);
      clearInterval(timer);
    };
  }, [update, issueId]);
  const queue = location.state?.queue;
  const queueReturn =
    typeof queue === "string" &&
    /^\/reviews(?:\/context\/[\w-]+)?(?:\?|$)/.test(queue)
      ? queue
      : "/reviews";
  const back = searchReturn ?? (location.state?.home ? "/" : queueReturn);
  const navigate = useNavigate();
  const activity = useCaptureText();
  const returnAction = hasActivityReturn(location.state?.activityReturn) ? (
    <Button variant="outline" onClick={() => void navigate(-1)}>
      <ArrowLeft />
      {activity.t("qBack")}
    </Button>
  ) : (
    <Button asChild variant="outline">
      <Link to={back}>
        <ArrowLeft />
        {t(
          searchReturn
            ? "searchBack"
            : location.state?.home
              ? "backHome"
              : "backQueue",
        )}
      </Link>
    </Button>
  );
  if (issueId)
    return (
      <section className="review-workbench">
        <PageHeader
          title={t("issueDetail")}
          actions={
            <section className="review-actions">
              {returnAction}
              {(searchReturn || location.state?.home) && (
                <Button asChild variant="ghost">
                  <Link to="/reviews">
                    <ListChecks />
                    {t("allReviews")}
                  </Link>
                </Button>
              )}
            </section>
          }
        />
        <Card className="review-card review-single">
          <ReviewEditor
            id={issueId}
            standalone
            workspace={(w) => spaces.find((s) => s.id === w)?.path}
            refresh={update}
          />
        </Card>
      </section>
    );
  const filtered =
    status !== reviewStatus ||
    Object.keys(reviewFilters(params)).some((key) => key !== "status");

  const initial = !page && busy;
  const empty = !initial && !page?.items.length;
  const single = empty && !id;
  const items = page?.items ?? [];
  // Deep links and completed issues can fall outside the current page. Keep the
  // editor keyed by issue even when a refresh moves it out of the filtered list.
  const entries: { id: string; row?: ReviewPage["items"][number] }[] =
    items.map((row) => ({ id: row.id, row }));
  if (id && !items.some((row) => row.id === id)) entries.unshift({ id });
  const selectedIndex = items.findIndex((row) => row.id === id);
  const next = items[selectedIndex + 1] ?? items.find((row) => row.id !== id);
  const clearFilters = (
    <Button asChild variant="outline" size="sm">
      <Link
        to={contextId ? contextReviewsPath(contextId) : "/reviews"}
        state={{ searchReturn }}
      >
        <FilterX />
        {t("clear")}
      </Link>
    </Button>
  );
  const emptyState = (
    <Empty className="review-empty" role={error ? "alert" : "status"}>
      <EmptyHeader>
        <EmptyMedia
          variant="icon"
          className="rounded-full border bg-muted text-muted-foreground"
        >
          {error ? (
            <CircleAlert />
          ) : filtered ? (
            <SearchX />
          ) : (
            <ClipboardCheck />
          )}
        </EmptyMedia>
        <EmptyTitle className="text-sm font-semibold tracking-normal">
          {t(
            error
              ? "queueFailure"
              : filtered
                ? "noneFound"
                : reviewStatus === "closed"
                  ? "emptyClosed"
                  : reviewStatus === "snoozed"
                    ? "emptySnoozed"
                    : "noIssues",
          )}
        </EmptyTitle>
        {(error || filtered || reviewStatus === "open") && (
          <EmptyDescription>
            {t(error || (filtered ? "filterHint" : "emptyHint"))}
          </EmptyDescription>
        )}
      </EmptyHeader>
      {(error || filtered) && (
        <EmptyContent>
          {error ? (
            <Button variant="outline" onClick={update}>
              {t("retry")}
            </Button>
          ) : (
            clearFilters
          )}
        </EmptyContent>
      )}
    </Empty>
  );
  return (
    <section className="review-workbench">
      <PageHeader
        description={t(contextId ? "contextHint" : "description")}
        title={t(contextId ? "contextQueue" : "title")}
        actions={
          <section className="review-actions">
            {searchReturn
              ? returnAction
              : contextId && (
                  <Button variant="outline" asChild>
                    <Link to="/search">
                      <ArrowLeft />
                      {t("searchFallback")}
                    </Link>
                  </Button>
                )}
            {contextId ? (
              <Button asChild variant="ghost">
                <Link to="/reviews">
                  <ListChecks />
                  {t("allReviews")}
                </Link>
              </Button>
            ) : (
              <Scan
                initial={params.get("workspaceId") ?? undefined}
                spaces={spaces}
                spaceState={spaceState}
                onRefresh={update}
              />
            )}
          </section>
        }
      />
      <ReviewFilters
        spaces={spaces}
        status={reviewStatus}
        clear={
          (filtered || reviewStatus !== "open") &&
          !(single && filtered && !error)
            ? clearFilters
            : null
        }
      />
      {single ? (
        <Card className="review-empty-surface">{emptyState}</Card>
      ) : (
        <Card className="review-card review-queue">
          <section
            className="review-rows"
            aria-busy={busy}
            aria-label={t("queue")}
          >
            <header className="review-columns" aria-hidden="true">
              <span>{t("subject")}</span>
              <span>{t("issueType")}</span>
              <span>{t("origin")}</span>
              <span>{t("rank")}</span>
              <span>
                {t(
                  reviewStatus === "snoozed"
                    ? "reminder"
                    : reviewStatus === "closed"
                      ? "outcome"
                      : "created",
                )}
              </span>
            </header>
            {entries.map((entry) => (
              <ReviewDisclosure
                key={entry.id}
                row={entry.row}
                open={entry.id === id}
                locating={initial}
                onOpenChange={(value) => expand(value ? entry.id : undefined)}
              >
                {entry.id === id && (
                  <ReviewEditor
                    id={entry.id}
                    standalone={!entry.row}
                    workspace={(w) => spaces.find((s) => s.id === w)?.path}
                    refresh={update}
                    next={next?.id}
                    queue={location.pathname + location.search}
                  />
                )}
              </ReviewDisclosure>
            ))}
            {initial ? (
              <section role="status" aria-label={t("loadingQueue")}>
                <ReviewRowsSkeleton />
              </section>
            ) : (
              <>
                {/* A background refresh keeps the current footer and scroll range intact. */}
                {busy && cursor ? (
                  <ReviewRowsSkeleton count={1} />
                ) : error ? (
                  <Button
                    variant="outline"
                    onClick={() => {
                      if (cursor && error === "failure") {
                        pending(true);
                        fail("");
                        reload((x) => x + 1);
                      } else update();
                    }}
                  >
                    {t(error)} {t("retry")}
                  </Button>
                ) : page?.nextCursor ? (
                  <footer className="pagination-bar review-pagination">
                    <Button
                      variant="ghost"
                      disabled={busy}
                      aria-label={t("more")}
                      aria-describedby="review-loaded"
                      onClick={() => {
                        pending(true);
                        more(page.nextCursor!);
                      }}
                    >
                      <ChevronDown aria-hidden="true" />
                      {t("more")}
                      <span id="review-loaded" className="pagination-summary">
                        {t("loaded", { n: items.length })}
                      </span>
                    </Button>
                  </footer>
                ) : (
                  !empty && <small>{t("count", { n: items.length })}</small>
                )}
              </>
            )}
          </section>
        </Card>
      )}
    </section>
  );
}

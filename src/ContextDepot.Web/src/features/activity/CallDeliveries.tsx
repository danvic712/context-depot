import { useCallback } from "react";
import { useTranslation } from "react-i18next";
import { BookOpenIcon } from "lucide-react";
import { RequestFeedback } from "@/components/feedback/RequestFeedback";
import {
  Empty,
  EmptyHeader,
  EmptyMedia,
  EmptyTitle,
} from "@/components/ui/empty";
import { Separator } from "@/components/ui/separator";
import { ActivityDeliveriesSkeleton } from "./activity-skeletons";
import { ActivityListPagination } from "./ActivityListPagination";
import { getCallDeliveries } from "./activity-api";
import {
  activityEventKey,
  activitySpanKey,
  type ActivitySpanIdentity,
} from "./activity-identity";
import { useActivityPager } from "./use-activity-pager";
import { activityClock, activityTime } from "./activity-time";

/** Read returned knowledge only while the disclosure or the complete detail is open. */
export function CallDeliveries({
  identity: { traceId, spanId },
  inline = false,
}: {
  identity: ActivitySpanIdentity;
  inline?: boolean;
}) {
  const { t, i18n } = useTranslation("activity");
  const locale = i18n.resolvedLanguage ?? i18n.language;
  const load = useCallback(
    (page: number, pageSize: number, signal: AbortSignal) =>
      getCallDeliveries({ traceId, spanId }, page, pageSize, signal),
    [traceId, spanId],
  );
  const pager = useActivityPager(
    `call-details:${activitySpanKey({ traceId, spanId })}`,
    load,
  );
  const { shown, error, loading, retry } = pager;

  if (!shown) {
    return error ? (
      <RequestFeedback
        title={t("detail.deliveriesError")}
        failure={error}
        pending={loading}
        onRetry={retry}
      />
    ) : (
      <ActivityDeliveriesSkeleton label={t("detail.loadingDeliveries")} />
    );
  }

  return (
    <section
      aria-label={t("detail.deliveries")}
      aria-busy={loading}
      className="space-y-2"
    >
      {shown.items.length === 0 ? (
        <Empty className="gap-2 border-0 px-2 py-4 md:p-4">
          <EmptyHeader>
            <EmptyMedia variant="icon">
              <BookOpenIcon aria-hidden="true" />
            </EmptyMedia>
            <EmptyTitle className="text-sm font-normal text-muted-foreground">
              {t("detail.emptyDeliveries")}
            </EmptyTitle>
          </EmptyHeader>
        </Empty>
      ) : (
        <ul role="list" className="activity-return-events">
          {shown.items.map((delivery) => {
            const { title, workspace } = delivery.knowledge;
            return (
              <li
                key={activityEventKey(delivery)}
                className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 py-2 [overflow-wrap:anywhere]"
              >
                <section className="grid min-w-0 gap-0.5">
                  <p className="font-medium">
                    {title || t("detail.missingKnowledge")}
                  </p>
                  <p className="flex flex-wrap gap-x-3 text-xs text-muted-foreground">
                    <span>
                      {t("detail.workspace", {
                        name:
                          workspace.label ||
                          workspace.path ||
                          t("detail.missingWorkspace"),
                      })}
                    </span>
                    <span>
                      {t(`detail.presentations.${delivery.presentation}`)}
                    </span>
                    <time
                      dateTime={delivery.servedAt}
                      title={activityTime(delivery.servedAt, locale)}
                    >
                      <span aria-hidden="true">
                        {activityClock(delivery.servedAt, locale)}
                      </span>
                      <span className="sr-only">
                        {activityTime(delivery.servedAt, locale)}
                      </span>
                    </time>
                    {delivery.knowledge.type === "document" && (
                      <span>
                        {t("detail.version")}{" "}
                        {delivery.versions.length
                          ? delivery.versions.map(
                              ({ contentHash, kind }, index) => (
                                <span key={contentHash ?? kind}>
                                  {index > 0 && ", "}
                                  {contentHash ? (
                                    <code title={contentHash}>
                                      <span aria-hidden="true">
                                        {contentHash.slice(0, 12)}…
                                      </span>
                                      <span className="sr-only">
                                        {contentHash}
                                      </span>
                                    </code>
                                  ) : (
                                    t("detail.unknownVersion")
                                  )}
                                </span>
                              ),
                            )
                          : t("detail.unknownVersion")}
                      </span>
                    )}
                  </p>
                </section>
              </li>
            );
          })}
        </ul>
      )}
      {(!inline || error || shown.totalCount > shown.pageSize) && (
        <>
          <Separator />
          <ActivityListPagination
            page={shown.page}
            pageSize={shown.pageSize}
            totalCount={shown.totalCount}
            itemCount={shown.items.length}
            loading={loading}
            onPageChange={pager.go}
            onPageSizeChange={inline ? undefined : pager.setPageSize}
            error={error}
            errorTitle={t("detail.pageError")}
            onRetry={retry}
          />
        </>
      )}
    </section>
  );
}

import { useLayoutEffect, useRef, type ReactNode } from "react";
import { ChevronRight, Clock, Copy, TriangleAlert } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import { title, useReviewText } from "./api";
import type { ReviewRow } from "./contracts";

/** Render authorized metadata only. The editor owns the short-lived evidence. */
function IssueSummary({ row }: { row: ReviewRow }) {
  const t = useReviewText();
  const expiry = row.status === "open" && row.evidenceExpiresAt;
  const reminder = row.status === "snoozed" && row.remindAt;
  const date = reminder || row.createdAt;
  const done = row.status !== "open" && row.status !== "snoozed";
  const Icon = expiry ? Clock : row.kind === "duplicate" ? Copy : TriangleAlert;
  const heading =
    title(row, t("unknownTitle")) +
    (row.targetCount > 1 ? " × " + row.targetCount : "");
  return (
    <>
      <Icon
        size={17}
        aria-hidden="true"
        className={row.priority === "high" ? "urgent" : undefined}
      />
      <span className="review-subject">
        <strong title={heading}>{heading}</strong>
        <small title={row.workspaceName}>{row.workspaceName}</small>
        {expiry && (
          <small className="urgent">
            {t("expires")} ·{" "}
            <time dateTime={expiry}>{new Date(expiry).toLocaleString()}</time>
          </small>
        )}
      </span>
      <span className="review-kind">{t(row.kind)}</span>
      <span className="review-origin">{t(row.source)}</span>
      <Badge variant="secondary" data-priority={row.priority}>
        {t(row.priority)}
      </Badge>
      <span className="review-when" data-event={done || !!reminder}>
        {done
          ? t(row.status)
          : date && (
              <time dateTime={date} title={new Date(date).toLocaleString()}>
                {new Date(date).toLocaleString(undefined, {
                  month: "short",
                  day: "numeric",
                  hour: "2-digit",
                  minute: "2-digit",
                })}
              </time>
            )}
      </span>
    </>
  );
}

/** The route controls a single disclosure, including issues outside the loaded page. */
export function ReviewDisclosure({
  row,
  open,
  onOpenChange,
  locating = false,
  children,
}: {
  row?: ReviewRow;
  open: boolean;
  /** Wait for the initial list to place a deep-linked issue before scrolling. */
  locating?: boolean;
  onOpenChange: (open: boolean) => void;
  children: ReactNode;
}) {
  const t = useReviewText();
  const trigger = useRef<HTMLButtonElement>(null);

  useLayoutEffect(() => {
    if (!open || locating) return;
    const frame = requestAnimationFrame(() => {
      const node = trigger.current;
      if (!node) return;
      const rect = node.getBoundingClientRect();
      if (rect.top < 72 || rect.bottom > window.innerHeight - 280)
        node.scrollIntoView({ block: "start", behavior: "instant" });
    });
    return () => cancelAnimationFrame(frame);
  }, [open, locating]);
  return (
    <Collapsible
      className="review-disclosure"
      open={open}
      onOpenChange={onOpenChange}
    >
      <CollapsibleTrigger ref={trigger} className="review-entry">
        <ChevronRight className="review-chevron" size={16} aria-hidden="true" />
        {row ? (
          <IssueSummary row={row} />
        ) : (
          <strong className="review-related">{t("related")}</strong>
        )}
      </CollapsibleTrigger>
      <CollapsibleContent className="review-expanded">
        {open && children}
      </CollapsibleContent>
    </Collapsible>
  );
}

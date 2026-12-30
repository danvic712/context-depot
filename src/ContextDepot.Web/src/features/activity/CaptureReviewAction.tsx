import { useContext, useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { useLocation, useNavigate } from "react-router";
import { ClipboardCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import { reviewIssuePath } from "../reviews/review-filters";
import { useReviewSummary } from "../reviews/summary-context";
import {
  captureEvidence,
  captureReview,
  type CandidateReview,
} from "./capture-api";
import { useCaptureText } from "./use-capture-text";
import { useExpiry } from "./use-capture-expiry";
import {
  ReviewOrigin,
  ReviewNotice,
  saveActivityReturn,
} from "./capture-return";

/** The drawer can request discovery, but decisions require the review editor. */
export function CaptureReviewAction({
  initial,
  footer,
  turnRef,
  index,
  deadline,
  onLost,
}: {
  initial: CandidateReview;
  footer: HTMLElement;
  turnRef: string;
  index: number;
  deadline: number;
  onLost: () => void;
}) {
  const { t, time } = useCaptureText();
  const navigate = useNavigate();
  const location = useLocation();
  const { refresh } = useReviewSummary();
  const origin = useContext(ReviewOrigin);
  const report = useContext(ReviewNotice);
  const [review, set] = useState(initial);
  const [uncertain, setUncertain] = useState(false);
  const until = Math.min(deadline, review.deadline ?? deadline);
  const expired = useExpiry(until, onLost);
  const [confirm, ask] = useState(false);
  const [pending, busy] = useState(false);
  const [message, notify] = useState("");
  const request = useRef<AbortController | null>(null);
  useEffect(() => () => request.current?.abort(), []);
  useEffect(() => {
    if (!confirm) return;
    function cancel(e: KeyboardEvent) {
      if (e.key === "Escape") {
        e.preventDefault();
        e.stopPropagation();
        if (!request.current) ask(false);
      }
    }
    window.addEventListener("keydown", cancel, true);
    return () => window.removeEventListener("keydown", cancel, true);
  }, [confirm]);
  if (expired) return null;
  const linked = review.state === "linked" && review.reviewRef;
  const eligible =
    review.state === "eligible" && review.requestRef && review.requestId;
  const status = review.status;
  const closed =
    status === "resolved" || status === "dismissed" || status === "obsolete";
  const stateLabel =
    status === "open"
      ? t("qOpen")
      : status === "snoozed"
        ? t("qSnoozed") + (review.remind ? " · " + time(review.remind) : "")
        : status === "resolved"
          ? t("qResolved")
          : status === "dismissed"
            ? t("qDismissed")
            : status === "obsolete"
              ? t("qObsolete")
              : eligible
                ? t("qEligible")
                : t("qUnavailable");
  function lost(status: number | undefined) {
    if (status !== 401 && status !== 403 && status !== 404 && status !== 409)
      return false;
    report(status === 409 ? "qBasisChanged" : "qLost");
    onLost();
    return true;
  }
  async function checkReceipt(signal: AbortSignal) {
    setUncertain(true);
    notify(t("qUnknownReceipt"));
    try {
      const evidence = await captureEvidence({ turnRef, index }, signal);
      if (signal.aborted) return;
      const next = evidence.review;
      if (
        evidence.deadline <= Date.now() ||
        !evidence.summary ||
        !next ||
        next.state === "unavailable"
      ) {
        lost(404);
        return;
      }
      if (next.state === "linked") {
        set(next);
        refresh();
        notify(t("qLinked"));
      } else if (
        next.state === "eligible" &&
        next.indices.join() === review.indices.join()
      ) {
        // Preserve the original sealed confirmation. The server revalidates its basis on retry.
        set({ ...review, deadline: Math.min(until, evidence.deadline) });
        notify(t("qRetrySubmit"));
      } else {
        lost(409);
        return;
      }
      setUncertain(false);
    } catch (error) {
      if (!signal.aborted)
        lost((error as { response?: { status?: number } })?.response?.status);
    }
  }
  async function act() {
    if (request.current || Date.now() >= until) return;
    report(undefined);
    if (eligible && !confirm && !uncertain) {
      notify("");
      ask(true);
      return;
    }
    const controller = new AbortController();
    request.current = controller;
    busy(true);
    notify("");
    try {
      if (uncertain) {
        await checkReceipt(controller.signal);
        return;
      }
      const result = await captureReview(review, controller.signal);
      if (controller.signal.aborted) return;
      if (result.issueId) {
        saveActivityReturn(location.key, turnRef, index, until, origin);
        await navigate(reviewIssuePath(result.issueId), {
          state: { activityReturn: location.key },
        });
      } else if (result.review) {
        set(result.review);
        ask(false);
        refresh();
        notify(t(result.outcome === "created" ? "qNew" : "qLinked"));
      }
    } catch (error) {
      if (controller.signal.aborted) return;
      const status = (error as { response?: { status?: number } })?.response
        ?.status;
      ask(false);
      if (lost(status)) return;
      if (eligible) await checkReceipt(controller.signal);
      else notify(t("qFailure"));
    } finally {
      request.current = null;
      if (!controller.signal.aborted) busy(false);
    }
  }
  return (
    <section
      className="mt-3 rounded-[var(--radius-control)] bg-primary/10 p-3 text-sm"
      role="status"
      aria-live="polite"
    >
      <strong className="flex items-center gap-2 text-primary">
        <ClipboardCheck className="size-4" />
        {t("qReview")}
      </strong>
      {!uncertain && (
        <p className="mt-1">
          {confirm
            ? t("qConfirmText", { indices: review.indices.join(", ") })
            : stateLabel}
        </p>
      )}
      {message && <small>{message}</small>}
      {createPortal(
        <span className="contents" data-review-confirm={confirm}>
          {confirm && (
            <Button
              variant="outline"
              disabled={pending}
              onClick={() => ask(false)}
            >
              {t("qCancel")}
            </Button>
          )}
          {(linked || eligible) && (
            <Button
              disabled={pending}
              aria-busy={pending}
              onClick={() => void act()}
            >
              {uncertain
                ? t("qCheckStatus")
                : linked
                  ? t(closed ? "qHistory" : "qGo")
                  : t(confirm ? "qConfirm" : "qSubmit")}
            </Button>
          )}
        </span>,
        footer,
      )}
    </section>
  );
}

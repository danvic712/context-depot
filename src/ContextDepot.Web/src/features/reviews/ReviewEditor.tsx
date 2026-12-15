import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import { useKnowledgeReading } from "@/features/knowledge/knowledge-reading-context";
import { reviewIssuePath } from "./review-filters";
import { Difference } from "./Difference";
import { useEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router";
import { useTranslation } from "react-i18next";
import {
  Clock,
  Ellipsis,
  Expand,
  ArrowRight,
  Pencil,
  CircleAlert,
  CheckCircle,
  ExternalLink,
} from "lucide-react";
import { Separator } from "@/components/ui/separator";
import { Field, FieldLabel, FieldError } from "@/components/ui/field";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuTrigger,
  DropdownMenuGroup,
  DropdownMenuItem,
} from "@/components/ui/dropdown-menu";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { ReviewDetailSkeleton } from "./ReviewSkeleton";
import { Textarea } from "@/components/ui/textarea";
import { Checkbox } from "@/components/ui/checkbox";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";

import {
  AlertDialog,
  AlertDialogContent,
  AlertDialogTitle,
  AlertDialogDescription,
  AlertDialogCancel,
  AlertDialogFooter,
} from "@/components/ui/alert-dialog";
import { KnowledgeOpenLink } from "@/features/knowledge/KnowledgeOpenLink";
import { knowledgePath } from "@/features/knowledge/knowledge-routes";
import { Report, TargetSearch } from "./Discovery";
import {
  reviews,
  sameReviewContent,
  reviewRequestId,
  failure,
  title,
  leaseMs,
  useReviewText,
} from "./api";
import type {
  ReviewRecord,
  ReviewDetail,
  ReviewCommand,
  ReviewPreview,
  ReviewResult,
} from "./contracts";

function writesKnowledge(action: string) {
  return ["correct", "supplement", "adopt", "archive"].includes(action);
}
type Pending = { preview: ReviewPreview; command: ReviewCommand };
type Props = {
  id: string;
  workspace: (id: string) => string | undefined;
  refresh: () => void;
  next?: string;
  queue?: string;
  standalone: boolean;
};
/** Keep sensitive state scoped to the selected issue. Renew while visible and discard late replies. */
export function ReviewEditor({
  id,
  workspace,
  refresh,
  next,
  queue,
  standalone,
}: Props) {
  const t = useReviewText();
  const { state } = useLocation();
  const invalidate = useKnowledgeReading()?.invalidate;
  const [target, choose] = useState<string>();
  const [epoch, reload] = useState(0);
  const [detail, set] = useState<ReviewDetail>();
  const [selecting, setSelecting] = useState(false);
  const accessDeadline = useRef<number | undefined>(undefined);
  const editor = useRef<HTMLElement>(null);
  const [reservedHeight, reserve] = useState<number>();
  const [error, fail] = useState("");
  const [result, finish] = useState<ReviewResult>();
  const [pending, confirm] = useState<Pending>();
  const [busy, start] = useState(false);
  const work = useRef<AbortController | null>(null);
  const [drafts, edit] = useState<
    Partial<Record<"correct" | "supplement", string>>
  >({});
  const [checked, check] = useState(false),
    [coexist, agree] = useState(false),
    [editing, setEditing] = useState(false);
  const [mode, change] = useState<"correct" | "supplement">("correct");
  const { t: common } = useTranslation();
  const unresolved = useRef<string | null>(null);
  function resetDecision(keepDraft = false) {
    work.current?.abort();
    confirm(undefined);
    start(false);
    if (!keepDraft) {
      edit({});
      setEditing(false);
    }
    check(false);
    agree(false);
    finish(undefined);
  }
  function clear(keepDraft = false) {
    accessDeadline.current = undefined;
    set(undefined);
    setSelecting(false);
    resetDecision(keepDraft);
  }
  useEffect(() => {
    let timer: number | undefined, deadline: number | undefined;
    let current: AbortController | undefined;
    let previous: ReviewDetail | undefined;
    function hide(preserve = false) {
      current?.abort();
      clearTimeout(timer);
      clearTimeout(deadline);
      const safe =
        preserve &&
        previous?.issue.source !== "capture" &&
        previous?.evidence.state === "none";
      clear(safe);
      if (!safe) previous = undefined;
    }
    async function load() {
      if (document.hidden) return;
      const c = new AbortController();
      current = c;
      const sent = Date.now();
      try {
        const d = await reviews
          .detail(id, c.signal, target)
          .catch(async (error: unknown) => {
            // A successful write may have superseded the selected target before the receipt arrived.
            const requestId = unresolved.current;
            if (
              !target ||
              !requestId ||
              c.signal.aborted ||
              failure(error) !== "conflictError"
            )
              throw error;
            const latest = await reviews.detail(id, c.signal);
            if (!latest.history.some((entry) => entry.requestId === requestId))
              throw error;
            return latest;
          });
        if (c.signal.aborted) return;
        const ttl = leaseMs(d, Date.now() - sent);
        if (!ttl) {
          hide();
          fail("forbidden");
          return;
        }
        clearTimeout(deadline);
        const expires = d.accessValidUntil ? Date.now() + ttl : undefined;
        if (d.accessValidUntil)
          deadline = window.setTimeout(() => {
            hide();
            fail("unavailable");
            if (
              d.evidence.expiresAt &&
              Date.parse(d.evidence.expiresAt) <=
                Date.parse(d.accessValidUntil!)
            ) {
              previous = undefined;
              fail("");
              reload((n) => n + 1);
            }
          }, ttl);
        if (
          previous &&
          (d.issue.version !== previous.issue.version ||
            d.issue.status !== previous.issue.status ||
            JSON.stringify([d.targets, d.evidence, d.allowedActions]) !==
              JSON.stringify([
                previous.targets,
                previous.evidence,
                previous.allowedActions,
              ]))
        ) {
          clear();
          fail("conflictError");
        }
        if (unresolved.current) {
          const receipt = d.history.find(
            (entry) => entry.requestId === unresolved.current,
          );
          if (receipt) {
            unresolved.current = null;
            clear();
            finish(receipt);
            choose(undefined);
            if (writesKnowledge(receipt.action)) invalidate?.();
            fail("");
            refresh();
          } else if (!work.current || work.current.signal.aborted)
            fail("unknownReceipt");
        }
        accessDeadline.current = expires;
        previous = d;
        reserve(undefined);
        setSelecting(false);
        set(d);
        timer = window.setTimeout(load, d.accessValidUntil ? 15000 : 30000);
      } catch (e) {
        if (!c.signal.aborted) {
          hide();
          fail(failure(e));
          refresh();
        }
      }
    }
    function blur() {
      // Keep only the geometry while sensitive content and pending writes are cleared.
      const height = editor.current?.getBoundingClientRect().height;
      if (height) reserve(height);
      hide(true);
    }
    function refocus() {
      blur();
      if (document.hidden) return;
      fail("");
      void load();
    }
    // Switching records must never renew the previous evidence lease.
    if (accessDeadline.current !== undefined) {
      const remaining = accessDeadline.current - Date.now();
      if (remaining <= 0) hide();
      else
        deadline = window.setTimeout(() => {
          hide();
          fail("unavailable");
        }, remaining);
    }
    void load();
    window.addEventListener("blur", blur);
    window.addEventListener("focus", refocus);
    document.addEventListener("visibilitychange", refocus);
    return () => {
      current?.abort();
      work.current?.abort();
      clearTimeout(timer);
      clearTimeout(deadline);
      window.removeEventListener("blur", blur);
      window.removeEventListener("focus", refocus);
      document.removeEventListener("visibilitychange", refocus);
    };
  }, [id, target, epoch, refresh, invalidate]);
  useEffect(() => {
    if (!pending) return;
    const { expiresAt, serverNow } = pending.preview;
    const ttl = Date.parse(expiresAt) - Date.parse(serverNow);
    const timer = window.setTimeout(
      () => {
        confirm(undefined);
        fail("conflictError");
      },
      Math.max(0, ttl),
    );
    return () => window.clearTimeout(timer);
  }, [pending]);

  function select(value?: string) {
    if (busy) return;
    resetDecision();
    setSelecting(true);
    choose(value);
    fail("");
    reload((n) => n + 1);
  }
  if (!detail)
    return (
      <section
        className="review-loading"
        style={
          !error && reservedHeight
            ? { height: reservedHeight, overflow: "hidden" }
            : undefined
        }
      >
        {error ? (
          <section role="alert" className="review-state">
            <CircleAlert size={28} />
            <h2>{t("detailFailure")}</h2>
            <p>{t(error === "invalid" ? "invalidDetail" : error)}</p>
            <Button
              variant="outline"
              onClick={() => select(error === "invalid" ? undefined : target)}
            >
              {t(error === "invalid" && target ? "resetTarget" : "retry")}
            </Button>
          </section>
        ) : (
          <section role="status" aria-label={t("loadingDetail")}>
            <ReviewDetailSkeleton />
          </section>
        )}
      </section>
    );
  const {
    issue,
    targets,
    evidence,
    allowedActions,
    history,
    comparisonStatus,
    requiresTargetConfirmation,
  } = detail;
  const path = workspace(issue.workspaceId);
  const item =
    targets.find((x) => x.id === target) ??
    (!requiresTargetConfirmation ? targets[0] : undefined);
  const closed = !["open", "snoozed"].includes(issue.status);
  const choosing =
    !closed && !result && requiresTargetConfirmation && targets.length > 0;
  const duplicate =
    choosing && issue.kind === "duplicate" && targets.length > 1;
  const recordName = (x: ReviewRecord) =>
    x.title || x.key || x.content.slice(0, 60);
  const text =
    drafts[mode] ?? (mode === "correct" ? (item?.content ?? "") : "");
  const unchanged = item && sameReviewContent(item.content, text);
  const option = (name: string) => allowedActions.find((a) => a.name === name);
  async function execute(action: string, submit?: Pending, days?: number) {
    if (!detail || busy || selecting) return;
    const writing = writesKnowledge(action);
    const cmd: ReviewCommand = {
      version: issue.version,
      action,
      targetId: writing ? item?.id : undefined,
      content: ["correct", "supplement"].includes(action) ? text : undefined,
      targetConfirmed: writing && requiresTargetConfirmation && checked,
      targetToken:
        writing && requiresTargetConfirmation ? detail.targetToken : undefined,
      coexistenceConfirmed: action === "supplement" && coexist,
      days,
    };
    const c = new AbortController();
    work.current = c;
    start(true);
    fail("");
    try {
      if (submit) {
        unresolved.current = submit.command.requestId ?? null;
        const r = await reviews.decide(id, submit.command, c.signal);
        if (c.signal.aborted) return;
        clear();
        unresolved.current = null;
        finish(r);
        choose(undefined);
        if (writesKnowledge(r.action)) invalidate?.();
        refresh();
        reload((n) => n + 1);
      } else {
        const preview = await reviews.preview(id, cmd, c.signal);
        if (!c.signal.aborted)
          confirm({
            preview,
            command: {
              ...cmd,
              previewToken: preview.previewToken,
              requestId: reviewRequestId(),
            },
          });
      }
    } catch (e) {
      if (c.signal.aborted) return;
      const code = failure(e);
      if (submit && code !== "failure") unresolved.current = null;
      if (code === "forbidden") {
        clear();
        refresh();
      } else if (code === "conflictError") {
        clear();
        refresh();
        reload((n) => n + 1);
      } else if (submit && code === "failure") {
        fail("retrySubmit");
        return;
      } else confirm(undefined);
      fail(code);
    } finally {
      if (!c.signal.aborted) start(false);
    }
  }
  function invalidatePreview() {
    work.current?.abort();
    if (error === "invalid") fail("");
    start(false);
    confirm(undefined);
  }
  function action(name: string) {
    const write = writesKnowledge(name);
    const opt = option(name);
    const disabled =
      !opt?.enabled ||
      busy ||
      (write && (!item || (requiresTargetConfirmation && !checked))) ||
      (name === "supplement" && !coexist) ||
      (["correct", "supplement"].includes(name) && (!text.trim() || unchanged));
    return (
      <Button
        key={name}
        variant={
          name === mode || name === "adopt" || name === "archive"
            ? "default"
            : "outline"
        }
        size="sm"
        disabled={disabled}
        title={
          opt?.reason
            ? t(opt.reason)
            : name === "adopt"
              ? t("adopt")
              : undefined
        }
        onClick={() => execute(name)}
      >
        {t(
          name === "correct"
            ? "preview"
            : name === "supplement"
              ? "previewSupplement"
              : name === "adopt"
                ? "previewAdopt"
                : name === "archive"
                  ? "previewArchive"
                  : name === "keep" && duplicate
                    ? "keepAll"
                    : name,
        )}
        {(name === mode || name === "adopt") && (
          <ArrowRight data-icon="inline-end" />
        )}
      </Button>
    );
  }
  const record = (value: string, label: string) => (
    <KnowledgeOpenLink
      item={{ type: "context", id: value, spaceId: issue.workspaceId }}
      to={knowledgePath("context", value, issue.workspaceId)}
    >
      {t(label)} <ExternalLink size={14} />
    </KnowledgeOpenLink>
  );
  function validity(x: ReviewRecord) {
    const end = [x.validUntil, x.expiresAt]
      .filter((v): v is string => !!v)
      .map(Date.parse);
    const until = end.length
      ? new Date(Math.min(...end)).toLocaleString()
      : t("forever");
    return x.validFrom
      ? new Date(x.validFrom).toLocaleString() + " – " + until
      : until;
  }
  const detailLink = queue && (
    <Button asChild variant="ghost" className="review-expand-link">
      <Link
        to={reviewIssuePath(id)}
        state={{ queue, searchReturn: state?.searchReturn }}
      >
        <Expand />
        {t("issueDetail")}
      </Link>
    </Button>
  );
  const p = pending?.preview;
  return (
    <section ref={editor} className="review-editor">
      {standalone && (
        <header className="review-heading">
          <section className="review-actions">
            <Badge variant="secondary" data-priority={issue.priority}>
              {t(issue.priority)}
            </Badge>
            {t(issue.source)} · {t(issue.kind)}
          </section>
          <h2>{title(issue, t("unknownTitle"))}</h2>
          <small>
            {issue.workspaceName} · {t(issue.status)}{" "}
            {detail.obsoleteReason && t(detail.obsoleteReason)}
          </small>
        </header>
      )}
      {error && !pending && (error !== "invalid" || !editing) && (
        <Alert variant="soft-error">
          <CircleAlert />
          <AlertDescription>{t(error)}</AlertDescription>
        </Alert>
      )}
      {result && (
        <p role="status">
          <CheckCircle />
          {t(result.status)}{" "}
          {result.resultContextId && record(result.resultContextId, "new")}
        </p>
      )}

      {comparisonStatus !== "complete" && (
        <p className="urgent">{t(comparisonStatus)}</p>
      )}

      {!closed &&
        issue.source === "capture" &&
        requiresTargetConfirmation &&
        path && (
          <>
            <h3>{t("choose")}</h3>
            <TargetSearch workspace={path} onSelect={select} />
          </>
        )}
      {!closed &&
        !result &&
        issue.source === "capture" &&
        evidence.state === "available" &&
        evidence.candidates.length > 0 && (
          <Alert variant="soft-warning" role="status">
            <CircleAlert aria-hidden="true" />
            {detail.timeoutChange && (
              <AlertTitle>{detail.timeoutChange}</AlertTitle>
            )}
            <AlertDescription>{t("captureNotApplied")}</AlertDescription>
          </Alert>
        )}
      {choosing && (
        <header className="review-choice-heading">
          <h3>{t("pickRecord")}</h3>
          {detailLink}
          <p>{t(duplicate ? "duplicateHint" : "pickHint")}</p>
        </header>
      )}
      {!choosing && !targets.length && detailLink}
      <RadioGroup
        asChild
        value={target ?? ""}
        disabled={busy}
        onValueChange={select}
        aria-label={choosing ? t("pickRecord") : undefined}
      >
        <section
          className="review-compare"
          data-choosing={choosing}
          role={choosing ? "radiogroup" : "group"}
        >
          {targets.map((x) => (
            <article
              key={x.id}
              data-chosen={choosing && item?.id === x.id}
              data-option={choosing}
            >
              <header className="review-record-title">
                {choosing ? (
                  <Field
                    orientation="horizontal"
                    className="review-choice"
                    data-disabled={busy || !x.retrievalEligible}
                  >
                    <RadioGroupItem
                      className="border-current text-muted-foreground data-[state=checked]:text-primary"
                      id={id + "-target-" + x.id}
                      value={x.id}
                      disabled={busy || !x.retrievalEligible}
                    />
                    <FieldLabel htmlFor={id + "-target-" + x.id}>
                      <strong>{recordName(x)}</strong>
                    </FieldLabel>
                  </Field>
                ) : (
                  <h3>
                    {t("current")} · {t(x.kind)}
                  </h3>
                )}
                {record(x.id, "original")}
                {!choosing && x === targets[0] && detailLink}
              </header>
              <small>
                {choosing ? (
                  <>
                    {t(x.kind)} {x.title && x.key && <code> · {x.key}</code>}
                  </>
                ) : (
                  <>
                    <code>{x.key}</code>{" "}
                    {x.title !== issue.displayTitle && x.title}
                  </>
                )}
              </small>
              <p>
                <Difference
                  text={x.content}
                  other={
                    targets.length === 1 &&
                    evidence.candidates.length === 1 &&
                    evidence.candidates[0]?.kind !== "saved"
                      ? evidence.candidates[0]?.summary
                      : targets.length === 2
                        ? targets.find((y) => y.id !== x.id)?.content
                        : undefined
                  }
                />
              </p>
              <footer className="review-actions review-facts">
                <small>
                  {t("match")} ·{" "}
                  {t(
                    x.matchReason === "capture"
                      ? "verifiedTarget"
                      : x.matchReason,
                  )}
                </small>
                <small>
                  {validity(x)} ·{" "}
                  {t(x.retrievalEligible ? "available" : "ineligible")}
                </small>
              </footer>
              {choosing && (
                <small className="review-choice-state">
                  {target === x.id ? (
                    <>
                      <CheckCircle size={15} />
                      {t("chosenRecord")}
                    </>
                  ) : !x.retrievalEligible ? (
                    t("ineligible")
                  ) : duplicate && item ? (
                    t("notAffected")
                  ) : (
                    t("chooseRecord")
                  )}
                </small>
              )}
              {detail.obsoleteReason === "evidenceExpired" &&
                x.retrievalEligible && (
                  <Report id={x.id} workspace={path} independent />
                )}
            </article>
          ))}
          {evidence.candidates.map((x, i) => (
            <article key={i} className="review-evidence">
              {x.kind !== "saved" && (
                <>
                  <h3>
                    {evidence.candidates.length === 1
                      ? t("evidenceTitle")
                      : t("candidate") + " " + (i + 1)}
                  </h3>
                  {x.key !== item?.key && <small>{x.key}</small>}
                  <p>
                    <Difference text={x.summary} other={item?.content} />
                  </p>
                </>
              )}
              {x.fragments.length > 0 && x.kind === "saved" && (
                <small>{t("quote")}</small>
              )}
              {x.kind === "saved" && record(x.key, "original")}
              {x.fragments.map((s, j) => (
                <blockquote key={j}>
                  {x.kind !== "saved" && <>{t("quote")} · </>}
                  {s}
                </blockquote>
              ))}
              {i === 0 && evidence.expiresAt && (
                <small className="urgent review-expiry">
                  <Clock size={14} />
                  {t("expires")} ·{" "}
                  {new Date(evidence.expiresAt).toLocaleString()}
                </small>
              )}
            </article>
          ))}
        </section>
      </RadioGroup>
      {(detail.conflictOrigin || (issue.source === "capture" && !closed)) && (
        <small>
          {[
            detail.conflictOrigin && t(detail.conflictOrigin),
            issue.source === "capture" && !closed && t("skipped"),
          ]
            .filter(Boolean)
            .join(" · ")}
        </small>
      )}
      {evidence.state !== "available" && evidence.state !== "none" && (
        <small>
          {t(evidence.state)}
          {evidence.state === "unavailable" && (
            <Button variant="ghost" onClick={() => select(target)}>
              {t("retry")}
            </Button>
          )}
        </small>
      )}
      {!evidence.candidates.length && evidence.expiresAt && (
        <small className="urgent">
          {t("expires")} · {new Date(evidence.expiresAt).toLocaleString()}
        </small>
      )}
      {!closed && !result && (
        <>
          <Separator />
          {choosing && (
            <Field
              orientation="horizontal"
              data-disabled={selecting || !item || busy}
              className="review-verification"
              aria-busy={selecting}
            >
              <Checkbox
                id={id + "-verify"}
                disabled={selecting || !item || busy}
                checked={checked}
                onCheckedChange={(v) => {
                  invalidatePreview();
                  check(v === true);
                }}
              />
              <FieldLabel htmlFor={id + "-verify"}>
                {item
                  ? t("verifyRecord", { record: recordName(item) })
                  : t("verify")}
              </FieldLabel>
            </Field>
          )}
          {editing && (
            <Field
              className="review-decision"
              data-invalid={error === "invalid"}
            >
              <section className="review-actions review-mode">
                <FieldLabel htmlFor="review-content">
                  {t("decisionLabel")}
                </FieldLabel>
                <ToggleGroup
                  type="single"
                  variant="outline"
                  size="sm"
                  value={mode}
                  aria-label={t("decisionLabel")}
                  onValueChange={(v) => {
                    if (v !== "correct" && v !== "supplement") return;
                    invalidatePreview();
                    change(v);
                    agree(false);
                  }}
                >
                  {["correct", "supplement"].map((name) => (
                    <ToggleGroupItem key={name} value={name}>
                      {t(name)}
                    </ToggleGroupItem>
                  ))}
                </ToggleGroup>
                {mode === "supplement" && (
                  <label>
                    <Checkbox
                      checked={coexist}
                      onCheckedChange={(v) => {
                        invalidatePreview();
                        agree(v === true);
                      }}
                    />
                    {t("coexist")}
                  </label>
                )}
              </section>
              <Textarea
                id="review-content"
                aria-invalid={error === "invalid"}
                aria-label={t(mode)}
                value={text}
                onChange={(e) => {
                  invalidatePreview();
                  edit({ ...drafts, [mode]: e.target.value });
                }}
                maxLength={100000}
              />
              {error === "invalid" ? (
                <FieldError>{t(error)}</FieldError>
              ) : (
                unchanged &&
                option(mode)?.enabled && (
                  <small>
                    {t(mode === "correct" ? "editHint" : "identical")}
                  </small>
                )
              )}
            </Field>
          )}
          {/* Lock interactions during target verification without dimming every action. */}
          <footer
            className="review-actions review-footer"
            inert={selecting}
            aria-busy={selecting}
          >
            <section className="review-actions">
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy || !option("snooze")?.enabled}
                  >
                    <Clock data-icon="inline-start" />
                    {t("snooze")}
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="start">
                  <DropdownMenuGroup>
                    {[1, 7].map((days) => (
                      <DropdownMenuItem
                        key={days}
                        onSelect={() => void execute("snooze", undefined, days)}
                      >
                        {t(days === 1 ? "day" : "week")}
                      </DropdownMenuItem>
                    ))}
                  </DropdownMenuGroup>
                </DropdownMenuContent>
              </DropdownMenu>
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button
                    variant="ghost"
                    size="icon"
                    disabled={busy}
                    aria-label={t("otherActions")}
                  >
                    <Ellipsis />
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="start">
                  <DropdownMenuGroup>
                    {(duplicate ? ["dismiss"] : ["dismiss", "archive"]).map(
                      (name) => (
                        <DropdownMenuItem
                          key={name}
                          disabled={
                            !option(name)?.enabled ||
                            (name === "archive" &&
                              (!item ||
                                (requiresTargetConfirmation && !checked)))
                          }
                          onSelect={() => void execute(name)}
                        >
                          {t(name)}
                        </DropdownMenuItem>
                      ),
                    )}
                  </DropdownMenuGroup>
                </DropdownMenuContent>
              </DropdownMenu>
            </section>
            <section className="review-actions">
              {action("keep")}
              {duplicate && action("archive")}
              <Button
                size="sm"
                variant={
                  editing
                    ? "ghost"
                    : duplicate || option("adopt")?.enabled
                      ? "outline"
                      : "default"
                }
                disabled={
                  busy ||
                  (!editing &&
                    !option("correct")?.enabled &&
                    !option("supplement")?.enabled)
                }
                aria-expanded={editing}
                onClick={() => {
                  invalidatePreview();
                  setEditing(!editing);
                }}
              >
                <Pencil data-icon="inline-start" />
                {t(editing ? "hideEditor" : "correct")}
              </Button>
              {editing
                ? action(mode)
                : option("adopt")?.enabled && action("adopt")}
            </section>
          </footer>
        </>
      )}
      {history.length > 0 && (
        <section className="review-stack">
          <h3>{t("history")}</h3>
          {history.map((h) => (
            <p className="review-actions" key={h.version}>
              {new Date(h.actedAt).toLocaleString()} · {t(h.action)}{" "}
              {h.targetId && record(h.targetId, "previous")}{" "}
              {h.resultContextId && record(h.resultContextId, "new")}
            </p>
          ))}
        </section>
      )}
      {(closed || result) && next && (
        <Button asChild>
          <Link state={{ ...state, queue }} to={reviewIssuePath(next)}>
            {t("next")}
          </Link>
        </Button>
      )}
      {pending && p && (
        <AlertDialog
          open
          onOpenChange={(open) => {
            if (!open && !busy) confirm(undefined);
          }}
        >
          <AlertDialogContent className="review-confirm">
            <AlertDialogTitle>
              {t(
                pending.command.action === "correct"
                  ? "confirm"
                  : pending.command.action,
              )}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {issue.workspaceName} ·{" "}
              {pending.command.targetId && item ? (
                <>
                  {recordName(item)}{" "}
                  {item.title && item.key && <code> · {item.key}</code>} ·{" "}
                  {t(item.kind)} {validity(item)}
                </>
              ) : (
                t(duplicate ? "allRecords" : "title")
              )}
            </AlertDialogDescription>
            {p.before && (
              <p>
                {p.retrievalImpact === "add" ? t("current") : t("before")}　
                {p.retrievalImpact === "add" ? p.before : <del>{p.before}</del>}
              </p>
            )}
            {p.after && (
              <p>
                {p.retrievalImpact === "add" ? t("supplement") : t("after")}　
                <Difference
                  text={p.after}
                  other={p.retrievalImpact === "add" ? null : p.before}
                />
              </p>
            )}
            {p.retained.length > 0 && (
              <small>
                {t("retained")} ·{" "}
                {targets
                  .filter((x) => p.retained.includes(x.id))
                  .map((x) => x.title || x.key || x.content.slice(0, 40))
                  .join(" / ")}
              </small>
            )}
            <strong>{t("impact")}</strong>
            <p>
              {t(
                p.retrievalImpact === "none" ? "unchanged" : p.retrievalImpact,
              )}
            </p>
            {pending.command.action === "correct" &&
              issue.source === "capture" && <p>{t("manual")}</p>}
            {p.remindAt && <p>{new Date(p.remindAt).toLocaleString()}</p>}
            {error && <p role="alert">{t(error)}</p>}
            <AlertDialogFooter>
              <AlertDialogCancel disabled={busy}>
                {common("cancel")}
              </AlertDialogCancel>
              <Button
                disabled={busy}
                variant={
                  pending.command.action === "archive"
                    ? "destructive"
                    : "default"
                }
                onClick={() => execute(pending.command.action, pending)}
              >
                {t(
                  error === "retrySubmit"
                    ? "retry"
                    : pending.command.action === "archive"
                      ? "confirmArchive"
                      : pending.command.action === "correct"
                        ? "confirm"
                        : "confirmOther",
                )}
              </Button>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      )}
    </section>
  );
}

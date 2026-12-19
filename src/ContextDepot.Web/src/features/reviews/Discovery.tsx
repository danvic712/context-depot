import { useState, useEffect, useRef } from "react";
import { Link, useNavigate } from "react-router";
import { contextReviewsPath, reviewIssuePath } from "./review-filters";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@/components/ui/collapsible";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import {
  Flag,
  ScanSearch,
  ChevronRight,
  Link2,
  Check,
  CircleAlert,
  Scan as ScopeIcon,
  FileQuestion,
  History,
  FolderInput,
  Languages,
  X,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { FieldSet, FieldLegend } from "@/components/ui/field";
import {
  Item,
  ItemContent,
  ItemTitle,
  ItemActions,
} from "@/components/ui/item";
import { AppSelect } from "@/components/ui/AppSelect";
import { Spinner } from "@/components/ui/spinner";
import { Input } from "@/components/ui/input";
import {
  Dialog,
  DialogContent,
  DialogClose,
  DialogHeader,
  DialogFooter,
  DialogDescription,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import {
  searchKnowledge,
  type SearchHit,
  type SearchWorkspace,
} from "@/features/knowledge/search-api";
import { failure, reports, reviews, useReviewText } from "./api";
import { useReviewSummary } from "./summary-context";

/** Only structured records in the selected workspace can be targets. */
export function TargetSearch({
  workspace,
  exclude,
  onSelect,
}: {
  workspace: string;
  exclude?: string;
  onSelect: (id: string, title: string) => void;
}) {
  const t = useReviewText();
  const [query, set] = useState("");
  const [hits, show] = useState<SearchHit[]>();
  const [error, fail] = useState(false);
  useEffect(() => {
    const c = new AbortController();

    if (!query.trim()) return;
    const timer = setTimeout(
      () =>
        searchKnowledge(query.trim(), workspace, c.signal)
          .then((x) => {
            if (!c.signal.aborted)
              show(
                x.items.filter(
                  (i) =>
                    i.type === "context" &&
                    i.workspace === workspace &&
                    i.id !== exclude,
                ),
              );
          })
          .catch(() => {
            if (!c.signal.aborted) fail(true);
          }),
      300,
    );
    return () => {
      clearTimeout(timer);
      c.abort();
    };
  }, [query, workspace, exclude]);
  return (
    <section className="review-stack">
      <Input
        aria-label={t("lookup")}
        placeholder={t("lookup")}
        value={query}
        onChange={(e) => {
          show(undefined);
          fail(false);
          set(e.target.value);
        }}
      />
      {error && <small role="alert">{t("failure")}</small>}
      {hits?.length === 0 && <small>{t("noneFound")}</small>}
      {hits?.map((h) => (
        <Button
          key={h.id}
          variant="outline"
          onClick={() => {
            onSelect(h.id, h.title);
            show(undefined);
            set("");
          }}
        >
          {h.title}
        </Button>
      ))}
    </section>
  );
}

const reportIcons = [
  CircleAlert,
  ScopeIcon,
  FileQuestion,
  History,
  FolderInput,
  Languages,
];

/** Report a knowledge issue without changing the saved record. */
export function Report({
  recordTitle,
  id,
  workspace,
  searchReturn,
  relatedCount,
  independent = false,
}: {
  id: string;
  workspace?: string;
  searchReturn?: string;
  relatedCount?: number;
  recordTitle?: string;
  independent?: boolean;
}) {
  const t = useReviewText();
  const [open, toggle] = useState(false),
    [kind, choose] = useState(reports[0]),
    [related, select] = useState<{ id: string; title: string }>();
  const [busy, set] = useState(false),
    [error, fail] = useState(""),
    [ownCount, total] = useState(0);
  const count = relatedCount ?? ownCount;
  const navigate = useNavigate();
  const { refresh } = useReviewSummary();
  useEffect(() => {
    if (searchReturn) return;
    const c = new AbortController();
    reviews
      .summary(c.signal, id)
      .then((x) => {
        if (!c.signal.aborted) total(x.openCount);
      })
      .catch(() => {});
    return () => c.abort();
  }, [id, searchReturn]);
  async function submit() {
    set(true);
    fail("");
    try {
      const r = await reviews.report(id, kind, related?.id);
      refresh();
      toggle(false);
      navigate(reviewIssuePath(r.id), { state: { searchReturn } });
    } catch (e) {
      fail(failure(e));
    } finally {
      set(false);
    }
  }
  return (
    <Dialog
      open={open}
      onOpenChange={(value) => {
        if (busy) return;
        toggle(value);
        if (!value) {
          choose(reports[0]);
          fail("");
          select(undefined);
        }
      }}
    >
      <DialogTrigger asChild>
        <Button
          variant="outline"
          size={independent ? "sm" : "icon"}
          aria-label={t("flag")}
          title={t("flag")}
        >
          <Flag />
          {independent && t("independent")}
        </Button>
      </DialogTrigger>
      <DialogContent
        className="report-dialog"
        closeLabel={t("close")}
        closeDisabled={busy}
      >
        <DialogHeader>
          <DialogTitle>
            <Flag size={19} />
            {t("flag")}
          </DialogTitle>
          <DialogDescription>{t("reportHint")}</DialogDescription>
        </DialogHeader>
        <Item variant="muted" size="sm" className="report-record">
          <ItemContent className="min-w-0 basis-40">
            <ItemTitle className="line-clamp-2 break-words">
              {recordTitle || workspace}
            </ItemTitle>
          </ItemContent>
          {count > 0 && (
            <ItemActions>
              <Button variant="ghost" asChild>
                <Link to={contextReviewsPath(id)} state={{ searchReturn }}>
                  {t("related")} ({count})<ChevronRight />
                </Link>
              </Button>
            </ItemActions>
          )}
        </Item>
        <FieldSet disabled={busy} className="min-w-0">
          <FieldLegend variant="label">{t("reportType")}</FieldLegend>
          <ToggleGroup
            type="single"
            variant="outline"
            spacing={2}
            value={kind}
            onValueChange={(v) => {
              if (v) choose(v);
            }}
            aria-label={t("reportType")}
          >
            {reports.map((value, index) => {
              const Icon = reportIcons[index]!;
              return (
                <ToggleGroupItem key={value} value={value}>
                  <Icon />
                  {t(value)}
                  {kind === value && <Check className="report-check" />}
                </ToggleGroupItem>
              );
            })}
          </ToggleGroup>
        </FieldSet>
        {workspace && (
          <Collapsible className="report-compare">
            <CollapsibleTrigger asChild>
              <Button disabled={busy} variant="ghost">
                <Link2 />
                {t("relatedRecord")}
                <ChevronRight />
              </Button>
            </CollapsibleTrigger>
            <CollapsibleContent>
              {related ? (
                <Button
                  disabled={busy}
                  variant="outline"
                  onClick={() => select(undefined)}
                >
                  <span>{related.title}</span>
                  <X />
                </Button>
              ) : (
                <TargetSearch
                  workspace={workspace}
                  exclude={id}
                  onSelect={(id, title) => select({ id, title })}
                />
              )}
            </CollapsibleContent>
          </Collapsible>
        )}
        {error && <small role="alert">{t(error)}</small>}
        <DialogFooter className="report-footer">
          <DialogClose asChild>
            <Button disabled={busy} variant="outline">
              {t("cancelReport")}
            </Button>
          </DialogClose>
          <Button disabled={busy} onClick={submit}>
            {busy ? <Spinner /> : <Flag />}
            {t("submitReport")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

/** Each scan cursor advances only after a completed batch. Closing prevents another request. */
export function Scan({
  spaceState,
  spaces,
  initial,
  onRefresh,
}: {
  spaceState: "loading" | "ready" | "failed";
  spaces: SearchWorkspace[];
  initial?: string;
  onRefresh: () => void;
}) {
  const t = useReviewText();
  const [space, choose] = useState(initial ?? ""),
    [busy, set] = useState(false),
    [done, finish] = useState(false),
    [error, fail] = useState("");
  const [progress, update] = useState({ n: 0, count: 0, limited: false });
  const [started, markStarted] = useState(false);
  const selected = spaces.some((s) => s.id === space) ? space : "";
  const stop = useRef(false),
    cursor = useRef<string | null>(null);
  useEffect(
    () => () => {
      stop.current = true;
    },
    [],
  );
  function reset() {
    markStarted(false);
    cursor.current = null;
    update({ n: 0, count: 0, limited: false });
    finish(false);
    fail("");
  }
  async function scan() {
    markStarted(true);
    stop.current = false;
    set(true);
    fail("");
    try {
      do {
        const r = await reviews.scan(space, cursor.current);
        cursor.current = r.nextCursor ?? null;
        update((x) => ({
          n: x.n + r.examined,
          count: x.count + r.created,
          limited: x.limited || r.truncated,
        }));
      } while (cursor.current && !stop.current);
      finish(!cursor.current);
    } catch (e) {
      const code = failure(e);
      if (code === "conflictError") reset();
      fail(code);
    } finally {
      set(false);
      onRefresh();
    }
  }
  return (
    <Dialog
      onOpenChange={(open) => {
        if (!open) stop.current = true;
        else if (!busy) {
          reset();
          choose(initial ?? "");
        }
      }}
    >
      <DialogTrigger asChild>
        <Button variant="outline">
          <ScanSearch />
          {t("scan")}
        </Button>
      </DialogTrigger>
      <DialogContent className="review-scan" closeLabel={t("close")}>
        <DialogHeader>
          <DialogTitle>
            <ScanSearch size={21} />
            {t("scan")}
          </DialogTitle>
          <DialogDescription>{t("checkHint")}</DialogDescription>
        </DialogHeader>
        <section className="review-field">
          <label htmlFor="review-workspace">{t("workspaceLabel")}</label>
          {spaceState === "failed" ? (
            <p role="alert">
              {t("failure")}{" "}
              <Button variant="outline" onClick={onRefresh}>
                {t("retry")}
              </Button>
            </p>
          ) : (
            <AppSelect
              id="review-workspace"
              contentPosition="popper"
              disabled={busy || !spaces.length}
              label={t("workspaceLabel")}
              placeholder={t(
                spaceState === "loading"
                  ? "loadingSpaces"
                  : spaces.length
                    ? "chooseSpace"
                    : "noSpaces",
              )}
              value={selected}
              onChange={(v) => {
                choose(v);
                reset();
              }}
              options={spaces.map((x) => ({
                value: x.id,
                label: x.name === x.path ? x.name : x.name + " · " + x.path,
              }))}
            />
          )}
        </section>
        {started && (
          <p role="status" aria-atomic="true">
            {busy && <Spinner aria-hidden="true" />}
            <span>
              {busy && progress.n === 0
                ? t("checking")
                : t("checked", { n: progress.n, count: progress.count })}{" "}
              {done ? t("done") : !busy && !error && t("stopped")}
            </span>
          </p>
        )}
        {progress.limited && <small>{t("limited")}</small>}
        {error && <small role="alert">{t(error)}</small>}
        <DialogFooter>
          <DialogClose asChild>
            <Button variant="outline">{t("close")}</Button>
          </DialogClose>
          {!done && (
            <Button
              disabled={!busy && !selected}
              onClick={() => (busy ? (stop.current = true) : void scan())}
            >
              {t(busy ? "stop" : error ? "retry" : "startScan")}
            </Button>
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

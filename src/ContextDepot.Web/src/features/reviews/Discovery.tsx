import { useState, useEffect, useRef } from "react";
import { Link, useNavigate } from "react-router";
import { Flag, ScanSearch } from "lucide-react";
import { Button } from "@/components/ui/button";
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
  onSelect: (id: string) => void;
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
            onSelect(h.id);
            set("");
          }}
        >
          {h.title}
        </Button>
      ))}
    </section>
  );
}

export function Report({
  id,
  workspace,
  independent = false,
}: {
  id: string;
  workspace?: string;
  independent?: boolean;
}) {
  const t = useReviewText();
  const [open, toggle] = useState(false),
    [kind, choose] = useState(reports[0]),
    [related, select] = useState<string>();
  const [busy, set] = useState(false),
    [error, fail] = useState(""),
    [count, total] = useState(0);
  const navigate = useNavigate();
  const { refresh } = useReviewSummary();
  useEffect(() => {
    const c = new AbortController();
    reviews
      .summary(c.signal, id)
      .then((x) => {
        if (!c.signal.aborted) total(x.openCount);
      })
      .catch(() => {});
    return () => c.abort();
  }, [id]);
  async function submit() {
    set(true);
    fail("");
    try {
      const r = await reviews.report(id, kind, related);
      refresh();
      toggle(false);
      navigate("/reviews/" + r.id);
    } catch (e) {
      fail(failure(e));
    } finally {
      set(false);
    }
  }
  return (
    <Dialog open={open} onOpenChange={toggle}>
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
      <DialogContent>
        <DialogTitle>{t("flag")}</DialogTitle>
        <DialogDescription>{t("choose")}</DialogDescription>
        {count > 0 && (
          <Link to={"/reviews?contextId=" + id}>
            {t("related")} ({count})
          </Link>
        )}
        <AppSelect
          label={t("kind")}
          options={reports.map((value) => ({ value, label: t(value) }))}
          value={kind}
          onChange={choose}
        />
        {workspace && (
          <details>
            <summary>{t("relatedRecord")}</summary>
            <TargetSearch
              workspace={workspace}
              exclude={id}
              onSelect={select}
            />
            {related && (
              <Button variant="ghost" onClick={() => select(undefined)}>
                {related} ×
              </Button>
            )}
          </details>
        )}
        {error && <small role="alert">{t(error)}</small>}
        <Button disabled={busy} onClick={submit}>
          {t("flag")}
        </Button>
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

import { useId, useState, type FormEvent } from "react";
import { SearchIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { AppSelect } from "@/components/ui/AppSelect";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useActivityKeyFilter } from "./use-activity-key-filter";
import { ActivityDateFilter } from "./ActivityDateFilter";
import { ActivityToolSelect } from "./ActivityToolSelect";
import {
  normalizeAgentSource,
  outcomes,
  validActivityDates,
  type ActivityDates,
  type CallFilters,
} from "./activity-query";

const allOption = ":all:";

/** Draft edits stay local until one submission validates and commits the entire query. */
export function ActivityFilters({
  dates,
  filters,
  tools,
  today,
  queryKey,
  onSearch,
  onClear,
}: {
  dates: ActivityDates;
  filters: CallFilters;
  tools: string[];
  today: string;
  queryKey: string;
  onSearch(dates: ActivityDates, filters: CallFilters): void;
  onClear(): void;
}) {
  const { t } = useTranslation("activity");
  const id = useId();
  const [draft, setDraft] = useState({ dates, filters });
  const [seenQuery, setSeenQuery] = useState(queryKey);
  const [attempted, setAttempted] = useState(false);
  if (seenQuery !== queryKey) {
    setSeenQuery(queryKey);
    setDraft({ dates, filters });
    setAttempted(false);
  }

  const { accessKeyId, agentSource, toolName, outcome } = draft.filters;
  const keyFilter = useActivityKeyFilter(accessKeyId, (value) =>
    changeFilters({ accessKeyId: value }),
  );

  const datesValid = validActivityDates(draft.dates, today);
  const source = normalizeAgentSource(agentSource ?? "");
  const sourceValid = !agentSource?.trim() || Boolean(source);
  const dateError = !datesValid ? `${id}-dates-error` : undefined;
  const sourceError =
    attempted && !sourceValid ? `${id}-source-error` : undefined;
  const canClear =
    Object.values(draft.filters).some(Boolean) ||
    Object.values(filters).some(Boolean);

  function changeFilters(changes: Partial<CallFilters>) {
    setDraft((current) => ({
      ...current,
      filters: { ...current.filters, ...changes },
    }));
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!datesValid || !sourceValid) {
      setAttempted(true);
      return;
    }
    setAttempted(false);
    changeFilters({ agentSource: source });
    onSearch(draft.dates, { ...draft.filters, agentSource: source });
  }

  return (
    <form
      noValidate
      onSubmit={submit}
      className="activity-query"
      aria-label={t("calls.filters")}
    >
      <section className="activity-filter-row">
        <ActivityDateFilter
          dates={draft.dates}
          today={today}
          errorId={dateError}
          onChange={(next) =>
            setDraft((current) => ({ ...current, dates: next }))
          }
        />
        <ActivityToolSelect
          tools={tools}
          value={toolName}
          onChange={(value) => changeFilters({ toolName: value })}
        />
        <AppSelect
          contentPosition="popper"
          contentAlign="start"
          label={t("calls.outcome")}
          value={outcome ?? allOption}
          className="activity-filter-control"
          options={[
            { value: allOption, label: t("calls.allOutcomes") },
            ...outcomes.map((value) => ({
              value,
              label: t(`calls.outcomes.${value}`),
            })),
          ]}
          onChange={(value) =>
            changeFilters({
              outcome: outcomes.find((entry) => entry === value),
            })
          }
        />
        <Input
          type="text"
          value={agentSource ?? ""}
          onChange={(event) =>
            changeFilters({ agentSource: event.target.value })
          }
          aria-label={t("calls.agentSource")}
          aria-invalid={Boolean(sourceError) || undefined}
          aria-describedby={`${id}-source-hint${sourceError ? ` ${sourceError}` : ""}`}
          placeholder={t("calls.sourcePlaceholder")}
          title={t("calls.sourceHint")}
          autoCapitalize="none"
          autoCorrect="off"
          spellCheck={false}
          className="activity-source-filter"
        />
        <span id={`${id}-source-hint`} hidden>
          {t("calls.sourceHint")}
        </span>
        {keyFilter.control}
        <Button
          id={`${id}-search`}
          className="activity-call-submit"
          type="submit"
          size="sm"
        >
          <SearchIcon aria-hidden="true" />
          {t("calls.search")}
        </Button>
        {canClear && (
          <Button
            type="button"
            size="sm"
            variant="ghost"
            onClick={() => {
              document.getElementById(`${id}-search`)?.focus();
              setDraft({ dates, filters: {} });
              setAttempted(false);
              onClear();
            }}
          >
            {t("calls.clearFilters")}
          </Button>
        )}
      </section>
      {dateError && (
        <p role="alert" id={dateError} className="activity-field-error">
          {t(
            draft.dates.fromDay >= draft.dates.toDay
              ? "dates.reversed"
              : "dates.invalid",
          )}
        </p>
      )}
      {sourceError && (
        <p role="alert" id={sourceError} className="activity-field-error">
          {t("calls.invalidSource")}
        </p>
      )}
      {keyFilter.error}
    </form>
  );
}

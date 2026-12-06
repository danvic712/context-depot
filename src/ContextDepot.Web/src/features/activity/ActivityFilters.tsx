import { useId, useState, type FormEvent } from "react";
import { SearchIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { AppSelect } from "@/components/ui/AppSelect";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useRequestResource } from "@/hooks/use-request-resource";
import { getAccessKeys } from "@/features/settings/settings-api";
import { ActivityDateFilter } from "./ActivityDateFilter";
import {
  isCalendarDay,
  normalizeAgentSource,
  outcomes,
  shiftCalendarDay,
  validActivityDates,
  type ActivityDates,
  type CallFilters,
} from "./activity-query";

const allOption = ":all:";

async function loadKeyOptions(signal: AbortSignal) {
  const { items } = await getAccessKeys(signal);
  return items.map(({ id, name }) => ({ value: id, label: name }));
}

function createDraft(dates: ActivityDates, filters: CallFilters) {
  return {
    dates: { ...dates, toDay: shiftCalendarDay(dates.toDay, -1) },
    filters,
  };
}

/** Draft edits stay local until one submission validates and commits the entire query. */
export function ActivityFilters({
  dates,
  filters,
  tools,
  today,
  queryKey,
  onSearch,
}: {
  dates: ActivityDates;
  filters: CallFilters;
  tools: string[];
  today: string;
  queryKey: string;
  onSearch(dates: ActivityDates, filters: CallFilters): void;
}) {
  const { t } = useTranslation("activity");
  const { t: common } = useTranslation();
  const id = useId();
  const [draft, setDraft] = useState(() => createDraft(dates, filters));
  const [seenQuery, setSeenQuery] = useState(queryKey);
  const [attempted, setAttempted] = useState(false);
  if (seenQuery !== queryKey) {
    setSeenQuery(queryKey);
    setDraft(createDraft(dates, filters));
    setAttempted(false);
  }

  const [keyAttempt, setKeyAttempt] = useState(0);
  const keys = useRequestResource(
    "activity-access-keys",
    keyAttempt,
    loadKeyOptions,
  );
  const { accessKeyId, agentSource, toolName, outcome } = draft.filters;
  const keyOptions = [
    { value: allOption, label: t("calls.allKeys") },
    ...(keys.data ?? []),
  ];
  const selectedKey = keyOptions.find(
    ({ value }) => value.toLowerCase() === accessKeyId?.toLowerCase(),
  );
  if (accessKeyId && !selectedKey) {
    keyOptions.push({
      value: accessKeyId,
      label: keys.pending ? t("calls.selectedKey") : t("calls.historicalKey"),
    });
  }

  const nextDates = {
    fromDay: draft.dates.fromDay,
    toDay: isCalendarDay(draft.dates.toDay)
      ? shiftCalendarDay(draft.dates.toDay, 1)
      : "",
  };
  const datesValid = validActivityDates(nextDates, today);
  const source = normalizeAgentSource(agentSource ?? "");
  const sourceValid = !agentSource?.trim() || Boolean(source);
  const dateError = attempted && !datesValid ? `${id}-dates-error` : undefined;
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
    onSearch(nextDates, { ...draft.filters, agentSource: source });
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
        <AppSelect
          contentPosition="popper"
          label={t("calls.tool")}
          value={toolName ?? allOption}
          className="activity-filter-control sm:max-w-40"
          options={[
            { value: allOption, label: t("calls.allTools") },
            ...tools.map((tool) => ({ value: tool, label: tool })),
          ]}
          onChange={(value) =>
            changeFilters({ toolName: value === allOption ? undefined : value })
          }
        />
        <AppSelect
          contentPosition="popper"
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
        <AppSelect
          contentPosition="popper"
          label={t("calls.accessKey")}
          value={selectedKey?.value ?? accessKeyId ?? allOption}
          className="activity-filter-control sm:max-w-40"
          options={keyOptions}
          onChange={(value) =>
            changeFilters({
              accessKeyId: value === allOption ? undefined : value,
            })
          }
        />
        <Button id={`${id}-search`} type="submit" size="sm">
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
              setDraft(createDraft(dates, {}));
              setAttempted(false);
              onSearch(dates, {});
            }}
          >
            {t("calls.clearFilters")}
          </Button>
        )}
      </section>
      {dateError && (
        <p role="alert" id={dateError} className="activity-field-error">
          {t("dates.invalid")}
        </p>
      )}
      {sourceError && (
        <p role="alert" id={sourceError} className="activity-field-error">
          {t("calls.invalidSource")}
        </p>
      )}
      {keys.error && (
        <span className="activity-key-error" role="status">
          {t("calls.keysError")}
          <Button
            type="button"
            variant="link"
            onClick={() => setKeyAttempt((attempt) => attempt + 1)}
          >
            {common("retry")}
          </Button>
        </span>
      )}
    </form>
  );
}

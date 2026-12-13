import { useState, type ReactNode } from "react";
import { Search, X } from "lucide-react";
import { useNavigate, useSearchParams } from "react-router";
import { FilterPopover } from "@/components/content/FilterPopover";
import { Button } from "@/components/ui/button";
import { AppSelect } from "@/components/ui/AppSelect";
import { Field, FieldLabel } from "@/components/ui/field";
import {
  InputGroup,
  InputGroupAddon,
  InputGroupInput,
  InputGroupButton,
} from "@/components/ui/input-group";
import type { SearchWorkspace } from "@/features/knowledge/search-api";
import { kinds, useReviewText } from "./api";
import {
  extraFilters,
  extraKeys,
  reviewSearchPath,
  type ExtraFilter,
} from "./review-filters";

/** Submit keywords explicitly, apply common selections immediately and group advanced choices. */
export function ReviewFilters({
  spaces,
  status,
  clear,
}: {
  spaces: SearchWorkspace[];
  status: string;
  clear: ReactNode;
}) {
  const t = useReviewText();
  const closed = status === "closed";
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const [q, setQ] = useState(params.get("q") ?? "");
  const [open, setOpen] = useState(false);
  const current = Object.fromEntries(
    extraKeys.map((key) => [key, params.get(key) || "all"]),
  );
  const [draft, setDraft] = useState(current);
  const active = extraKeys.filter((key) => params.has(key));
  function apply(changes: Record<string, string> = {}) {
    setOpen(false);
    void navigate(reviewSearchPath(params, { q, ...changes }));
  }
  function select(key: string, label: string, values: string[]) {
    const value = params.get(key);
    return (
      <AppSelect
        label={t(label)}
        value={value && value !== "closed" ? value : "all"}
        onChange={(v) =>
          apply({ [key]: key === "status" && v === "all" ? "closed" : v })
        }
        options={[
          { value: "all", label: t(label) },
          ...values.map((value) => ({ value, label: t(value) })),
        ]}
      />
    );
  }
  function optionLabel(key: ExtraFilter, value: string) {
    const options: Record<string, string> = extraFilters[key].options;
    return t(
      Object.hasOwn(options, value) ? options[value]! : extraFilters[key].label,
    );
  }
  const workspace = params.get("workspaceId");
  return (
    <section className="review-filters">
      <form
        role="search"
        className="review-search"
        onSubmit={(event) => {
          event.preventDefault();
          apply();
        }}
      >
        <InputGroup>
          <InputGroupInput
            value={q}
            maxLength={120}
            aria-label={t("keyword")}
            placeholder={t("keyword")}
            onChange={(event) => setQ(event.target.value)}
          />
          <InputGroupAddon>
            <Search />
          </InputGroupAddon>
          {q && (
            <InputGroupAddon align="inline-end">
              <InputGroupButton
                type="button"
                size="icon-xs"
                aria-label={t("clearKeyword")}
                onClick={() => {
                  setQ("");
                  if (params.has("q")) apply({ q: "" });
                }}
              >
                <X />
              </InputGroupButton>
            </InputGroupAddon>
          )}
        </InputGroup>
        <Button type="submit">{t("search")}</Button>
      </form>
      <AppSelect
        label={t("filterStatus")}
        value={status}
        onChange={(status) => apply({ status })}
        options={["open", "snoozed", "closed"].map((value) => ({
          value,
          label: t(value),
        }))}
      />
      <AppSelect
        label={t("space")}
        value={workspace || "all"}
        onChange={(workspaceId) => apply({ workspaceId })}
        options={[
          { value: "all", label: t("space") },
          ...(workspace && !spaces.some((x) => x.id === workspace)
            ? [{ value: workspace, label: t("selectedSpace") }]
            : []),
          ...spaces.map((x) => ({ value: x.id, label: x.name })),
        ]}
      />
      {select("kind", "kind", kinds)}
      {select("source", "allSources", ["report", "scan", "capture"])}
      {select("priority", "priority", ["high", "normal"])}
      {closed &&
        select("status", "result", ["resolved", "dismissed", "obsolete"])}
      <FilterPopover
        label={t("moreFilters")}
        count={active.length}
        open={open}
        onOpenChange={(v) => {
          if (v) setDraft(current);
          setOpen(v);
        }}
        onApply={() => apply(draft)}
        actions={
          <>
            <Button
              type="button"
              variant="outline"
              onClick={() =>
                setDraft(
                  Object.fromEntries(extraKeys.map((key) => [key, "all"])),
                )
              }
            >
              {t("reset")}
            </Button>
            <Button type="submit">{t("apply")}</Button>
          </>
        }
      >
        {extraKeys.map((key) => (
          <Field
            key={key}
            className={key === "targets" ? "col-span-full" : undefined}
          >
            <FieldLabel htmlFor={"review-" + key}>
              {t(extraFilters[key].label)}
            </FieldLabel>
            <AppSelect
              id={"review-" + key}
              label={t(extraFilters[key].label)}
              value={draft[key] ?? "all"}
              onChange={(value) => setDraft({ ...draft, [key]: value })}
              options={[
                { value: "all", label: t("any") },
                ...Object.keys(extraFilters[key].options)
                  .filter((v) => closed || v !== "expired")
                  .map((value) => ({
                    value,
                    label: optionLabel(key, value),
                  })),
              ]}
            />
          </Field>
        ))}
      </FilterPopover>
      {(active.length > 0 || params.has("contextId") || clear) && (
        <section className="review-actions review-applied">
          {params.has("contextId") && (
            <Button
              variant="secondary"
              size="sm"
              onClick={() => apply({ contextId: "" })}
            >
              {t("linkedOnly")}
              <X data-icon="inline-end" />
            </Button>
          )}
          {active.map((key) => (
            <Button
              key={key}
              variant="secondary"
              size="sm"
              onClick={() => apply({ [key]: "" })}
            >
              {optionLabel(key, params.get(key)!)}
              <X data-icon="inline-end" />
            </Button>
          ))}
          {clear}
        </section>
      )}
    </section>
  );
}

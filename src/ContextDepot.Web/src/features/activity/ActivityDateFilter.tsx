import { useState } from "react";
import { CalendarDaysIcon, ChevronDownIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { enUS, zhCN } from "react-day-picker/locale";
import { Button } from "@/components/ui/button";
import { Calendar } from "@/components/ui/calendar";
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover";
import type { ActivityDates } from "./activity-query";

/** Choose inclusive local calendar days in a single range picker. */
export function ActivityDateFilter({
  dates,
  today,
  errorId,
  onChange,
}: {
  dates: ActivityDates;
  today: string;
  errorId?: string;
  onChange(dates: ActivityDates): void;
}) {
  const { t, i18n } = useTranslation("activity", { keyPrefix: "dates" });
  const language = i18n.resolvedLanguage ?? i18n.language;
  const [open, setOpen] = useState(false);
  const [pendingStart, setPendingStart] = useState<Date>();
  // UTC is only the picker's representation of date-only values; these are not instants.
  const from = new Date(dates.fromDay);
  const to = new Date(dates.toDay);
  const todayDate = new Date(today);
  const thisYear = todayDate.getUTCFullYear();
  const formatter = new Intl.DateTimeFormat(language, {
    timeZone: "UTC",
    month: "short",
    day: "numeric",
    ...(from.getUTCFullYear() !== thisYear || to.getUTCFullYear() !== thisYear
      ? { year: "numeric" }
      : {}),
  });
  const displayRange = formatter.formatRange(from, to);

  function changeOpen(next: boolean) {
    setOpen(next);
    if (!next) setPendingStart(undefined);
  }

  return (
    <Popover open={open} onOpenChange={changeOpen}>
      <PopoverTrigger asChild>
        <Button
          type="button"
          variant="outline"
          className="activity-date-trigger"
          aria-label={`${t("label")}: ${displayRange}`}
          aria-invalid={Boolean(errorId) || undefined}
          aria-describedby={errorId}
        >
          <CalendarDaysIcon aria-hidden="true" />
          {displayRange}
          <ChevronDownIcon
            aria-hidden="true"
            className="text-muted-foreground"
          />
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="start"
        collisionPadding={8}
        className="w-auto max-w-[calc(100vw-1rem)] p-0"
        aria-label={t("label")}
        onOpenAutoFocus={(event) => event.preventDefault()}
      >
        <Calendar
          mode="range"
          required
          resetOnSelect
          autoFocus
          timeZone="UTC"
          locale={language.toLowerCase().startsWith("zh") ? zhCN : enUS}
          today={todayDate}
          selected={
            pendingStart ? { from: pendingStart, to: undefined } : { from, to }
          }
          defaultMonth={from}
          endMonth={todayDate}
          disabled={{ after: todayDate }}
          footer={t(pendingStart ? "chooseEnd" : "chooseRange")}
          classNames={{ footer: "border-t pt-2 text-xs text-muted-foreground" }}
          onSelect={(range) => {
            if (!range.from || !range.to) {
              setPendingStart(range.from);
              return;
            }
            onChange({
              fromDay: range.from.toISOString().slice(0, 10),
              toDay: range.to.toISOString().slice(0, 10),
            });
            changeOpen(false);
          }}
        />
      </PopoverContent>
    </Popover>
  );
}

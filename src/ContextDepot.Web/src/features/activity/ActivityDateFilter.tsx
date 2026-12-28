import { useState } from "react";
import { CalendarDaysIcon } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Calendar } from "@/components/ui/calendar";
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from "@/components/ui/popover";
import {
  calendarDay,
  calendarDayValue,
  calendarLocale,
} from "@/lib/calendar-day";
import {
  editActivityDate,
  shiftCalendarDay,
  type ActivityDates,
} from "./activity-query";

/** Both filters edit the API interval. Only the displayed end date is inclusive. */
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
  const [open, setOpen] = useState<keyof ActivityDates>();
  const language = i18n.resolvedLanguage ?? i18n.language;
  const locale = calendarLocale(language);
  const format = new Intl.DateTimeFormat(language, {
    dateStyle: "medium",
    timeZone: "UTC",
  });
  const todayDate = calendarDay(today);

  return (["fromDay", "toDay"] as const).map((field) => {
    const start = field === "fromDay";
    const label = t(start ? "start" : "end");
    const value = start ? dates.fromDay : shiftCalendarDay(dates.toDay, -1);
    const selected = calendarDay(value);
    const display = format.format(selected);
    return (
      <Popover
        key={field}
        open={open === field}
        onOpenChange={(next) => setOpen(next ? field : undefined)}
      >
        <PopoverTrigger asChild>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="activity-date-trigger"
            aria-label={`${label}: ${display}`}
            aria-invalid={Boolean(errorId) || undefined}
            aria-describedby={errorId}
          >
            <CalendarDaysIcon data-icon="inline-start" aria-hidden="true" />
            <span className="text-muted-foreground">
              {t(start ? "from" : "to")}
            </span>
            <time dateTime={value}>{display}</time>
          </Button>
        </PopoverTrigger>
        <PopoverContent
          align="start"
          collisionPadding={8}
          className="w-auto max-w-[calc(100vw-1rem)] max-h-(--radix-popover-content-available-height) overflow-y-auto p-0"
          aria-label={label}
          onOpenAutoFocus={(event) => event.preventDefault()}
        >
          <Calendar
            className="activity-calendar"
            mode="single"
            required
            autoFocus
            timeZone="UTC"
            locale={locale}
            today={todayDate}
            selected={selected}
            defaultMonth={selected}
            endMonth={todayDate}
            disabled={{ after: todayDate }}
            onSelect={(day) => {
              onChange(editActivityDate(dates, field, calendarDayValue(day)));
              setOpen(undefined);
            }}
          />
        </PopoverContent>
      </Popover>
    );
  });
}

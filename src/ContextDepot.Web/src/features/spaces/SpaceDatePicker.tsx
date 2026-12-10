import { useState, type Ref } from "react";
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
  localCalendarDay,
} from "@/lib/calendar-day";

/** Selects a date-only value with the shared calendar, without changing local query boundaries. */
export function SpaceDatePicker({
  id,
  label,
  value,
  min,
  max,
  disabled,
  errorId,
  onChange,
  ref,
}: {
  id: string;
  label: string;
  value: string;
  min?: string;
  max?: string;
  disabled?: boolean;
  errorId?: string;
  onChange(value: string): void;
  ref?: Ref<HTMLButtonElement>;
}) {
  const { t, i18n } = useTranslation();
  const [open, setOpen] = useState(false);
  const language = i18n.resolvedLanguage ?? i18n.language;
  const selected = value ? calendarDay(value) : undefined;
  const earliest = min ? calendarDay(min) : undefined;
  const latest = max ? calendarDay(max) : undefined;
  const [today, setToday] = useState<Date>();
  const labelText = selected
    ? new Intl.DateTimeFormat(language, {
        dateStyle: "medium",
        timeZone: "UTC",
      }).format(selected)
    : t("spacesFilterChooseDate");

  function select(day?: Date) {
    onChange(day ? calendarDayValue(day) : "");
    setOpen(false);
  }

  return (
    <Popover
      open={open && !disabled}
      onOpenChange={(next) => {
        if (next) setToday(localCalendarDay());
        setOpen(next);
      }}
    >
      <PopoverTrigger asChild>
        <Button
          id={id}
          ref={ref}
          type="button"
          variant="outline"
          className="space-directory-date-trigger justify-start font-normal"
          disabled={disabled}
          aria-label={`${label}: ${labelText}`}
          aria-invalid={Boolean(errorId) || undefined}
          aria-describedby={errorId}
        >
          <CalendarDaysIcon aria-hidden="true" />
          <span className="truncate">{labelText}</span>
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="start"
        collisionPadding={8}
        className="w-auto max-w-[calc(100vw-1rem)] p-0"
        aria-label={label}
        onOpenAutoFocus={(event) => event.preventDefault()}
      >
        <Calendar
          mode="single"
          autoFocus
          timeZone="UTC"
          locale={calendarLocale(language)}
          today={today}
          selected={selected}
          defaultMonth={
            selected ??
            (today && latest && latest < today
              ? latest
              : today && earliest && earliest > today
                ? earliest
                : today)
          }
          disabled={[
            ...(earliest ? [{ before: earliest }] : []),
            ...(latest ? [{ after: latest }] : []),
          ]}
          onSelect={select}
          footer={
            selected && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => select()}
              >
                {t("clear")}
              </Button>
            )
          }
        />
      </PopoverContent>
    </Popover>
  );
}

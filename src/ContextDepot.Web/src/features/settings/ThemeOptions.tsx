import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import type { Theme } from "./browser-preferences";
import { ThemePreview } from "./ThemePreview";
import { themeOptions } from "./theme-options";

export function ThemeOptions({
  value,
  pending,
  onChange,
}: {
  value: Theme;
  pending: boolean;
  onChange: (theme: Theme) => void;
}) {
  const { t } = useTranslation();
  const groupRef = useRef<HTMLDivElement>(null);
  const focusAfterSave = useRef<HTMLButtonElement | null>(null);
  useEffect(() => {
    if (pending || !focusAfterSave.current) return;
    if (document.activeElement === document.body)
      focusAfterSave.current.focus({ preventScroll: true });
    focusAfterSave.current = null;
  }, [pending]);
  return (
    <ToggleGroup
      ref={groupRef}
      type="single"
      className="settings-theme-options"
      value={value}
      disabled={pending}
      aria-label={t("theme")}
      aria-busy={pending}
      onValueChange={(next) => {
        if (next === "light" || next === "dark" || next === "system") {
          const focused = document.activeElement;
          if (
            focused instanceof HTMLButtonElement &&
            groupRef.current?.contains(focused)
          )
            focusAfterSave.current = focused;
          onChange(next);
        }
      }}
    >
      {themeOptions.map((option) => (
        <ToggleGroupItem
          key={option.value}
          value={option.value}
          aria-label={t(option.value)}
        >
          <ThemePreview option={option} label={t(option.value)} />
        </ToggleGroupItem>
      ))}
    </ToggleGroup>
  );
}

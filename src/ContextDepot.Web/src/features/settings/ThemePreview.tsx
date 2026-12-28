import { CheckIcon } from "lucide-react";
import type { themeOptions } from "./theme-options";
import "@/styles/theme-options.css";

/** Static theme sample shared by the interactive chooser and its inert placeholder. */
export function ThemePreview({
  option,
  label,
}: {
  option: (typeof themeOptions)[number];
  label: string;
}) {
  const { value: theme, Icon } = option;
  return (
    <>
      <span
        className="theme-preview"
        data-preview-theme={theme}
        aria-hidden="true"
      >
        <span className="theme-preview-rail" />
        <span className="theme-preview-content">
          <span />
          <span />
          <span />
        </span>
      </span>
      <span className="theme-option-label">
        <Icon aria-hidden="true" />
        <span>{label}</span>
        <CheckIcon className="theme-option-check" aria-hidden="true" />
      </span>
    </>
  );
}

import { useTranslation } from "react-i18next";
import type { Messages } from "@/lib/i18n";

/** Reserve inline space for hidden labels until the initial language is loaded. */
export function useLoadingLabels() {
  const { t, ready } = useTranslation(undefined, { useSuspense: false });
  function label(
    key: keyof Messages,
    values?: Record<string, string | number | null>,
  ) {
    if (ready) return t(key, values);
    return "\u2002".repeat(key.length);
  }
  return { ready, t: label };
}

import { useOutletContext } from "react-router";
import type { Theme } from "@/features/settings/browser-preferences";
import type { Lang } from "@/lib/i18n";

/** Identifies the active page in the application shell. */
export type PageId =
  | "home"
  | "search"
  | "reviews"
  | "spaces"
  | "space"
  | "document"
  | "activity"
  | "settings"
  | "setup"
  | "notFound";

/** Identifies a destination in the primary navigation. */
export type NavigationItem =
  "home" | "search" | "reviews" | "spaces" | "activity" | "settings";

/** Metadata consumed by the shell and primary navigation. */
export interface PageHandle {
  navigation: NavigationItem;
  page: PageId;
  title:
    | "home"
    | "search"
    | "review_title"
    | "spaces"
    | "activityLog"
    | "settings"
    | "setupTitle"
    | "documentReaderTitle"
    | "pageNotFound";
}

export interface AppContext {
  onSearch: (query: string) => void;
  theme: Theme;
  language: Lang;
  languagePending: boolean;
  appearancePending: boolean;
  onTheme: (value: Theme) => void;
  onLanguage: (value: Lang) => void;
}

export function useAppContext() {
  return useOutletContext<AppContext>();
}

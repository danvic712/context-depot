import i18n from "i18next";
import { initReactI18next } from "react-i18next";
import {
  browserLanguage,
  load,
} from "../features/settings/browser-preferences";

// Type-only references preserve translation-key checking without bundling JSON.
export type Messages =
  typeof import("../../../../locales/en-US/navigation-and-actions.json") &
    typeof import("../../../../locales/en-US/home-overview.json") &
    typeof import("../../../../locales/en-US/knowledge-search.json") &
    typeof import("../../../../locales/en-US/workspace-browser.json") &
    typeof import("../../../../locales/en-US/application-settings.json") &
    typeof import("../../../../locales/en-US/ui-states.json");
type ActivityMessages =
  (typeof import("../../../../locales/en-US/activity-log.json"))["activity"];
export type Lang = "en" | "zh";
export type TranslationLoader = (
  language: Lang,
) => Promise<Messages & { activity?: ActivityMessages }>;

declare module "i18next" {
  interface CustomTypeOptions {
    defaultNS: "translation";
    resources: { translation: Messages; activity: ActivityMessages };
  }
}

const pending = new Map<Lang, Promise<void>>();
const defaultLoader: TranslationLoader = async (language) => {
  const { loadTranslations } = await import("./translation-loader");
  return loadTranslations(language);
};

async function ensureLanguage(language: Lang, loader: TranslationLoader) {
  if (i18n.hasResourceBundle(language, "translation")) return;
  let request = pending.get(language);
  if (!request) {
    request = loader(language)
      .then(({ activity, ...messages }) => {
        i18n.addResourceBundle(language, "translation", messages);
        if (activity) i18n.addResourceBundle(language, "activity", activity);
      })
      .finally(() => pending.delete(language));
    pending.set(language, request);
  }
  await request;
}

async function resolveLanguage<T>(
  language: Lang,
  loadLanguage: (lang: Lang) => Promise<T>,
) {
  try {
    return { language, result: await loadLanguage(language) };
  } catch (error) {
    if (language === "en") throw error;
    return { language: "en" as const, result: await loadLanguage("en") };
  }
}

/** Load resources for a preference update without switching the active UI. */
export async function prepareLanguage(language: Lang) {
  await ensureLanguage(language, defaultLoader);
}

/** Publish the initial language and its namespaces together so ready never precedes the messages. */
export async function initializeI18n(
  language: Lang = load("contextdepot.language", ["en", "zh"]) ??
    browserLanguage(),
  loader: TranslationLoader = defaultLoader,
) {
  const {
    language: resolved,
    result: { activity, ...translation },
  } = await resolveLanguage(language, loader);
  await i18n.use(initReactI18next).init({
    resources: {
      [resolved]: activity ? { translation, activity } : { translation },
    },
    lng: resolved,
    fallbackLng: "en",
    supportedLngs: ["en", "zh"],
    interpolation: { escapeValue: false },
  });
}

let languageRequest = 0;

/** Apply only the latest request, falling back to English if necessary. */
export async function changeLanguage(
  language: Lang,
  loader: TranslationLoader = defaultLoader,
): Promise<Lang | null> {
  const request = ++languageRequest;
  const { language: resolved } = await resolveLanguage(language, (lang) =>
    ensureLanguage(lang, loader),
  );
  // A slower earlier request must not overwrite a later language selection.
  if (request !== languageRequest) return null;
  await i18n.changeLanguage(resolved);
  return resolved;
}

export default i18n;

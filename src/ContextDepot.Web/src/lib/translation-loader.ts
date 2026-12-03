import type { Messages, TranslationLoader } from "./i18n";

type Bundles = Messages &
  typeof import("../../../../locales/en-US/activity-log.json");

const modules = import.meta.glob<Partial<Bundles>>(
  "../../../../locales/{en-US,zh-CN}/{navigation-and-actions,home-overview,knowledge-search,workspace-browser,application-settings,ui-states,activity-log}.json",
  { import: "default" },
);

export const loadTranslations: TranslationLoader = async (language) => {
  const locale = language === "zh" ? "zh-CN" : "en-US";
  const loaders = Object.entries(modules)
    .filter(([path]) => path.includes(`/${locale}/`))
    .map(([, load]) => load);
  if (loaders.length !== 7) {
    throw new Error(`Incomplete UI translations for ${locale}`);
  }
  const messages = await Promise.all(loaders.map((load) => load()));
  return Object.assign({}, ...messages) as Bundles;
};

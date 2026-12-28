import { Glob } from "bun";
import type { Lang, TranslationLoader } from "../../src/lib/i18n";

/** Load the UI resources from disk in tests that run without Vite's glob transform. */
export async function readMessages(
  language: Lang,
): ReturnType<TranslationLoader> {
  const locale = language === "zh" ? "zh-CN" : "en-US";
  const directory = new URL(`../../../../locales/${locale}/`, import.meta.url);
  const glob = new Glob(
    "{navigation-and-actions,home-overview,knowledge-search,workspace-browser,application-settings,ui-states,activity-log}.json",
  );
  const messages = [];
  for await (const file of glob.scan({ cwd: directory.pathname })) {
    messages.push(await Bun.file(new URL(file, directory)).json());
  }
  if (messages.length !== 7) throw new Error("Incomplete translation fixture");
  return Object.assign({}, ...messages);
}

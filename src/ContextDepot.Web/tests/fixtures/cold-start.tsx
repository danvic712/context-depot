import { renderToStaticMarkup } from "react-dom/server";
import { AppLoading } from "../../src/components/feedback/RouteFeedback";
import { initializeI18n } from "../../src/lib/i18n";
import { readMessages } from "./read-messages";

// A separate process keeps the global i18next instance and warn-once cache pristine.
const paths = [
  "/",
  "/setup",
  "/activity",
  "/settings",
  "/search",
  "/reviews",
  "/spaces",
  "/spaces/sample",
  "/spaces/sample/children",
  "/spaces/sample/archived",
  "/spaces/sample/documents/test",
  "/knowledge/documents/test",
];
function render() {
  return paths
    .map((pathname) =>
      renderToStaticMarkup(
        <AppLoading
          pathname={pathname}
          search="?q=notes&contents=contexts&updated=7"
        />,
      ),
    )
    .join("");
}

const cold = render();
const delay = Promise.withResolvers<void>();
const starting = initializeI18n("zh", async (language) => {
  await delay.promise;
  if (language === "zh") throw new Error("Unavailable");
  return readMessages(language);
});
await Promise.resolve();
const pending = render();
delay.resolve();
await starting;
const loaded = render();
process.stdout.write(JSON.stringify({ cold, pending, loaded }));

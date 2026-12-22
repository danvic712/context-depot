import { createRoot } from "react-dom/client";
import { CaptureOutcomes } from "../../src/features/settings/CaptureOutcomes";
import { CaptureProcessing } from "../../src/features/settings/CaptureProcessing";
import { httpClient } from "../../src/lib/http-client";
import { initializeI18n } from "../../src/lib/i18n";
import samples from "../fixtures/capture-statistics.json";

// This isolated page never forwards requests to the configured API proxy.
httpClient.defaults.adapter = async (config) => {
  const data =
    config.url === "/settings/agent-sessions/processing"
      ? samples.processing
      : config.url === "/settings/agent-sessions/outcomes"
        ? samples.outcomes
        : undefined;
  if (!data || config.method !== "get") throw new Error("Unexpected request");
  return { config, status: 200, statusText: "OK", headers: {}, data };
};

await initializeI18n("zh");
createRoot(document.getElementById("preview")!).render(
  <>
    <CaptureProcessing />
    <CaptureOutcomes />
  </>,
);

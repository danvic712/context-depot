import type { ExtensionAPI, InputEvent } from "@earendil-works/pi-coding-agent";
import { createSessionCapture } from "./capture.ts";

const capture = createSessionCapture({
  agent: "pi",
  mode: "tui",
  isUserInput: (event: Readonly<InputEvent>) => event.source === "interactive",
});

/** Installs automatic memory capture only in the standalone Pi TUI. */
export default function piSessionMemory(pi: ExtensionAPI): void | Promise<void> {
  return capture(pi);
}

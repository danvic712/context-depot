import type { ExtensionFactory } from "@earendil-works/pi-coding-agent";
import { createSessionCapture, thinkRailNudgeInputPrefix } from "./capture.ts";

const extension = {
  name: "@danvic712/pi-context-depot",
  title: "ContextDepot Session Memory",
  description: "Automatically captures eligible completed chat turns to the configured ContextDepot MCP connection.",
  extensions: [],
  sessionExtensions: (): ExtensionFactory[] => [createSessionCapture({
    agent: "thinkrail",
    mode: "rpc",
    isUserInput: (event) => event.source === "interactive" && !event.text.startsWith(thinkRailNudgeInputPrefix),
  })],
};

export default extension;

import type { InputEvent } from "@earendil-works/pi-coding-agent";
import type { CaptureAgent } from "./CaptureAgent.ts";

export interface PiCaptureHost {
  readonly agent: CaptureAgent;
  readonly mode: "tui" | "rpc";
  readonly isUserInput: (event: Readonly<InputEvent>) => boolean;
  readonly signal?: AbortSignal;
}

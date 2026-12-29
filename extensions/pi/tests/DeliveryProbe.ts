import { AsyncLocalStorage } from "node:async_hooks";
import { projectTurn as project } from "../src/turn.ts";
import { deliverTurn as deliver } from "../src/transport.ts";
import type { CaptureDelivery } from "../src/CaptureDelivery.ts";

/** Per-settlement observations. No message body or receipt is retained by the probe. */
export class DeliveryProbe {
  static readonly context = new AsyncLocalStorage<DeliveryProbe>();
  projected = false;
  entered = false;
  busy = false;
  attempts = 0;
  admitted = false;
  malformed = false;
  lostResponse = false;
  identityChanged = false;
  outcome?: CaptureDelivery["outcome"];
  chat = "";
  previousChat?: string;

  /** Only an authoritative receipt resolves a prior attempt with a missing response. */
  get result() {
    if (!this.projected) return "notProjected";
    if (!this.entered && this.busy && this.previousChat)
      return this.chat === this.previousChat ? "chatBusy" : "crossSessionBusy";
    if (!this.outcome) return "pending";
    if (this.outcome === "busy" && !this.attempts) return "transportBusy";
    if (this.lostResponse && this.outcome !== "accepted" && this.outcome !== "skipped") return "unknown";
    if (this.malformed || (this.attempts && (this.outcome === "cancelled" || this.outcome === "unavailable")))
      return "unknown";
    if (!this.attempts && this.outcome === "cancelled") return "cancelledBeforeCall";
    if (!this.attempts && this.outcome === "unavailable") return "discovery";
    return this.outcome;
  }
}

/** Record successful projections inside the async context of the current synthetic settlement. */
export const projectTurn: typeof project = (...args) => {
  const turn = project(...args);
  const probe = DeliveryProbe.context.getStore()!;
  probe.projected = !!turn;
  probe.chat = args[1].clientSessionId;
  return turn;
};

/** Observe entry and completion while delegating retries and capacity to the actual transport. */
export const deliverTurn: typeof deliver = async (...args) => {
  const probe = DeliveryProbe.context.getStore()!;
  probe.entered = true;
  const result = await deliver(...args);
  probe.outcome = result.outcome;
  return result;
};

/** Return only the fixture connection. SDK calls are intercepted by the test host. */
export function loadCaptureConnection() {
  return { mcpServer: "fixture", endpoint: "https://fixture.invalid/mcp", headers: new Headers() };
}

/** Unregistered replay fixtures must never write local bindings. */
export async function saveApproval(): Promise<never> {
  throw new Error("Unexpected approval in unregistered fixture");
}

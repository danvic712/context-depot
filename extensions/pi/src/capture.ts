import { approvalMessages } from "./approval-messages.ts";
import { observedPair } from "./continuity.ts";
import { createHash } from "node:crypto";
import { existsSync } from "node:fs";
import { basename, dirname, join } from "node:path";
import { setImmediate as nextEventLoopTurn } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import type { ExtensionAPI, ExtensionContext, ExtensionFactory } from "@earendil-works/pi-coding-agent";
import { loadCaptureConnection, saveApproval } from "./config.ts";
import { projectTurn } from "./turn.ts";
import { deliverTurn } from "./transport.ts";
import type { CaptureAgent } from "./CaptureAgent.ts";
import type { CaptureConnection } from "./CaptureConnection.ts";
import type { PendingTurn } from "./PendingTurn.ts";
import type { PiCaptureHost } from "./PiCaptureHost.ts";

export type { PiCaptureHost } from "./PiCaptureHost.ts";

const thinkRailNudgePrefix = "[thinkrail:todo-nudge] ";
const extensionDirectory = dirname(dirname(fileURLToPath(import.meta.url)));
const skillRelativePath = "skills/context-depot/SKILL.md";

/** Creates a Pi-compatible factory with a fixed, explicitly declared host identity. */
export function createSessionCapture(host: Readonly<PiCaptureHost>): ExtensionFactory {
  return (pi: ExtensionAPI) => {
    if (!isSupportedAgent(host.agent) || (host.mode !== "tui" && host.mode !== "rpc")) return;
    let configuration: CaptureConnection | undefined;
    let pending: PendingTurn | undefined;
    let inFlight = false;
    let previous: Parameters<typeof observedPair>[5];
    const proposed = new Set<string>();
    let activeController: AbortController | undefined;

    const readConnection = (context: ExtensionContext) =>
      loadCaptureConnection(host.agent, context.cwd, context.isProjectTrusted());
    const matchesHostConfiguration = async (connection: CaptureConnection, context: ExtensionContext) => {
      const current = await readConnection(context);
      return current?.mcpServer === connection.mcpServer && current.endpoint === connection.endpoint &&
        JSON.stringify(current.host) === JSON.stringify(connection.host) &&
        JSON.stringify(current.project) === JSON.stringify(connection.project) &&
        JSON.stringify([...current.headers]) === JSON.stringify([...connection.headers]);
    };

    pi.on("resources_discover", (_event, context) => {
      if (context.mode !== host.mode) return;
      const skillPath = resolveSkillPath();
      if (skillPath) return { skillPaths: [skillPath] };
    });

    pi.on("input", (event, context) => {
      if (pending?.started) {
        pending.invalid = true;
        return;
      }

      // A new idle input supersedes an unpaired prompt that never reached the agent.
      pending = undefined;
      if (!configuration || context.mode !== host.mode || context.signal?.aborted ||
          event.streamingBehavior !== undefined || !event.text.trim() || isSlashCommandOrTemplate(event.text)) return;
      let eligible = false;
      try {
        eligible = host.isUserInput(event);
      } catch {
        return;
      }
      if (!eligible) return;

      pending = {
        sessionId: context.sessionManager.getSessionId(),
        leafId: context.sessionManager.getLeafId(),
        text: event.text,
        cwd: context.cwd,
        started: false,
        invalid: false,
      };
    });

    pi.on("before_agent_start", async (event, context) => {
      const candidate = pending;
      const connection = configuration;
      if (!candidate) return;
      if (context.mode !== host.mode || event.messageType !== "user" || candidate.started ||
          context.sessionManager.getSessionId() !== candidate.sessionId || event.prompt !== candidate.text ||
          context.cwd !== candidate.cwd || !connection || !await matchesHostConfiguration(connection, context)) {
        candidate.invalid = true;
        return;
      }

      if (pending !== candidate || candidate.invalid || configuration !== connection) return;
      candidate.started = true;
      event.systemPromptOptions.sections.context_depot_session_memory = [
        "The context-depot extension owns automatic capture for eligible completed turns in this chat.",
        `The user-configured MCP connection name is ${JSON.stringify(connection.mcpServer)}.`,
        "Do not manually capture or save this same turn again. For a user-requested status check, use this connection's session_capture_status tool when its receipt is known.",
      ].join(" ");
    });

    pi.on("agent_settled", (event, context) => {
      const candidate = pending;
      const connection = configuration;
      pending = undefined;
      if (!candidate || !candidate.started || candidate.invalid || event.aborted ||
          !connection || context.mode !== host.mode || context.sessionManager.getSessionId() !== candidate.sessionId ||
          context.cwd !== candidate.cwd || host.signal?.aborted) return;

      const entries = context.sessionManager.getBranch();
      const turn = projectTurn(entries, {
        clientSessionId: candidate.sessionId,
        leafId: candidate.leafId,
        text: candidate.text,
      }, host.agent);
      if (!turn) return;
      if (inFlight) {
        logDelivery(host.agent, { outcome: "busy" });
        return;
      }
      const observed = connection.host && observedPair(connection.host, host.agent, turn, entries, candidate.leafId, previous);
      previous = undefined;
      inFlight = true;
      const controller = new AbortController();
      activeController = controller;
      const abortFromHost = () => controller.abort(host.signal?.reason);
      host.signal?.addEventListener("abort", abortFromHost, { once: true });

      // MCP discovery can finish while the first prompt is starting. Require the tool at delivery.
      const canSend = async () => !controller.signal.aborted && hasBoundCaptureTool(pi, connection.mcpServer) &&
        await matchesHostConfiguration(connection, context) &&
        !controller.signal.aborted && configuration === connection &&
        (!observed || observed.current(context.sessionManager.getBranch())) &&
        context.sessionManager.getSessionId() === candidate.sessionId && hasBoundCaptureTool(pi, connection.mcpServer);
      const send = async () => {
        // ThinkRail applies pending resource reloads after Pi's settlement handlers return.
        if (host.agent === "thinkrail") await nextEventLoopTurn();
        return deliverTurn(connection, host.agent, turn, controller.signal, canSend, observed?.header);
      };
      void send()
        .then(async (delivery) => {
          logDelivery(host.agent, delivery);
          if (!observed || delivery.outcome !== "accepted" || !await canSend()) return;
          previous = observed.node;
          const hint = delivery.suggestion;
          const local = connection.host;
          if (!hint || !local || !context.hasUI || proposed.has(local.project)) return;
          proposed.add(local.project);
          // Do not keep the delivery slot occupied while the user considers the suggestion.
          const messages = approvalMessages(Intl.DateTimeFormat().resolvedOptions().locale);
          const prompt = messages.prompt(hint.confirmations, hint.path);
          void context.ui.confirm("ContextDepot", prompt + "\n" + local.directory).then(async accepted => {
            if (!accepted || previous !== observed.node || !await canSend() || previous !== observed.node || pending) return;
            await saveApproval(connection, hint);
            const refreshed = await readConnection(context);
            if (configuration !== connection || previous !== observed.node) return;
            configuration = refreshed;
            context.ui.notify(messages.saved(local.approvalFile), "info");
          }).catch(() => context.ui.notify(messages.failed, "warning"));
        })
        .catch(() => logDelivery(host.agent, { outcome: "unknown" }))
        .finally(() => {
          host.signal?.removeEventListener("abort", abortFromHost);
          activeController = undefined;
          inFlight = false;
        });
    });

    pi.on("session_start", async (_event, context) => {
      pending = undefined;
      previous = undefined;
      activeController?.abort(new Error("session_start"));
      configuration = context.mode === host.mode ? await readConnection(context) : undefined;
    });
    pi.on("session_tree", () => {
      if (pending?.started) pending.invalid = true;
      else pending = undefined;
      previous = undefined;
      activeController?.abort(new Error("session_tree"));
    });
    pi.on("session_shutdown", () => {
      pending = undefined;
      configuration = undefined;
      previous = undefined;
      activeController?.abort(new Error("session_shutdown"));
    });
  };
}

export const thinkRailNudgeInputPrefix = thinkRailNudgePrefix;

function resolveSkillPath(): string | undefined {
  const packaged = join(extensionDirectory, skillRelativePath);
  if (existsSync(packaged)) return packaged;

  // A source checkout has a single Skill at the root. Installed packages carry it inside.
  const extensionsDirectory = dirname(extensionDirectory);
  if (basename(extensionDirectory) !== "pi" || basename(extensionsDirectory) !== "extensions") return;
  const source = join(dirname(extensionsDirectory), skillRelativePath);
  if (existsSync(source)) return source;
}

function isSlashCommandOrTemplate(text: string): boolean {
  const trimmed = text.trimStart();
  return trimmed.startsWith("/") || trimmed.startsWith("@");
}

function isSupportedAgent(agent: string): agent is CaptureAgent {
  return agent === "pi" || agent === "thinkrail" || /^pi\.[a-z0-9]+(?:-[a-z0-9]+)*$/.test(agent) && agent.length <= 30;
}

function hasBoundCaptureTool(pi: ExtensionAPI, server: string): boolean {
  const namespace = `mcp__${server.replace(/-/g, "_")}`;
  const toolName = `mcp__${server}__session_capture`.replace(/[^A-Za-z0-9_]/g, "_");
  const hash = createHash("sha256").update(`${server}\0session_capture`).digest("hex").slice(0, 8);
  const hashedToolName = `${toolName.slice(0, 55)}_${hash}`;
  return pi.getAllTools().some((tool) => {
    if (tool.exposure === "hidden" || tool.namespace?.name !== namespace || !tool.namespace.aliases?.includes(server)) {
      return false;
    }
    return tool.name === toolName || tool.name === hashedToolName;
  });
}

function logDelivery(agent: string, delivery: Awaited<ReturnType<typeof deliverTurn>>): void {
  if (delivery.outcome === "accepted" || delivery.outcome === "skipped") {
    console.info(`[context-depot] ${agent} capture ${delivery.outcome} receiptId=${delivery.receiptId}${delivery.turnReceiptId ? " turnReceiptId=" + delivery.turnReceiptId : ""}`);
    return;
  }
  if (delivery.outcome !== "cancelled") console.warn(`[context-depot] ${agent} capture ${delivery.outcome}`);
}

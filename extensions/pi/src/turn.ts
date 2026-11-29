import { createHash } from "node:crypto";
import type { SessionEntry } from "@earendil-works/pi-coding-agent";
import type { AssistantMessage, UserMessage } from "@earendil-works/pi-ai";
import type { CaptureAgent } from "./CaptureAgent.ts";
import type { CapturedTurn } from "./CapturedTurn.ts";

/** Projects one completed Pi branch to the exact visible user/final-assistant text pair. */
export function projectTurn(
  entries: readonly SessionEntry[],
  input: { readonly clientSessionId: string; readonly leafId: string | null; readonly text: string },
  agent: CaptureAgent,
): CapturedTurn | undefined {
  if (!isStableSessionId(input.clientSessionId) || !input.text.trim() || input.text.length > 20_000) return undefined;

  let afterInput: readonly SessionEntry[];
  if (input.leafId === null) {
    afterInput = entries;
  } else {
    const anchorIndex = entries.findIndex((entry) => entry.id === input.leafId);
    if (anchorIndex < 0) return undefined;
    afterInput = entries.slice(anchorIndex + 1);
  }

  const userMessages = afterInput.filter(isUserMessageEntry);
  if (userMessages.length !== 1 || userText(userMessages[0].message.content) !== input.text) return undefined;

  const assistantMessages = afterInput.filter(isAssistantMessageEntry);
  const finalAssistant = assistantMessages.at(-1)?.message;
  if (!finalAssistant || finalAssistant.stopReason !== "stop" ||
      !Array.isArray(finalAssistant.content) || finalAssistant.content.some((part) => part.type === "toolCall")) {
    return undefined;
  }

  const assistantText = finalAssistant.content
    .filter((part) => part.type === "text")
    .map((part) => part.text)
    .join("");
  if (!assistantText.trim() || assistantText.length > 20_000) return undefined;

  const userEntryId = userMessages[0].id;
  const assistantEntryId = assistantMessages.at(-1)!.id;
  if (!userEntryId || !assistantEntryId) return undefined;

  const turnId = createHash("sha256")
    .update(JSON.stringify([agent, input.clientSessionId, userEntryId, assistantEntryId]), "utf8")
    .digest("hex");

  return {
    clientSessionId: input.clientSessionId,
    turnId,
    eventId: `${agent}:turn:${turnId}`,
    messages: [
      { role: "user", content: input.text },
      { role: "assistant", content: assistantText },
    ],
  };
}

function isUserMessageEntry(entry: SessionEntry): entry is SessionEntry & { type: "message"; message: UserMessage } {
  return entry.type === "message" && entry.message.role === "user";
}

function isAssistantMessageEntry(entry: SessionEntry): entry is SessionEntry & { type: "message"; message: AssistantMessage } {
  return entry.type === "message" && entry.message.role === "assistant";
}

function userText(content: unknown): string | undefined {
  if (!Array.isArray(content)) return typeof content === "string" ? content : undefined;
  const blocks = content as readonly { type?: unknown; text?: unknown }[];
  if (blocks.some((block) => block.type === "toolCall")) return undefined;
  return blocks.filter((block) => block.type === "text" && typeof block.text === "string")
    .map((block) => block.text as string)
    .join("");
}

function isStableSessionId(value: string): boolean {
  return value.length > 0 && value.length <= 200 && !/[\u0000-\u001f\u007f]/.test(value);
}

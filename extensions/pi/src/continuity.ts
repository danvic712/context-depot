import { createHash, createHmac, randomBytes } from "node:crypto";
import type { SessionEntry } from "@earendil-works/pi-coding-agent";
import type { CapturedTurn } from "./CapturedTurn.ts";
import type { CaptureConnection } from "./CaptureConnection.ts";

type Host = NonNullable<CaptureConnection["host"]>;
type Previous = { start: number; revision: string; leaf: string; branch: string; fingerprint: string; session: string };

function digest(text: string) {
  return createHash("sha256").update(text).digest("hex").toUpperCase();
}

/** Keep the checkout and key local. A change to either invalidates the suggested association. */
export function projectIdentity(secret: string, directory: string, endpoint: string, credential: string,
  registration: { id: string; agent: string; server: string }) {
  return createHmac("sha256", Buffer.from(secret, "hex")).update(JSON.stringify([
    registration.id, registration.agent, registration.server, directory, endpoint, credential,
  ]))
    .digest("hex").toUpperCase();
}

/** Bind the host assertion to the exact same content hashes as the server's inbox. */
export function signPair(host: Host, agent: string, turn: CapturedTurn, branch: string, parent: string,
  issued = Math.floor(Date.now()/1000)) {
  const revision = digest(["v1", host.id, host.project, branch, parent, agent, digest(turn.clientSessionId),
    digest(turn.turnId), digest(turn.eventId), ...turn.messages.map(m => digest(m.content))].join("."));
  const signature = createHmac("sha256", Buffer.from(host.secret, "hex")).update(issued+"."+revision).digest("hex").toUpperCase();
  return { revision, header: ["v1", host.id, issued, host.project, branch, parent, signature].join(".") };
}

// Recheck the whole signed chain, including the project-defining ancestor. Only visible
// user/final-assistant text and node links enter the local digest, never tool payloads.
function fingerprint(entries: readonly SessionEntry[], start: number, end: number) {
  if (start < 0 || end < start || end - start >= 512 || end >= entries.length) return;
  const nodes = entries.slice(start, end + 1).map((entry, i) => {
    const message = entry.type === "message" ? entry.message : undefined;
    const next = entries[start + i + 1];
    const final = start + i === end || (next?.type === "message" && next.message.role === "user");
    const content = message?.role === "user" || (final && message?.role === "assistant") ? message.content : undefined;
    const text = Array.isArray(content) ? content.filter(p => p.type === "text").map(p => p.text) : content;
    return [entry.id, entry.parentId, entry.type, message?.role, text,
      message?.role === "assistant" && final ? message.stopReason : undefined];
  });
  return digest(JSON.stringify([start, nodes]));
}

/** Seal only an unchanged branch prefix followed by a native user node and its final assistant leaf. */
export function observedPair(host: Host, agent: string, turn: CapturedTurn, entries: readonly SessionEntry[],
  anchor: string | null, previous?: Previous) {
  const leaf = entries.at(-1);
  const index = anchor === null ? -1 : entries.findIndex(e => e.id === anchor);
  if (!leaf || (anchor !== null && index < 0) || leaf.type !== "message" || leaf.message.role !== "assistant") return;
  if (entries.length - index - 1 > 512 || new Set(entries.map(e => e.id)).size !== entries.length) return;
  const user = entries[index+1];
  if (!user || user.type !== "message" || user.message.role !== "user" ||
      entries.slice(index+1).some((e,i)=>!e.id || e.parentId !== (entries[index+i]?.id ?? null))) return;
  const linked = previous && previous.session === turn.clientSessionId && previous.leaf === anchor &&
    entries.length - previous.start <= 512 &&
    previous.fingerprint === fingerprint(entries, previous.start, index) ? previous : undefined;
  const start = linked?.start ?? index + 1;
  const branch = linked?.branch ?? randomBytes(32).toString("hex").toUpperCase();
  const {header,revision} = signPair(host,agent,turn,branch,linked?.revision ?? "-");
  const currentFingerprint = fingerprint(entries, start, entries.length - 1);
  if (!currentFingerprint) return;
  return {
    header, node: {start, revision, branch, leaf:leaf.id, fingerprint:currentFingerprint, session:turn.clientSessionId},
    current: (active: readonly SessionEntry[]) => active.length === entries.length &&
      fingerprint(active, start, active.length - 1) === currentFingerprint,
  };
}

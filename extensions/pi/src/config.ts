import { isIP } from "node:net";
import { join } from "node:path";
import { open } from "node:fs/promises";
import { CONFIG_DIR_NAME, getAgentDir } from "@earendil-works/pi-coding-agent";
import type { CaptureAgent } from "./CaptureAgent.ts";
import type { CaptureConnection } from "./CaptureConnection.ts";

const reportedConfigurationProblems = new Set<string>();
const accessKeyHeader = "x-contextdepot-key";

/** Resolves the sole enabled ContextDepot connection in the host's user-level MCP configuration. */
export async function loadCaptureConnection(
  agent: CaptureAgent,
  cwd: string,
  projectTrusted: boolean,
): Promise<CaptureConnection | undefined> {
  try {
    const servers = await readMcpServers(join(getAgentDir(), "mcp.json"));
    const [candidate, another] = Object.entries(servers).flatMap(([alias, server]) =>
      /^[A-Za-z0-9_-]{1,200}$/.test(alias) && isRecord(server) && server.enabled !== false &&
      isRecord(server.headers) && Object.keys(server.headers).some((name) => name.toLowerCase() === accessKeyHeader)
        ? [{ alias, server }]
        : []);
    if (!candidate) return undefined;
    if (another) return reportConfigurationProblem(agent, "multiple enabled MCP servers declare X-ContextDepot-Key; keep only one enabled");

    const { alias, server } = candidate;
    if (server.enabled !== undefined && server.enabled !== true) {
      return reportConfigurationProblem(agent, "the selected MCP server has an invalid enabled field");
    }
    if (projectTrusted) {
      const projectServers = await readMcpServers(join(cwd, CONFIG_DIR_NAME, "mcp.json"));
      const namespace = alias.replace(/-/g, "_");
      if (Object.keys(projectServers).some((name) => name.replace(/-/g, "_") === namespace)) {
        return reportConfigurationProblem(agent, "the selected MCP server has a project override");
      }
    }

    const endpoint = server.url;
    if (!isEndpoint(endpoint) || Object.hasOwn(server, "command") ||
        (server.type !== undefined && server.type !== "http" && server.type !== "streamable-http")) {
      return reportConfigurationProblem(agent, "the selected MCP server must use a Streamable HTTP /mcp URL (HTTPS or loopback HTTP)");
    }
    if (server.oauth !== undefined || server.auth !== undefined) {
      return reportConfigurationProblem(agent, "the selected MCP server must use headers instead of OAuth or provider sign-in");
    }
    const headers = resolveHeaders(server.headers);
    if (!headers?.get(accessKeyHeader)) {
      return reportConfigurationProblem(agent, "the selected MCP server needs resolvable headers including X-ContextDepot-Key");
    }
    return { mcpServer: alias, endpoint, headers };
  } catch {
    return reportConfigurationProblem(agent, "could not read or parse the host MCP configuration");
  }
}

async function readMcpServers(path: string): Promise<Record<string, unknown>> {
  const document = await readJson(path);
  if (document === undefined || (isRecord(document) && document.mcpServers === undefined)) return {};
  if (!isRecord(document) || !isRecord(document.mcpServers)) throw new Error("Expected an mcpServers object");
  return document.mcpServers;
}

async function readJson(path: string): Promise<unknown> {
  const handle = await open(path, "r").catch((error: unknown) => {
    if (isRecord(error) && error.code === "ENOENT") return undefined;
    throw error;
  });
  if (!handle) return undefined;
  try {
    if (!(await handle.stat()).isFile()) throw new Error("Expected a regular configuration file");
    return JSON.parse(await handle.readFile("utf8"));
  } finally {
    await handle.close();
  }
}

function resolveHeaders(value: unknown): Headers | undefined {
  if (!isRecord(value)) return undefined;
  const headers = new Headers();
  const variable = /^[A-Za-z_][A-Za-z0-9_]*$/;
  try {
    for (const [name, template] of Object.entries(value)) {
      if (typeof template !== "string" || template.startsWith("!") || headers.has(name)) return undefined;
      // Pi supports both env-reference forms and escapes for literal dollar and exclamation marks.
      const resolved = template.replace(/\$\$|\$!|\$\{[^}]*\}|\$[A-Za-z_][A-Za-z0-9_]*/g, (reference) => {
        if (reference === "$$" || reference === "$!") return reference[1] ?? "";
        const name = reference.startsWith("${") ? reference.slice(2, -1) : reference.slice(1);
        if (!variable.test(name)) return reference;
        const value = process.env[name];
        if (!value) throw new Error("Missing header environment variable");
        return value;
      });
      headers.set(name, resolved);
    }
  } catch {
    return undefined;
  }
  return headers;
}

function reportConfigurationProblem(agent: CaptureAgent, reason: string): undefined {
  const problem = `[context-depot] ${agent} capture disabled: ${reason}`;
  if (!reportedConfigurationProblems.has(problem)) {
    reportedConfigurationProblems.add(problem);
    console.warn(problem);
  }
  return undefined;
}

function isEndpoint(value: unknown): value is string {
  if (typeof value !== "string") return false;
  try {
    const url = new URL(value);
    const hostname = url.hostname.replace(/^\[|\]$/g, "");
    const loopback = hostname === "localhost" || hostname.endsWith(".localhost") ||
      (isIP(hostname) === 4 && hostname.startsWith("127.")) || hostname === "::1";
    return url.username === "" && url.password === "" && url.search === "" && url.hash === "" &&
      url.pathname.replace(/\/$/, "").endsWith("/mcp") &&
      (url.protocol === "https:" || (url.protocol === "http:" && loopback));
  } catch {
    return false;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

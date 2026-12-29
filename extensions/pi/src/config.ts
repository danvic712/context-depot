import { projectIdentity } from "./continuity.ts";
import { isIP } from "node:net";
import { isAbsolute, join, relative, resolve, sep } from "node:path";
import { open, realpath, writeFile } from "node:fs/promises";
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
    const projects = await readJson(join(getAgentDir(), "context-depot-projects.json"));
    const registration = await readJson(join(getAgentDir(), "context-depot-host.json"));
    const base = { mcpServer: alias, endpoint, headers };
    if (projects === undefined && registration === undefined) return base;
    const directory = await realpath(cwd);
    const project = selectProject(projects ?? [], directory, alias, endpoint);
    if (project) return projectTrusted ? { ...base, project } : undefined;
    if (!projectTrusted || registration === undefined || (agent !== "pi" && agent !== "thinkrail")) return base;
    if (!isRecord(registration) || registration.endpoint !== endpoint || registration.server !== alias ||
        typeof registration.id !== "string" || !/^[a-f0-9]{32}$/.test(registration.id) ||
        typeof registration.secret !== "string" || !/^[a-f0-9]{64}$/i.test(registration.secret))
      throw new Error("Invalid host registration");
    const identity = projectIdentity(registration.secret, directory, endpoint, headers.get(accessKeyHeader)!,
      { id: registration.id, agent, server: alias });
    const approvalFile = join(getAgentDir(), "context-depot-approved-" + identity + ".json");
    const approval = await readJson(approvalFile);
    if (approval !== undefined) {
      if (!isRecord(approval) || approval.directory !== directory) throw new Error("Stale approval");
      return { ...base, project:selectProject([approval], directory, alias, endpoint) };
    }
    return { ...base, host: { id:registration.id, secret:registration.secret, project:identity, directory, approvalFile } };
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

/** Only explicit bindings in the user configuration apply. More specific directories take precedence. */
export function selectProject(value: unknown, cwd: string, server: string, endpoint: string): CaptureConnection["project"] {
  if (!Array.isArray(value) || value.length > 256) throw new Error("Invalid project list");
  const matches = value.flatMap(entry => {
    if (!isRecord(entry) || typeof entry.directory !== "string" || !isAbsolute(entry.directory) ||
        typeof entry.server !== "string" || typeof entry.endpoint !== "string" ||
        typeof entry.workspace !== "string" || !entry.workspace.trim() || entry.workspace.length > 500 ||
        typeof entry.id !== "string" || !/^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(entry.id))
      throw new Error("Invalid project binding");
    const root = resolve(entry.directory);
    const suffix = relative(root, cwd);
    if (suffix === ".." || suffix.startsWith(".." + sep) || isAbsolute(suffix)) return [];
    return [{root, server:entry.server, endpoint:entry.endpoint, workspace:entry.workspace, expectedWorkspaceId:entry.id}];
  }).sort((a,b)=>b.root.length-a.root.length);
  const [best, other] = matches;
  if (!best) return undefined;
  if (best.root === other?.root || best.server !== server || best.endpoint !== endpoint)
    throw new Error("Conflicting or stale project binding");
  return { workspace: best.workspace, expectedWorkspaceId: best.expectedWorkspaceId };
}

/** Save a confirmed exact directory pin once, without copying credentials or overwriting user changes. */
export async function saveApproval(connection: CaptureConnection, hint: { id: string; path: string }) {
  const local = connection.host;
  if (!local || connection.project) throw new Error("No registered automatic connection");
  const binding = { directory: local.directory, endpoint: connection.endpoint, server: connection.mcpServer,
    workspace: hint.path, id: hint.id };
  if (!selectProject([binding], local.directory, connection.mcpServer, connection.endpoint))
    throw new Error("Invalid project binding");
  await writeFile(local.approvalFile, JSON.stringify(binding), { flag: "wx", mode: 0o600 });
}

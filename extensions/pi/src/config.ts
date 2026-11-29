import { isIP } from "node:net";
import { homedir } from "node:os";
import { join, relative, isAbsolute, sep } from "node:path";
import { readFile, realpath, stat } from "node:fs/promises";
import type { CaptureAgent } from "./CaptureAgent.ts";
import type { CaptureHostConfiguration } from "./CaptureHostConfiguration.ts";

const reportedConfigurationProblems = new Set<string>();

/** Reads and validates the opt-in host binding from the private user configuration file. */
export async function loadHostConfiguration(agent: CaptureAgent): Promise<CaptureHostConfiguration | undefined> {
  try {
    const configPath = join(homedir(), ".config", "contextdepot", "pi-session-memory.json");
    const [text, fileStat] = await Promise.all([readFile(configPath, "utf8"), stat(configPath)]);
    const document: unknown = JSON.parse(text);
    if (!isRecord(document) || !isRecord(document.hosts)) {
      return reportConfigurationProblem(agent, "expected a hosts object in pi-session-memory.json");
    }

    const host = document.hosts[agent];
    if (host === undefined || (isRecord(host) && (host.enabled === false || host.enabled === undefined))) {
      return undefined;
    }
    if (!isRecord(host) || host.enabled !== true) {
      return reportConfigurationProblem(agent, "expected a host object with a boolean enabled field");
    }

    if (host.accessKey !== undefined) {
      if (process.platform === "win32") {
        return reportConfigurationProblem(agent, "remove accessKey and use tokenEnv on Windows");
      }
      if (typeof host.accessKey !== "string") return reportConfigurationProblem(agent, "accessKey must be a string");
      const currentUid = process.getuid?.();
      if ((fileStat.mode & 0o077) !== 0 || (currentUid !== undefined && fileStat.uid !== currentUid)) {
        return reportConfigurationProblem(agent, "the accessKey file must be owned by and accessible only to the current user");
      }
    }

    if (!isServerName(host.mcpServer)) return reportConfigurationProblem(agent, "mcpServer must be the configured MCP alias");
    if (!isEndpoint(host.endpoint)) return reportConfigurationProblem(agent, "endpoint must be an HTTPS /mcp URL or a loopback HTTP /mcp URL");
    const allowAllProjects = host.allowAllProjects === true;
    const projectRoots = readProjectRoots(host.projectRoots);
    if (allowAllProjects ? host.projectRoots !== undefined : !projectRoots?.length) {
      return reportConfigurationProblem(agent, "set absolute projectRoots or allowAllProjects, but not both");
    }

    const tokenEnv = host.tokenEnv === undefined ? "CONTEXTDEPOT_MCP_TOKEN" : host.tokenEnv;
    if (typeof tokenEnv !== "string" || !/^[A-Za-z_][A-Za-z0-9_]{0,127}$/.test(tokenEnv)) {
      return reportConfigurationProblem(agent, "tokenEnv must be a valid environment variable name");
    }
    const environmentKey = process.env[tokenEnv];
    const accessKey = environmentKey?.trim()
      ? environmentKey
      : typeof host.accessKey === "string"
        ? host.accessKey
        : undefined;
    if (!accessKey?.trim() || /[\r\n]/.test(accessKey)) {
      return reportConfigurationProblem(agent, "a nonempty access key without newlines is required");
    }

    return {
      mcpServer: host.mcpServer,
      endpoint: host.endpoint,
      accessKey,
      allowAllProjects,
      ...(projectRoots ? { projectRoots } : {}),
    };
  } catch (error) {
    if (isRecord(error) && error.code === "ENOENT") return undefined;
    return reportConfigurationProblem(agent, "could not read or parse pi-session-memory.json");
  }
}

function reportConfigurationProblem(agent: CaptureAgent, reason: string): undefined {
  const problem = `[context-depot] ${agent} capture disabled: ${reason}`;
  if (!reportedConfigurationProblems.has(problem)) {
    reportedConfigurationProblems.add(problem);
    console.warn(problem);
  }
  return undefined;
}

/** Allows only an explicitly configured root or an explicitly enabled all-projects setting. */
export async function isProjectAllowed(configuration: CaptureHostConfiguration, cwd: string): Promise<boolean> {
  if (configuration.allowAllProjects) return true;
  if (!isAbsolute(cwd) || !configuration.projectRoots) return false;

  try {
    const realCwd = await realpath(cwd);
    for (const root of configuration.projectRoots) {
      try {
        const realRoot = await realpath(root);
        const pathFromRoot = relative(realRoot, realCwd);
        if (pathFromRoot === "" || (pathFromRoot !== ".." && !pathFromRoot.startsWith(`..${sep}`) && !isAbsolute(pathFromRoot))) {
          return true;
        }
      } catch {
        // A missing project root cannot authorize a capture.
      }
    }
  } catch {
    return false;
  }

  return false;
}

function readProjectRoots(value: unknown): readonly string[] | undefined {
  if (!Array.isArray(value) || value.length === 0 || !value.every((item) => typeof item === "string" && isAbsolute(item))) {
    return undefined;
  }
  return [...new Set(value)];
}

function isServerName(value: unknown): value is string {
  return typeof value === "string" && value === value.trim() && value.length > 0 && value.length <= 200 && !/[\u0000-\u001f\u007f]/.test(value);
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

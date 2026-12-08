const agentHeader = "X-ContextDepot-Agent";
const keyHeader = "X-ContextDepot-Key";

/**
 * Builds a request-header copy with at most one automatically supplied activity label.
 * Eligibility comes from the caller's effective-configuration and trust checks. A bound
 * endpoint must describe the connection already verified by the caller, not the current request.
 */
export function withActivitySourceHeader(options: {
  eligible: boolean;
  transport: "streamable-http" | "stdio";
  endpoint: string | URL;
  boundEndpoint?: string | URL;
  sender?: string;
  headers: HeadersInit;
  declaredHeaderNames?: Iterable<string>;
}): { headers: Headers; outcome: "skipped" | "preserved" | "injected" } {
  const headers = new Headers(options.headers);
  const declared = new Set(Array.from(options.declaredHeaderNames ?? [], name => name.toLowerCase()));
  const has = (name: string) => headers.has(name) || declared.has(name.toLowerCase());
  const target = httpEndpoint(options.endpoint);
  const matches = target && (options.boundEndpoint === undefined
    ? (target.pathname === "/mcp" || target.pathname === "/mcp/") && has(keyHeader)
    : httpEndpoint(options.boundEndpoint)?.href === target.href);
  if (!options.eligible || options.transport !== "streamable-http" || !matches) {
    return { headers, outcome: "skipped" };
  }
  if (has(agentHeader)) return { headers, outcome: "preserved" };

  const label = options.sender?.replace(/^[ \t]+|[ \t]+$/g, "");
  if (label === undefined || !/^[a-zA-Z0-9][a-zA-Z0-9._-]{0,63}$/.test(label) || label.toLowerCase() === "unknown") {
    return { headers, outcome: "skipped" };
  }
  headers.set(agentHeader, label.toLowerCase());
  return { headers, outcome: "injected" };
}

function httpEndpoint(value: string | URL): URL | undefined {
  try {
    const url = new URL(value);
    return (url.protocol === "https:" || url.protocol === "http:") && !url.username && !url.password && !url.hash
      ? url
      : undefined;
  } catch {
    return undefined;
  }
}

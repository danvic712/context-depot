import timers from "node:timers/promises";
import semver from "semver";

export const registry = "https://registry.npmjs.org";
const preflightMinutes = 2;
const visibilityMinutes = 10;
const transientCodes = new Set([
  "ECONNRESET", "ECONNREFUSED", "ETIMEDOUT", "EAI_AGAIN", "UND_ERR_SOCKET", "UND_ERR_CONNECT_TIMEOUT",
]);

class TemporaryRegistryError extends Error {
  constructor(message, retryAt = 0) {
    super(message);
    this.retryAt = retryAt;
  }
}

/** Convert a Retry-After delay or HTTP date to a monotonic deadline. */
function retryDeadline(header) {
  if (!header) return 0;
  const value = header.trim();
  const ms = /^\d+$/.test(value) ? Number(value) * 1000
    : value.endsWith("GMT") ? Date.parse(value) - Date.now() : NaN;
  return ms > 0 ? performance.now() + ms : 0;
}

/**
 * Retry only public reads. Before upload, require a conclusive snapshot within
 * three attempts. After upload, allow metadata and latest to propagate separately.
 */
export async function checkRegistry(release, { waitForVisibility = false } = {}) {
  const start = performance.now();
  const minutes = waitForVisibility ? visibilityMinutes : preflightMinutes;
  const deadline = start + minutes * 60_000;
  const preflight = waitForVisibility ? undefined : { published: false, latest: undefined };
  let interval = 5_000;
  let reason = "registry response exceeded the deadline";
  for (let attempt = 1; performance.now() < deadline; attempt++) {
    let retryAt = 0;
    try {
      const remaining = Math.ceil(deadline - performance.now());
      const signal = AbortSignal.timeout(Math.max(1, Math.min(10_000, remaining)));
      const state = await readRegistry(release, preflight, signal);
      if (performance.now() >= deadline) break;
      if (!waitForVisibility || state.superseded || (state.published && state.latest === release.version)) {
        return state;
      }
      reason = state.published ? "waiting for latest" : "waiting for version metadata";
    } catch (error) {
      if (!(error instanceof TemporaryRegistryError) || (!waitForVisibility && attempt >= 3)) throw error;
      reason = error.message;
      retryAt = error.retryAt;
      if (retryAt >= deadline) throw new Error(`npm ${reason}: Retry-After exceeds the registry check deadline.`);
    }

    const now = performance.now();
    if (now >= deadline) break;
    const remaining = Math.ceil(deadline - now);
    const backoff = remaining > 1_000 ? Math.min(interval, remaining - 1_000) : remaining;
    const pause = Math.max(backoff, Math.ceil(retryAt - now));
    console.log(`npm registry: ${reason} after ${Math.floor((now - start) / 1000)}s. Waiting ${pause / 1000}s.`);
    await timers.setTimeout(pause);
    interval = Math.min(interval * 2, 30_000);
  }
  throw new Error(`Registry check for ${release.packageName}@${release.version} timed out after ${minutes} minutes (${reason}). Check the version and latest tag before retrying.`);
}

/** Keep successful observations even when the other endpoint requires another attempt. */
function recordPreflight(preflight, [version, tags]) {
  if (version.status === "fulfilled") {
    if (preflight.published && !version.value) {
      throw new Error("Inconsistent npm preflight: a previously verified version disappeared. Check the registry before publishing.");
    }
    preflight.published = version.value;
  }
  if (tags.status === "fulfilled") {
    if (preflight.latest && semver.lt(tags.value, preflight.latest)) {
      throw new Error(`Inconsistent npm preflight: latest moved backwards from ${preflight.latest} to ${tags.value}. Check the registry before publishing.`);
    }
    preflight.latest = tags.value;
  }
}

async function readRegistry({ packageName, version, integrity }, preflight, signal) {
  const waitForVisibility = !preflight;
  const name = encodeURIComponent(packageName);
  async function request(url, label, allowMissing) {
    const response = await fetch(url, {
      headers: { accept: "application/json" },
      cache: "no-store",
      redirect: "error",
      signal,
    });
    if (response.ok) return response.json();
    const { status } = response;
    const message = `${label} lookup failed with HTTP ${status}`;
    const retryAt = retryDeadline(response.headers.get("retry-after"));
    await response.body?.cancel().catch(() => {});
    if (status === 404 && allowMissing) return undefined;
    if ([408, 429, 500, 502, 503, 504].includes(status)) {
      throw new TemporaryRegistryError(message, retryAt);
    }
    throw new Error(`npm ${message}.`);
  }

  async function readVersion() {
    const metadata = await request(`${registry}/${name}/${version}`, "version", true);
    if (metadata === undefined) return false;
    if (metadata?.name !== packageName || metadata.version !== version || metadata.dist?.integrity !== integrity) {
      throw new Error("This version already exists with different or unverifiable archive integrity. Use a new version for changed content.");
    }
    return true;
  }

  async function readLatest() {
    const tags = await request(`${registry}/-/package/${name}/dist-tags`, "dist-tag", waitForVisibility);
    if (tags === undefined) return undefined;
    if (!tags || typeof tags !== "object" || Array.isArray(tags)) throw new Error("The registry returned invalid dist-tags.");
    if (tags.latest === undefined && waitForVisibility) return undefined;
    if (typeof tags.latest !== "string" || !semver.valid(tags.latest)) {
      throw new Error("The registry returned a missing or invalid latest tag.");
    }
    return tags.latest;
  }

  // Validate both responses before deciding to retry. A 503 must never hide a
  // forbidden request or an existing version with a different archive.
  const results = await Promise.allSettled([readVersion(), readLatest()]);
  let retry;
  for (const result of results) {
    if (result.status === "fulfilled") continue;
    const error = result.reason;
    if (error instanceof TemporaryRegistryError) {
      if (!retry || error.retryAt > retry.retryAt) retry = error;
    } else if (error.name === "TimeoutError" || transientCodes.has(error.cause?.code)) {
      retry ??= new TemporaryRegistryError(error.message);
    } else {
      throw error;
    }
  }
  if (preflight) recordPreflight(preflight, results);
  if (retry) throw retry;
  const [published, latest] = results.map(result => result.value);
  return { published, latest, superseded: latest !== undefined && semver.gt(latest, version) };
}

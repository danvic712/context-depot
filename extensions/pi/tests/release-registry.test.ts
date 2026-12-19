import assert from "node:assert/strict";
import { test, type TestContext } from "node:test";
import timers from "node:timers/promises";
import { publishRelease } from "../scripts/publish-release.mjs";
import { checkRegistry } from "../scripts/release-registry.mjs";

const release = { packageName: "@example/test", version: "1.0.1", integrity: "sha512-example" };
const visible = { name: release.packageName, version: release.version, dist: { integrity: release.integrity } };
const waiting = { waitForVisibility: true };

function simulate(t: TestContext, lookup: (elapsed: number, tags: boolean) => Response) {
  let elapsed = 0;
  const pauses: number[] = [];
  t.mock.method(performance, "now", () => elapsed);
  t.mock.method(timers, "setTimeout", async (ms: number) => {
    elapsed += ms;
    pauses.push(ms);
  });
  t.mock.method(console, "log", () => {});
  t.mock.method(globalThis, "fetch", async (url: string) => lookup(elapsed, url.endsWith("/dist-tags")));
  return pauses;
}

test("version and latest propagate independently beyond the old three-minute timeout", async (t) => {
  let observedLag = false;
  const pauses = simulate(t, (ms, tags) => {
    if (tags) {
      if (ms >= 307_000 && ms < 350_000) observedLag = true;
      return Response.json({ latest: ms < 350_000 ? "1.0.0" : release.version });
    }
    return ms < 307_000 ? new Response(null, { status: 404 }) : Response.json(visible);
  });
  const result = await checkRegistry(release, waiting);
  assert.ok(observedLag);
  assert.equal(result.latest, release.version);
  assert.equal(result.published, true);
  assert.deepEqual(pauses.slice(0, 4), [5000, 10000, 20000, 30000]);
  assert.ok(pauses.every((ms) => ms <= 30000));
});

test("preflight retries a connection reset and rate limiting before confirming absence", async (t) => {
  const pauses = simulate(t, (ms, tags) => {
    if (tags) return Response.json({ latest: "1.0.0" });
    if (!ms) throw new TypeError("fetch failed", { cause: { code: "ECONNRESET" } });
    return new Response(null, { status: ms === 5000 ? 429 : 404 });
  });
  assert.equal((await checkRegistry(release)).published, false);
  assert.deepEqual(pauses, [5000, 10000]);
});

test("preflight fails closed after three unavailable responses", async (t) => {
  const pauses = simulate(t, () => new Response(null, { status: 503 }));
  await assert.rejects(checkRegistry(release), /503/);
  assert.deepEqual(pauses, [5000, 10000]);
});

test("post-publish timeouts stop at ten minutes", async (t) => {
  const pauses = simulate(t, () => { throw new DOMException("timeout", "TimeoutError"); });
  await assert.rejects(checkRegistry(release, waiting), /timed out after 10 minutes/);
  assert.equal(pauses.reduce((sum, ms) => sum + ms, 0), 600_000);
});

test("a different archive fails immediately even when latest matches", async (t) => {
  const pauses = simulate(t, (_, tags) => Response.json(tags
    ? { latest: release.version }
    : { ...visible, dist: { integrity: "sha512-other" } }));
  await assert.rejects(checkRegistry(release, waiting), /archive integrity/);
  assert.deepEqual(pauses, []);
});

test("authorization errors are never retried", async (t) => {
  const pauses = simulate(t, () => new Response(null, { status: 403 }));
  await assert.rejects(checkRegistry(release, waiting), /403/);
  assert.deepEqual(pauses, []);
});

test("a newer latest ends polling without changing the tag", async (t) => {
  const pauses = simulate(t, (_, tags) => Response.json(tags ? { latest: "1.1.0" } : visible));
  assert.equal((await checkRegistry(release, waiting)).superseded, true);
  assert.deepEqual(pauses, []);
});

const oidc = { ACTIONS_ID_TOKEN_REQUEST_URL: "https://example.invalid", ACTIONS_ID_TOKEN_REQUEST_TOKEN: "mock" };
const absent = () => new Response(null, { status: 404 });
const oldTag = () => Response.json({ latest: "1.0.0" });
const busy = () => new Response(null, { status: 503 });

for (const [label, lookup, expected] of [
  ["forbidden version and busy tags", (tags: boolean) => tags ? busy() : new Response(null, { status: 403 }), /403/],
  ["busy version and forbidden tags", (tags: boolean) => tags ? new Response(null, { status: 401 }) : busy(), /401/],
  ["wrong archive and busy tags", (tags: boolean) => tags ? busy() : Response.json({ ...visible, dist: {} }), /archive integrity/],
  ["missing latest", (tags: boolean) => tags ? Response.json({}) : absent(), /latest tag/],
  ["wrong archive", (tags: boolean) => tags ? oldTag() : Response.json({ ...visible, dist: {} }), /archive integrity/],
] as const) {
  test(`preflight stops immediately without upload on ${label}`, async (t) => {
    const upload = t.mock.fn();
    const pauses = simulate(t, (_, tags) => lookup(tags));
    await assert.rejects(publishRelease(release, oidc, upload), expected);
    assert.equal(upload.mock.callCount(), 0);
    assert.deepEqual(pauses, []);
  });
}

test("publishing requires both OIDC variables", async (t) => {
  const upload = t.mock.fn();
  simulate(t, (_, tags) => tags ? oldTag() : absent());
  for (const key of Object.keys(oidc)) {
    await assert.rejects(publishRelease(release, { ...oidc, [key]: "" }, upload), /OIDC/);
  }
  assert.equal(upload.mock.callCount(), 0);
});

for (const latest of [release.version, "1.1.0"]) {
  test(`rerun with latest ${latest} exits after the first verified snapshot`, async (t) => {
    const upload = t.mock.fn();
    let reads = 0;
    simulate(t, (_, tags) => {
      reads++;
      return Response.json(tags ? { latest } : visible);
    });
    const result = await publishRelease(release, {}, upload);
    assert.match(result, latest === release.version ? /Verified/ : /Skipped/);
    assert.equal(reads, 2);
    assert.equal(upload.mock.callCount(), 0);
  });
}

test("only registry reads are retried while latest propagates", async (t) => {
  const upload = t.mock.fn();
  const pauses = simulate(t, (ms, tags) => {
    if (!upload.mock.callCount()) return tags ? oldTag() : absent();
    if (!ms) return busy();
    if (tags) return Response.json(ms < 15000 ? {} : { latest: release.version });
    return Response.json(visible);
  });
  assert.match(await publishRelease(release, oidc, upload), /Published/);
  assert.equal(upload.mock.callCount(), 1);
  assert.deepEqual(pauses, [5000, 10000]);
});

test("visibility timeout never repeats the upload", async (t) => {
  const upload = t.mock.fn();
  simulate(t, (_, tags) => tags ? oldTag() : absent());
  await assert.rejects(publishRelease(release, oidc, upload), /timed out/);
  assert.equal(upload.mock.callCount(), 1);
});

for (const [versionDelay, tagDelay] of [[45, 30], [30, 45]]) {
  test(`preflight respects Retry-After for version ${versionDelay}s and tags ${tagDelay}s`, async (t) => {
    const start = Date.UTC(2026, 0, 1);
    t.mock.method(Date, "now", () => start);
    const pauses = simulate(t, (ms, tags) => {
      if (ms) return tags ? oldTag() : absent();
      const value = tags ? String(tagDelay) : new Date(start + versionDelay * 1000).toUTCString();
      return new Response(null, { status: 429, headers: { "Retry-After": value } });
    });
    await checkRegistry(release);
    assert.deepEqual(pauses, [45000]);
  });
}

for (const [label, first] of [
  ["verified version", (tags: boolean) => tags ? busy() : Response.json(visible)],
  ["matching latest", (tags: boolean) => tags ? Response.json({ latest: release.version }) : busy()],
  ["newer latest", (tags: boolean) => tags ? Response.json({ latest: "1.1.0" }) : busy()],
] as const) {
  test(`preflight refuses to upload if a retry contradicts a ${label}`, async (t) => {
    const upload = t.mock.fn();
    const pauses = simulate(t, (ms, tags) => {
      if (!ms) return first(tags);
      return tags ? oldTag() : absent();
    });
    await assert.rejects(publishRelease(release, oidc, upload), /inconsistent/i);
    assert.equal(upload.mock.callCount(), 0);
    assert.deepEqual(pauses, [5000]);
  });
}

test("preflight retains evidence across a second incomplete snapshot", async (t) => {
  const upload = t.mock.fn();
  const pauses = simulate(t, (ms, tags) => {
    if (!ms) return tags ? busy() : Response.json(visible);
    if (ms === 5000) return tags ? oldTag() : busy();
    return tags ? oldTag() : absent();
  });
  await assert.rejects(publishRelease(release, oidc, upload), /inconsistent/i);
  assert.equal(upload.mock.callCount(), 0);
  assert.deepEqual(pauses, [5000, 10000]);
});

test("a consistent retry can verify an existing archive without uploading", async (t) => {
  const upload = t.mock.fn();
  simulate(t, (ms, tags) => {
    if (!tags) return Response.json(visible);
    return ms ? Response.json({ latest: release.version }) : busy();
  });
  assert.match(await publishRelease(release, oidc, upload), /Verified/);
  assert.equal(upload.mock.callCount(), 0);
});

test("preflight limits cumulative Retry-After waits to two minutes", async (t) => {
  const upload = t.mock.fn();
  const pauses = simulate(t, () => new Response(null, { status: 429, headers: { "Retry-After": "65" } }));
  await assert.rejects(publishRelease(release, oidc, upload), /Retry-After exceeds/);
  assert.deepEqual(pauses, [65000]);
  assert.equal(upload.mock.callCount(), 0);
});

test("post-upload verification still accepts waits longer than two minutes", async (t) => {
  const pauses = simulate(t, (ms, tags) => {
    if (!ms) return new Response(null, { status: 429, headers: { "Retry-After": "180" } });
    return Response.json(tags ? { latest: release.version } : visible);
  });
  await checkRegistry(release, waiting);
  assert.deepEqual(pauses, [180000]);
});

test("a rate limit beyond the deadline stops without an early retry", async (t) => {
  const pauses = simulate(t, () => new Response(null, { status: 429, headers: { "Retry-After": "900" } }));
  await assert.rejects(checkRegistry(release, waiting), /Retry-After exceeds/);
  assert.deepEqual(pauses, []);
});

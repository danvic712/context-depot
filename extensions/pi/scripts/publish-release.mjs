import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { appendFile, readFile } from "node:fs/promises";
import { setTimeout as delay } from "node:timers/promises";
import semver from "semver";

const packageName = "@danvic712/pi-context-depot";
const registry = "https://registry.npmjs.org";
const registryName = encodeURIComponent(packageName);
const versionUrl = (version) => `${registry}/${registryName}/${version}`;
const tagsUrl = `${registry}/-/package/${registryName}/dist-tags`;
const packageUrl = `https://www.npmjs.com/package/${packageName}`;
const archive = process.argv[2];
const revision = process.env.GITHUB_SHA;
let version;

try {
  const manifest = await readJson("../package.json");
  const lock = await readJson("../package-lock.json");
  if (
    manifest.name !== packageName ||
    typeof manifest.version !== "string" ||
    semver.valid(manifest.version) !== manifest.version ||
    semver.prerelease(manifest.version) !== null
  ) {
    throw new Error(`Expected a stable version of ${packageName}.`);
  }
  version = manifest.version;
  if (lock.packages?.[""]?.name !== packageName || lock.packages[""].version !== version) {
    throw new Error("The package manifest and lockfile disagree.");
  }
  if (!archive || !/^[a-f0-9]{40}$/.test(revision ?? "")) {
    throw new Error("The publish step requires a built archive and the GitHub commit SHA.");
  }
  const integrity = `sha512-${createHash("sha512").update(await readFile(archive)).digest("base64")}`;

  const current = await readRegistry();
  if (current.superseded) {
    await report(`Skipped. latest already points to ${current.latest}.`);
  } else {
    let result;
    if (!current.published) {
      if (current.latest === version) {
        throw new Error("latest references this version, but its metadata is not visible yet. Retry verification later.");
      }
      runNpm(["publish", archive, "--access", "public", "--tag", "latest"]);
      result = "Published to latest.";
    } else if (current.latest !== version) {
      throw new Error("The matching version is already published, but latest points elsewhere. Check the registry tag before retrying.");
    } else {
      result = "Verified existing archive and latest tag.";
    }

    // A successful npm publish can take several minutes to become public.
    for (let attempt = 0; attempt < 36; attempt++) {
      if (attempt > 0) await delay(5_000);
      const verified = await readRegistry(true);
      if (verified.superseded) {
        result = `latest now points to newer version ${verified.latest}.`;
        break;
      }
      if (verified.published && verified.latest === version) break;
      if (attempt === 35) {
        throw new Error(`npm accepted or already has ${packageName}@${version}, but public confirmation timed out. Check the version and latest tag before retrying.`);
      }
    }
    await report(result);
  }

  async function readRegistry(waitingForVisibility = false) {
    const [versionResponse, tagsResponse] = await Promise.all([
      fetchRegistry(versionUrl(version)),
      fetchRegistry(tagsUrl),
    ]);
    const published = versionResponse.ok;
    if (!published && versionResponse.status !== 404) {
      throw new Error(`npm version lookup failed with HTTP ${versionResponse.status}.`);
    }
    if (published) {
      const metadata = await versionResponse.json();
      if (metadata?.name !== packageName || metadata.version !== version || metadata.dist?.integrity !== integrity) {
        throw new Error("This version already exists with different or unverifiable archive integrity. Use a new version for changed content.");
      }
    }

    if (!tagsResponse.ok) {
      if (tagsResponse.status === 401 || tagsResponse.status === 404) {
        if (waitingForVisibility) return { published, superseded: false };
        // npm can return 401 for the dist-tags of a package that has never been published.
        if (!published && (await fetchRegistry(`${registry}/${registryName}`)).status === 404) {
          return { published: false, superseded: false };
        }
      }
      throw new Error(`npm dist-tag lookup failed with HTTP ${tagsResponse.status}.`);
    }

    const tags = await tagsResponse.json();
    if (!isRecord(tags)) throw new Error("The registry returned invalid dist-tags.");
    const latest = tags.latest;
    if (latest !== undefined && (typeof latest !== "string" || !semver.valid(latest))) {
      throw new Error("The registry returned an invalid latest tag.");
    }

    return { published, latest, superseded: latest !== undefined && semver.gt(latest, version) };
  }
} catch (error) {
  await report(`Failed. ${error.message}`);
  process.exitCode = 1;
}

function readJson(path) {
  return readFile(new URL(path, import.meta.url), "utf8").then(JSON.parse);
}

function fetchRegistry(url) {
  return fetch(url, {
    headers: { accept: "application/json" },
    cache: "no-store",
    redirect: "error",
    signal: AbortSignal.timeout(10_000),
  });
}

function runNpm(args) {
  execFileSync("npm", [...args, "--registry", registry], { stdio: "inherit" });
}

function isRecord(value) {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}

async function report(result) {
  console.log(result);
  if (!process.env.GITHUB_STEP_SUMMARY) return;
  await appendFile(process.env.GITHUB_STEP_SUMMARY, [
    "### npm release",
    "",
    `- Package: [${packageName}](${packageUrl})`,
    `- Version: ${version ?? "unresolved"}`,
    `- Commit: ${revision ?? "unresolved"}`,
    `- Result: ${result}`,
    "",
    "",
  ].join("\n"));
}

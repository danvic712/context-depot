import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { appendFile, readFile } from "node:fs/promises";
import { setTimeout as delay } from "node:timers/promises";
import semver from "semver";

const packageName = "@danvic712/pi-context-depot";
const registry = "https://registry.npmjs.org";
const metadataUrl = `${registry}/${encodeURIComponent(packageName)}`;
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
      runNpm(["publish", archive, "--access", "public", "--tag", "latest"]);
      result = "Published to latest.";
    } else if (current.latest !== version) {
      throw new Error("The matching version is already published, but latest points elsewhere. Check the registry tag before retrying.");
    } else {
      result = "Verified existing archive and latest tag.";
    }

    for (let attempt = 0; attempt < 5; attempt++) {
      if (attempt > 0) await delay(3_000);
      const verified = await readRegistry();
      if (verified.superseded) {
        result = `latest now points to newer version ${verified.latest}.`;
        break;
      }
      if (verified.published && verified.latest === version) break;
      if (attempt === 4) throw new Error("The registry did not confirm the version, integrity and latest tag.");
    }
    await report(result);
  }

  async function readRegistry() {
    const response = await fetch(metadataUrl, {
      cache: "no-store",
      redirect: "error",
      signal: AbortSignal.timeout(10_000),
    });
    if (response.status === 404) return { published: false, superseded: false };
    if (!response.ok) throw new Error(`npm registry lookup failed with HTTP ${response.status}.`);

    const metadata = await response.json();
    if (metadata?.name !== packageName || !isRecord(metadata.versions) || !isRecord(metadata["dist-tags"])) {
      throw new Error("The registry returned invalid package metadata.");
    }

    const published = Object.hasOwn(metadata.versions, version);
    if (published && metadata.versions[version]?.dist?.integrity !== integrity) {
      throw new Error("This version already exists with different or unverifiable archive integrity. Use a new version for changed content.");
    }

    const latest = metadata["dist-tags"].latest;
    if (latest !== undefined && (typeof latest !== "string" || !semver.valid(latest) || !Object.hasOwn(metadata.versions, latest))) {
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

import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { appendFile, readFile } from "node:fs/promises";
import { checkRegistry, registry } from "./release-registry.mjs";
import semver from "semver";

const packageName = "@danvic712/pi-context-depot";
const packageUrl = `https://www.npmjs.com/package/${packageName}`;
const archive = process.argv[2];
const revision = process.env.GITHUB_SHA;
let version;

async function main() {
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

  const result = await publishRelease({ packageName, version, integrity }, process.env, () =>
    runNpm(["publish", archive, "--access", "public", "--tag", "latest"]));
  await report(result);
}

if (import.meta.main) {
  try {
    await main();
  } catch (error) {
    await report(`Failed. ${error.message}`);
    process.exitCode = 1;
  }
}

/** Verify a previously built archive and invoke the upload callback at most once, with GitHub OIDC available. */
export async function publishRelease(release, env, upload) {
  const current = await checkRegistry(release);
  if (current.superseded) return `Skipped. latest already points to ${current.latest}.`;
  if (current.published) {
    if (current.latest !== release.version) {
      throw new Error("The matching version is already published, but latest points elsewhere. Check the registry tag before retrying.");
    }
    return "Verified existing archive and latest tag.";
  }
  if (current.latest === release.version) {
    throw new Error("latest references this version, but its metadata is not visible yet. Retry verification later.");
  }
  if (!env.ACTIONS_ID_TOKEN_REQUEST_URL || !env.ACTIONS_ID_TOKEN_REQUEST_TOKEN) {
    throw new Error("Publishing requires GitHub Actions OIDC. Check the job's id-token: write permission.");
  }
  await upload();
  const verified = await checkRegistry(release, { waitForVisibility: true });
  return verified.superseded ? `latest now points to newer version ${verified.latest}.` : "Published to latest.";
}

function readJson(path) {
  return readFile(new URL(path, import.meta.url), "utf8").then(JSON.parse);
}

function runNpm(args) {
  execFileSync("npm", [...args, "--registry", registry], { stdio: "inherit" });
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

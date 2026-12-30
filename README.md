# ContextDepot

[![Release](https://img.shields.io/github/v/release/danvic712/context-depot?include_prereleases&sort=semver&style=flat)](https://github.com/danvic712/context-depot/releases) [![npm pi-context-depot](https://img.shields.io/npm/v/@danvic712/pi-context-depot?label=pi-context-depot&style=flat)](https://www.npmjs.com/package/@danvic712/pi-context-depot) [![Build and test](https://img.shields.io/github/actions/workflow/status/danvic712/context-depot/build-and-test.yml?branch=main&label=build%20and%20test&style=flat)](https://github.com/danvic712/context-depot/actions/workflows/build-and-test.yml?query=branch%3Amain) [![Docker image build and publish](https://img.shields.io/github/actions/workflow/status/danvic712/context-depot/release-container.yml?event=release&label=docker%20image%20build%20and%20publish&style=flat)](https://github.com/danvic712/context-depot/actions/workflows/release-container.yml) [![Docker Hub pulls](https://img.shields.io/docker/pulls/danvic712/context-depot?style=flat)](https://hub.docker.com/r/danvic712/context-depot/tags) [![License](https://img.shields.io/github/license/danvic712/context-depot?style=flat)](https://github.com/danvic712/context-depot/blob/main/LICENSE)

[English](README.md) · [简体中文](README.zh-CN.md)

ContextDepot gives your AI assistants a shared place to keep knowledge. Save facts, preferences, decisions and Markdown documents, then reuse them in another task or conversation. Connect an assistant through MCP (Model Context Protocol); use the web interface to browse, search and manage what you keep.

This guide walks you through deployment, connecting an assistant, and saving your first piece of knowledge. You can also enable [Session Memory](#optional-enable-session-memory) for Codex, Pi, or ThinkRail.

## Before you start

- **To deploy:** Docker and Docker Compose. The application image includes the web interface and runtime; no separate .NET or Bun installation is needed.
- **To connect an assistant:** a client that supports MCP over Streamable HTTP.
- **To search:** keyword search works without a model. Add a search (Embedding) model under **Settings → Model services** to search by meaning.

A **space** groups knowledge by project or topic; MCP tools call it a **Workspace**. Save short facts or decisions as **context**, and longer notes as **Markdown documents**. An **access key** controls which spaces a connected app can use.

## 1. Start ContextDepot

### Recommended: Docker Compose

Use [docker-compose.yaml](docker-compose.yaml) and [.env.example](.env.example) from the repository root, or copy both into a deployment directory. In that directory, create your configuration:

```sh
cp .env.example .env
```

Edit `.env` and set `POSTGRES_PASSWORD` to a long, randomly generated password containing only letters and numbers. Adjust these optional values if needed:

| Variable | Default | Purpose |
| --- | --- | --- |
| `CONTEXTDEPOT_VERSION` | `latest` | Application image tag; use a published release tag to pin a version |
| `HTTP_PORT` | `8080` | Web interface and MCP port |
| `DATA_DIR` | `./data` | Persistent data directory |

Start the services:

```sh
docker compose up -d --wait
```

Compose starts PostgreSQL 17, enables pgvector, and starts ContextDepot. The `database-init` container exits once initialization is complete; this is expected. ContextDepot creates its database tables on startup.

Open **http://localhost:8080** on the deployment machine, or use your configured `HTTP_PORT`.

**Connecting from another device?** Compose binds the port to loopback by default. Use an HTTPS reverse proxy, or change the application's port mapping to `"${HTTP_PORT:-8080}:8080"` to expose it on the server's network interfaces. Protect access to the web interface; MCP access keys do not replace deployment-level protection. Use the same reachable base address for the web interface and `/mcp`.

### Alternative: use an existing PostgreSQL database

Prepare PostgreSQL 17 with pgvector and a database user allowed to create the application's tables. Enable the extension in that database:

```sql
CREATE EXTENSION IF NOT EXISTS vector;
```

Replace the database placeholders below. The database host must be reachable from the container; change port `5432` if needed. Run this from your deployment directory:

```sh
mkdir -p data/context-depot

docker run -d \
  --name context-depot \
  --restart unless-stopped \
  --publish 8080:8080 \
  --env ASPNETCORE_ENVIRONMENT=Production \
  --env 'ConnectionStrings__ContextDepot=Host=<DB_HOST>;Port=5432;Database=<DB_NAME>;Username=<DB_USER>;Password=<DB_PASSWORD>' \
  --mount "type=bind,source=$(pwd)/data/context-depot,target=/var/lib/context-depot" \
  --log-driver local \
  --log-opt max-size=10m \
  --log-opt max-file=3 \
  danvic712/context-depot:latest
```

This command exposes port `8080` on the server's network interfaces. Apply the same access protection described above. Change the first port in `--publish 8080:8080` if needed, and replace `latest` with a published release tag to pin a version.

### Optional: export system telemetry

**Settings → System telemetry** can send traces and metrics to an HTTPS Collector. Local MCP activity records are independent of export.

## 2. Complete the first-run guide

1. **Create a space.** Choose a recognizable name and identifier, such as `my-project`. Describe what you plan to keep there.
2. **Set up search, or skip it.** A search model enables semantic search. You can add one later under **Settings → Model services**; keyword search is available without it.
3. **Connect apps.** Create an access key and name it after the app you want to connect. Save the full key when it appears; it is shown only once. You can also create keys later under **Settings → Access keys**.
4. **Review and start.** Check your choices, then select **Save and get started**.

The guide saves all settings at the last step. Keep the page open without refreshing until you finish.

## 3. Connect your assistant

For automatic Session Memory, [choose the setup for your host](#optional-enable-session-memory). To set up the connection with a local assistant, use the [Codex prompt](#copy-the-codex-setup-prompt) or the [Pi and ThinkRail prompt](#copy-the-pi-or-thinkrail-setup-prompt).

Open a `session_capture` entry in **Activity → Tool calls** for processing progress, created or reused counts and reasons for exclusions. With activity collection enabled, new calls retain a redacted result locally with the activity record after temporary messages expire. Earlier calls are not backfilled. **Activity → Session capture** groups visible rounds within retention. It cannot show undelivered messages. Revoking the key or its original workspace grant hides the corresponding results.

The **Activity** page shows the MCP sender declared by `X-ContextDepot-Agent`: `codex`, `pi`, or `thinkrail` in the examples below. It does not identify a model or grant access. Missing or invalid values appear as Unknown. Turn off **Collect activity records** in **Settings** to stop local recording; existing records remain available. The Pi and ThinkRail extension sends background capture separately from ordinary MCP calls.

In your client's MCP settings, select **Streamable HTTP** and enter:

- **Server URL:** your ContextDepot address followed by `/mcp`, for example `https://context-depot.example.com/mcp`.
- **Request header:** `X-ContextDepot-Key`, with your access key as its value. ContextDepot does not use Bearer authorization.

Use `http://localhost:8080/mcp` only when the client runs on the deployment machine. For a remote client, use an address it can reach and HTTPS for network connections.

For clients using an `mcpServers` configuration:

```json
{
  "mcpServers": {
    "context-depot": {
      "url": "https://context-depot.example.com/mcp",
      "headers": {
        "X-ContextDepot-Key": "<YOUR_ACCESS_KEY>"
      }
    }
  }
}
```

Replace the URL and `<YOUR_ACCESS_KEY>`. Client formats differ; adapt the example to your client and keep credentials out of version control.

In **Settings → Access keys**, grant this key access to your space. Allowing an app to create spaces automatically grants access only to spaces created with that key—not to existing spaces or spaces created elsewhere.

### Optional: install the ContextDepot Skill

The [Skill](skills/context-depot/SKILL.md) guides compatible assistants through retrieval and saving. Configure MCP first, then install with Node.js and [the skills CLI](https://github.com/vercel-labs/skills):

```sh
npx skills add danvic712/context-depot --skill context-depot --global
```

Select only the assistant you are using. `--global` makes the Skill available across its projects. From a local checkout, replace `danvic712/context-depot` with `./skills/context-depot`.

Installing the Skill does not grant space access or enable automatic capture. You can use the requests below as soon as your assistant can access the MCP tools.

## 4. Save your first piece of knowledge

Send this to your connected assistant, replacing `my-project` with your space identifier:

> In the `my-project` space, remember this preference: review changes before merging and explain important tradeoffs.

Open **Spaces** in ContextDepot and check that the preference appears in the intended space. Then try a new conversation:

> Before continuing work on `my-project`, retrieve the relevant preferences and decisions from ContextDepot.

For longer content, provide the text and ask:

> Save this project design as a Markdown document at `project-design.md` in the `my-project` space.

Use **Search** to find saved knowledge. The web interface lets you browse and read it; ask your connected assistant to update or archive it as your needs change.

## Optional: enable Session Memory

1. Under **Settings → Model services**, configure a **Chat model**. Add an Embedding model if you use vector search to find candidate spaces.
2. Under **Settings → Access keys**, grant the client's key access to its project spaces or parent spaces. Enable root workspace creation on the key if the client should also be able to create independent project spaces.
3. Under **Settings → Session memory**, turn on the application-wide switch. Then set up capture in your client. Use one capture workflow per turn.

| Host | Automatic capture setup |
| --- | --- |
| Codex | [Native MCP Hooks](#codex-native-mcp-hooks) |
| Pi | [ContextDepot Pi Package](#pi-and-thinkrail-extension) |
| ThinkRail | [ContextDepot extension](#pi-and-thinkrail-extension) |

### Workspace matching and recovery

Registered Pi and ThinkRail hosts can inherit a direct parent’s workspace, recover the preceding waiting turn after explicit clarification, and suggest a directory pin after repeated manual assignments. See [opt-in and removal](extensions/pi/README.md#registered-hosts-and-continuity). Two-phase Codex hooks continue to use single-turn matching or an explicit binding.

Back up the database before applying `20261228145647_WorkspaceRecovery` followed by `20261228231514_CaptureHostContinuity`. Upgrade all consumers before enabling retention. Before downgrading, disable retention and drain recovery work.

1. Open **Project association** on a workspace. Add up to 12 confirmed aliases, one per line. Description keywords aid discovery.
2. In **Settings → Session memory**, enable capture and **Keep unmatched turns for confirmation**. Choose 1–24 hours from admission, bounded by original retention. Shortening the window or turning it off clears affected waiting messages.
3. In **Activity → Session capture**, filter by **Awaiting workspace**. Expand a session, choose **Assign workspace**, select turns from one project and confirm an authorized target. Changed project metadata may enable another match attempt within budget. Refresh to verify the extraction outcome. Purged messages cannot be recovered.

For a dedicated Codex project, use the fields shown under **Project association** in both Hook inputs. Replace `workspaceMode` and add `workspace` and `expectedWorkspaceId` only on a compatible server. Use one capture owner per turn. Keep automatic mode for shared directories. See [Pi and ThinkRail mappings](extensions/pi/README.md#local-project-bindings).

### Codex native MCP Hooks

Codex sends the visible prompt, reply, and session identifiers to ContextDepot as each turn starts and ends. ContextDepot processes the completed turn and reuses a matching authorized space or, where permitted, creates a project space when the user's message supports a durable memory.

Automatic space selection is in preview. Live-model quality evaluation and end-to-end testing with an installed Codex client are still pending.

#### Copy the Codex setup prompt

Copy the full prompt into a local Codex chat on the machine you want to configure. Codex fetches the hook template directly from GitHub, so you can use the prompt without cloning ContextDepot. Automatic capture requires native [`mcp_tool` hook](https://learn.chatgpt.com/docs/hooks#configure-an-mcp-tool-hook) support. Keep `detect` if you have a connection, or enter the actual `/mcp` address for a first connection. Set the access key locally.

```text
Configure ContextDepot for Codex on this machine.
MCP address: detect (for a first connection, replace with the actual https://your-server/mcp URL)
Automatic capture scope: current project (can also be global or MCP only)

1. Find the active Codex user configuration directory (CODEX_HOME, default
   ~/.codex) and the current project root. Check the user configuration and
   the current trusted project for ContextDepot MCP and hook settings.
   Report server names, file paths, and check results. Keep credentials local.
2. Reuse a connection visible in the selected scope that matches
   the ContextDepot address. Keep its server name and X-ContextDepot-Key source.
   If the target is ambiguous or missing, ask for the server name or actual
   address. For a new connection, add [mcp_servers.<name>] to user config.toml
   with the actual url, using context-depot if that name is free. If a key
   source is missing, add this TOML line:
   env_http_headers = { "X-ContextDepot-Key" = "CONTEXTDEPOT_MCP_TOKEN" }
   If needed, explain how to make the variable available to the Codex
   process or set this header with http_headers in the private user
   config.toml. On that same connection, look for X-ContextDepot-Agent in
   http_headers and env_http_headers, ignoring case. If absent in both, merge
   "X-ContextDepot-Agent" = "codex" into http_headers. Preserve existing
   values (including empty ones), credentials, and other settings. Do not
   add a second http_headers table or add the activity label to hook inputs.
3. For MCP only, skip hook installation. Otherwise fetch the JSON template
   directly from GitHub:
   https://raw.githubusercontent.com/danvic712/context-depot/main/scripts/codex/hooks.example.json
   Merge UserPromptSubmit and Stop into
   <project-root>/.codex/hooks.json for the current project or the user's
   hooks.json for global scope. Set both server fields to the actual MCP
   server name and preserve the template inputs, including ${...}. Keep
   other hooks and skip matching entries. If old hooks would capture twice,
   the connection or hooks are disabled, or a config file fails to parse,
   identify the conflict so I can decide how to handle it.
4. Validate TOML and JSON, any installed hook targets, and the selected scope.
   Report the files changed, whether the key still needs setup, and whether
   the MCP connection is verified. Report whether the activity header was
   added or preserved, without printing its configured value. Tell me to
   restart Codex to load the configuration. For capture, direct me to Settings → Hooks in the desktop
   app or /hooks in the CLI to review and trust the rules.
   Report trust and capture as verified only when they have been checked.
```

With global hooks, all local Codex chats using that user configuration can submit conversations. Use one capture workflow per turn. Ordinary retrieval and explicit saves remain available.

#### Manual configuration reference

Configure or reuse the MCP connection in the Codex user `config.toml`. Use the reachable `/mcp` address and supply the key environment variable to the process that starts Codex.

```toml
[mcp_servers.context-depot]
url = "https://context-depot.example.com/mcp"
env_http_headers = { "X-ContextDepot-Key" = "CONTEXTDEPOT_MCP_TOKEN" }

[mcp_servers.context-depot.http_headers]
"X-ContextDepot-Agent" = "codex"
```

For a key stored in the private user `config.toml`, remove `env_http_headers` and add `"X-ContextDepot-Key" = "<YOUR_ACCESS_KEY>"` to the existing `http_headers` table. Enter the key locally and keep it out of chats, project configuration, and hook files. Merge into your existing connection instead of duplicating the table. Ordinary calls and native hooks using it share the activity header; the hook's `agent` input is separate.

Merge both entries from the [hook template on GitHub](https://github.com/danvic712/context-depot/blob/main/scripts/codex/hooks.example.json) into the chosen `hooks.json`. Both `server` fields must match the actual connection name, such as `context_depot` in an existing configuration.

When upgrading, update the server and database. Existing `session_capture` rules with `workspaceMode: "auto"` use the new behavior after the server upgrade.

#### Check the result

Restart Codex to load the configuration, then open a new chat. For project hooks, open the chat in that trusted project. Use `/mcp` to confirm that ContextDepot is connected and exposes `session_capture`. Review and trust both rules in **Settings → Hooks** in the desktop app or `/hooks` in the CLI.

State a clear decision you want to keep and include the project name. To test child space creation, also name an existing parent space. After the turn ends, search for the decision in the destination space in ContextDepot. Newly paired turns wake the background processor. A scheduled scan runs every minute to recover missed work. Check Settings → Session Memory for counts of paired turns still waiting or processing.

If you have a `receiptId` or `turnReceiptId` from the MCP result's structured content, query `session_capture_status` with one of them. `accepted` means queued. `saved` means the memory was saved. Use `context_get` with the returned Context ID to inspect the space, summary, and supporting user quote.

#### What to expect

- **Privacy:** minimal verbatim user quotes remain with saved knowledge long-term, even after temporary conversation bodies expire. Enable capture only with consent for that retention. Sensitive-data detection cannot guarantee that all sensitive content is excluded.
- **Connection limits:** Hooks require an already-connected MCP server. They add no reconnect, retry or offline replay; a failed call can lose a message. The example uses a five-second active execution timeout and does not guarantee exactly-once delivery.
- **Repeated replies:** repeated Stop events are deduplicated. The first accepted assistant body is kept; a changed later body conflicts rather than replacing it. Do not assume the final revision was captured.
- **Turning it off:** new sessions and captures stop, and unclaimed work pauses. Work already claimed may finish. Saved memories remain; retention deadlines still run. Re-enabling resumes only unexpired work.
- **Existing deployments:** enable capture in the UI even if you previously used `AgentSessions__Enabled`; that environment variable no longer controls it. The current instance applies this switch without restarting. Scheduled configuration refreshes run every minute; run only one application instance.

For managed session lifecycle, recall and status tools instead of native Hooks, see the [Skill's Session Memory instructions](skills/context-depot/SKILL.md#session-memory). Use one capture workflow per turn.

### Pi and ThinkRail extension

The ContextDepot extension submits eligible turns from standalone Pi’s interactive TUI or ThinkRail’s main chat in the background. It sends the visible prompt and final reply with session identifiers, not hidden reasoning, tool arguments or results, or attachments. ContextDepot matches the turn to an authorized workspace and extracts durable knowledge. The npm package also includes the ContextDepot skill for on-demand recall and saving.

**Compatibility:** Background capture in extension `0.1.4` and later needs a server that supports MCP `2026-07-28`. Upgrade the server first. In ThinkRail, extension `0.1.5` and later needs extension API `1.1`, supported by stable ThinkRail `v0.6.2`. If your ThinkRail only supports API `1.0`, upgrade it or stay on extension `0.1.4`. The ThinkRail API requirement does not apply to standalone Pi.

- **Pi:** run `pi install npm:@danvic712/pi-context-depot@latest`.
- **ThinkRail:** open **Settings → Extensions & skills → Install package…**, enter `npm:@danvic712/pi-context-depot@latest`, then enable **ContextDepot Session Memory**.

`@latest` installs the latest published npm release. To pin an installation, replace `latest` with a published version number. Remove any old local extension entry before switching to npm, and keep one copy of the skill.

Automatic capture needs exactly one enabled entry in the host’s user-level `mcp.json` that declares a resolvable `X-ContextDepot-Key` header and exposes `session_capture`. The extension opens its own connection; it does not reuse the host’s authenticated connection. Make the key’s environment variable available to the host process. `!command` headers, OAuth, and host sign-in credentials are not supported for background capture. See [connection requirements and how to stop capture](extensions/pi/README.md#automatic-activation).

Background capture requests default to the source `pi` or `thinkrail` unless a source header is already configured. Ordinary MCP calls are sent by the host; use the prompt below to configure their connection or label their source separately.

#### Copy the Pi or ThinkRail setup prompt

Paste this into a local chat in the host you want to configure. Replace the two placeholders. If the host runs on another machine, run it there. This configures ordinary MCP calls; it does not install the extension or enable Session Memory.

```text
Configure the ContextDepot MCP connection on this machine.
Sending host: <Pi or ThinkRail>
ContextDepot address: <existing connection or actual https://your-server/mcp>

1. Identify the selected host's effective MCP configuration, including any
   trusted project override, and confirm its ContextDepot endpoint. Do not
   identify it by server alias alone. Ask if the host, endpoint, active entry,
   or whether the entry is shared is unclear. Do not print credentials.
2. Reuse the matching entry and its key source. For a new connection, add a
   Streamable HTTP entry to the selected host's user-level mcp.json with the
   supplied URL and a header named X-ContextDepot-Key referencing
   ${CONTEXTDEPOT_MCP_TOKEN}. Tell me how to make that variable available to
   the host process; do not request the key in chat. Do not change trust,
   enabled state, tool exposure, or other servers.
3. If the connection entry is exclusive to the selected host and its headers
   do not already declare X-ContextDepot-Agent (ignoring case), add that
   header with value pi for standalone Pi or thinkrail for ThinkRail. When
   a Codex model runs inside ThinkRail, use thinkrail if ThinkRail sends the
   requests. Preserve any explicit value, including an empty value. If the
   same entry is shared by both hosts, do not write a fixed source; explain
   that I need distinct configurations to distinguish ordinary calls.
4. Validate the JSON and report only what changed and what still needs
   approval or verification. Tell me how to reload and make a read-only call
   to check its source on the ContextDepot **Activity** page, if activity records are enabled.
```

#### Verify capture

After changing the configuration, restart the host and finish a turn with a clear project decision. Check **Activity → Session capture** in ContextDepot. If you have a `turnReceiptId`, you can also call `session_capture_status` on the original connection. `accepted` means the turn was queued, not that knowledge was saved. `workspace_no_match` means no workspace matched, not that the connection failed.

### Understand a capture result

Use `session_capture_status` to check `processingStage` and, when available, `candidateResults`. A turn can create one entry and skip another. `reused` means an equivalent entry already exists. `rejected` means validation failed. `skipped` with `conflict` or `supersedes` leaves the previous value unchanged. Inspect the current knowledge before requesting an explicit correction. Incomplete or unavailable semantic coverage can cause conservative skips.

The CaptureQuality migration adds indexes and a revision trigger. Back up before upgrading and allow time for indexing. New turns can use an extra verification request and a batch embedding request within the existing budget. Finish outstanding v2 plans with a compatible server before downgrading.

## Review knowledge

Open **Knowledge review** from the home page, flag a record from search or its reader, or scan one workspace for likely duplicates and conflicts. Preview changes before confirming. Replacing a record keeps its previous version in history.

Capture evidence is off by default. On a trusted management deployment, turn on **Settings → Session Memory → Show capture evidence in Knowledge Review** to queue eligible new conflicts. Access to excerpts remains subject to retention and the source key’s workspace permissions. Turning this off hides those issues and excerpts. Manual reports and scans remain available.

No manual fingerprint key configuration is required. The database migration defaults access to off. On first startup, the server generates a random key and stores it encrypted. Both settings are read from the database. If you see “Evidence unavailable”, check the review settings and the Data Protection key ring. Existing ciphertext is never automatically replaced. You can still revoke access and use session memory.

**Upgrade and rollback**　Back up the database and Data Protection key ring together. Older servers reject the new settings. To return to the previous review version, stop the server, keep a current backup and use the newer migration tooling to roll the database back to `20261212054331_KnowledgeReview` before starting the older server. This removes the two settings and preserves review records. When upgrading again, restore the original encrypted key and matching key ring from backup to preserve issue fingerprints.

## Background processing

Run **one application instance**. Session capture recovery, knowledge review, index repair, application settings refresh and inference refresh use Hangfire.InMemory in the same process, once per minute. A category skips overlapping invocations rather than running concurrently with itself. Capture throughput is bounded by the existing per-cycle limits; changes may take multiple minute cycles to reach all background tasks.

Hangfire definitions, queued jobs and execution history are held only in memory. Restarting clears them and registers the schedules again; the next cycle scans the existing business queues in PostgreSQL. Interrupted business work may wait for its lease to expire. Missed minutes are not replayed. PostgreSQL remains required for business data, but no Hangfire schema or additional database permissions are needed. There is no Hangfire Dashboard.

When upgrading, stop the old application process before starting the new one. The startup migration deletes the obsolete `IndexRepair:PollIntervalSeconds` database setting. The application ignores `ContextDepot:IndexRepair:PollIntervalSeconds` in JSON and `ContextDepot__IndexRepair__PollIntervalSeconds` in the environment; neither affects scheduling or needs to be removed before startup. The old `AgentSessions:PollIntervalSeconds` / `AgentSessions__PollIntervalSeconds` settings are also ignored. These obsolete entries can be removed from deployment configuration. Other index setting names remain strictly checked, and batch, timeout and business retry limits remain unchanged.

Before rolling back to a version that requires the old database setting, stop the new process and reverse the cleanup migration before starting the old version. The downgrade restores the legacy default interval of 30 seconds without overwriting an existing setting; it does not recover a previously customized value. Retain all business data. Hangfire's in-memory state does not need a backup or migration.

## Back up and update

A space is the top level for organizing knowledge; MCP tools call it a Workspace. Create independent root spaces or group related work in subspaces. Each access key has its own space grants.

When upgrading a database that still contains the former Depot tables, back up PostgreSQL and the Markdown directory first. The upgrade removes the Depot tables and preserves existing keys, workspace IDs, grants and Markdown files in place. The migration stops if the database contains multiple legacy Depots. Restore the pre-upgrade backup to return to a version that uses those tables.

**Stop and back up before upgrading.** Update the image and Compose file together. Keep your host directory or volume and change the mount target from `/home/context-depot` or `/home/.context-depot` to `/var/lib/context-depot`. Remove stale key ring, logging and Markdown path overrides to avoid reading an empty directory.

`CONTEXTDEPOT__DATAROOT` sets the absolute container path (default `/var/lib/context-depot`). Change the mount target with it. On Azure App Service Linux set `WEBSITES_ENABLE_APP_SERVICE_STORAGE=true` and `CONTEXTDEPOT__DATAROOT=/home/.context-depot`, or point to your existing persistent directory.

Keep Markdown, keys, skills and translations in separate directories outside the web root. Store logs outside those directories and the web root. Startup rejects overlapping paths and resolves relative log paths against the application content root.

MCP Skills clients can discover the built-in `context-depot` skill on the same connection. For additional skills, download with `npx skills` in a separate staging directory, review the files, copy the full folder into `skills/<name>/` under the data root, set the container variable `CONTEXTDEPOT__SKILLS__PUBLISHEDNAMES__0=<name>` and restart. Increment the index for more skills. The names `context-depot` and `locales` are reserved. Each package can contain up to 512 files totaling 16 MiB, including `SKILL.md`. Every valid key can read published files. Exclude secrets, symlinks and private data. The server never runs skill scripts.

To request Simplified Chinese, add `Accept-Language: zh-CN` to the existing MCP HTTP headers. List skills again and read the returned URI. Each skill falls back to its original text, English for the built-in skill. HTTP headers do not affect local installations via `npx skills`.

For a user skill, place a reviewed translation in `locales/zh-CN/skills/<name>.md` under the data root. Follow the [built-in example](locales/zh-CN/skills/context-depot.md). The YAML header accepts only a translated `description` and a `sourceHash` containing `sha256:` followed by the lowercase SHA-256 of the original `skills/<name>/SKILL.md` bytes. Compute it with `shasum -a 256`. Include the full translated body. Attachments come from the original package. After updating the original, review the translation, refresh the hash and restart. Stale translations are skipped.

Compose stores persistent data under `DATA_DIR` (default: `./data`):

| Directory | Contents |
| --- | --- |
| `data/postgresql` | PostgreSQL database files |
| `data/context-depot` | Markdown documents, user skills, logs and encryption keys |

For a consistent filesystem backup, stop the services before copying the whole data directory:

```sh
docker compose down
# Back up your data directory before continuing.
docker compose pull context-depot
docker compose up -d --wait context-depot
```

Keep the encryption keys: saved model-service credentials require the original keys. Set `CONTEXTDEPOT_VERSION` in `.env` to a published release tag if you want a pinned version. Both deployment examples rotate container logs, keeping up to three 10 MB files per container.

For `docker run` deployments, back up the external database separately along with `data/context-depot`. Stop the application with `docker stop context-depot`, pull your chosen image, remove the stopped container with `docker rm context-depot`, and repeat the original run command using the same data directory.

## Troubleshooting

- **The application does not start:** run `docker compose logs context-depot database-init` (or `docker logs context-depot` for a standalone container).
- **A client cannot connect:** check that the URL is reachable from the client, ends in `/mcp`, and uses the `X-ContextDepot-Key` header with an active key.
- **A space is unavailable:** check the key's exact space grants under **Settings → Access keys**. Access to a parent does not automatically grant access to its children.
- **Search by meaning is unavailable:** check the search model under **Settings → Model services**. Keyword search remains available.
- **No memory appeared:** use `/mcp` to check the connection, then confirm that both rules are trusted in Hooks settings. Check the session memory switch, Chat model, and space grants, then [check the result](#check-the-result).

## License

[MIT License](LICENSE)

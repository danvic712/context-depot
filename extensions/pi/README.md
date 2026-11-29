# ContextDepot Pi Session Memory

`@danvic712/pi-context-depot` adds automatic Session Memory capture to standalone Pi and ThinkRail's main chat. The package includes the ContextDepot Skill and uses the MCP connection name you already configured in your host.

## Install

After a stable npm release is available, install in Pi using:

```sh
pi install npm:@danvic712/pi-context-depot@latest
```

In ThinkRail, open **Settings → Extensions & skills → Install package…**, enter `npm:@danvic712/pi-context-depot@latest`, then enable **ContextDepot Session Memory**.

To pin either installation, replace `@latest` with a published version, such as `@0.1.0`. If you previously used a local build, remove its Pi file entry or ThinkRail directory entry before installing. Keep your existing capture configuration. The package already includes the ContextDepot Skill. If you installed that Skill separately, keep one copy in the host.

## Configure automatic capture

Automatic capture is opt-in. Create `~/.config/contextdepot/pi-session-memory.json`. Set `mcpServer` to the exact connection name already configured in the host, and bind that same server's endpoint and access key. For each enabled host, choose either `projectRoots` or `allowAllProjects: true`.

```json
{
  "hosts": {
    "pi": {
      "enabled": true,
      "mcpServer": "team-memory",
      "endpoint": "https://context-depot.example.com/mcp",
      "tokenEnv": "CONTEXTDEPOT_MCP_TOKEN",
      "projectRoots": ["/absolute/path/to/project"]
    },
    "thinkrail": {
      "enabled": true,
      "mcpServer": "work-knowledge",
      "endpoint": "https://context-depot.example.com/mcp",
      "tokenEnv": "CONTEXTDEPOT_MCP_TOKEN",
      "allowAllProjects": true
    }
  }
}
```

Set the environment variable to the access key for that connection. On Windows, use the environment variable. On macOS or Linux, you can also set `accessKey` in the host block and restrict the file to the current user (`chmod 600 ~/.config/contextdepot/pi-session-memory.json`). The default token variable is `CONTEXTDEPOT_MCP_TOKEN`; `tokenEnv` can name a different variable. The configured host alias and endpoint/key binding must refer to the same MCP connection. Remote endpoints must use HTTPS; HTTP is allowed only for loopback. The endpoint must end in `/mcp`.

Before a turn starts and again before it sends, the extension checks the host's current tool registry for the exact configured MCP alias and its `session_capture` tool. It also checks that `session_capture` is available at the bound endpoint. It will not guess the MCP alias or send when the host does not expose it. Pi 1.6.1 and ThinkRail 0.5.0 do not expose the host's authenticated MCP client, endpoint or credentials to lifecycle callbacks, so the extension uses the MCP SDK in the background with the endpoint and key bound in this private file; it does not register a second AI-facing MCP tool. The user configuration must bind the same endpoint and key as the named host connection.

Enable Session Memory on the ContextDepot server and grant the bound access key access to the intended Workspaces. Grant root Workspace creation only when that routing behavior is wanted.

Restart or reload the host after changing the configuration. The package does not capture chats until the host-specific `enabled` value is `true`, the project is in scope, and a valid MCP connection binding is available.

## Capture behavior

- Each eligible completed user turn is sent after Pi's `agent_settled` event, without waiting in the chat.
- The request contains the exact visible user text and final assistant text only, with `workspaceMode: "auto"`.
- Standalone Pi records `agent: "pi"`; ThinkRail records `agent: "thinkrail"`.
- Commands, templates, non-interactive input, interrupted turns, ambiguous branches and over-limit messages are skipped. If capture is enabled but its configuration is invalid, the extension reports the reason without printing credentials or chat content.
- Retries are bounded and use the same deterministic idempotency identity. An uncertain timeout does not block the next chat turn.
- The extension adds a short system-prompt note so the AI does not duplicate the automatic capture. It can use the existing host MCP tools and connection name for user-requested reads or status checks.

# ContextDepot Pi Session Memory

[简体中文](#简体中文) · [English](#english)

## 简体中文

从 0.1.4 起，后台捕获要求 MCP `2026-07-28`。请先升级服务端，再升级扩展。仅支持旧握手的服务端不会收到回合消息。宿主直接调用工具时仍使用自己的协议协商。

`@danvic712/pi-context-depot` 为独立 Pi 的交互式 TUI 和 ThinkRail 主聊天提供自动会话捕获。包内附带 ContextDepot Skill。

### 安装

支持安装即启用的 npm 版本发布后，在 Pi 中运行以下命令。

```sh
pi install npm:@danvic712/pi-context-depot@latest
```

在 ThinkRail 中，打开 **Settings → Extensions & skills → Install package…**，输入 `npm:@danvic712/pi-context-depot@latest`，然后启用 **ContextDepot Session Memory**。

如需固定版本，将 `@latest` 换成已发布的版本号。如果之前使用的是本地扩展，先移除 Pi 的文件入口或 ThinkRail 的目录入口，再安装 npm 包。若曾单独安装 ContextDepot Skill，宿主中保留一份即可。

### 活动来源

支持来源头的新版本会为扩展独立发送的后台 `session_capture` 自动标注 `pi` 或 `thinkrail`；已声明的 `X-ContextDepot-Agent` 优先。此头与 `session_capture.agent` 无关。扩展不接管普通 MCP 工具调用；要标注普通调用，请使用[宿主连接配置指引](../../README.zh-CN.md#复制提示词让-pi-或-thinkrail-配置)。两个宿主共用一个连接条目时，不要写死其中一个宿主的标签来区分它们。

### 自动启用

扩展加载后，从宿主用户级 `mcp.json` 识别唯一已启用、且声明了 `X-ContextDepot-Key` 请求头的条目。扩展复用该条目的地址和请求头，**不会复用宿主已认证的连接**。连接别名可自定义，无需另建配置文件或维护项目列表。ContextDepot 服务端需启用会话记忆，访问密钥需获得目标 Workspace 授权。

连接使用 Streamable HTTP 和以 `/mcp` 结尾的 HTTPS 地址；回环地址可用 HTTP。推荐用环境变量引用，避免把密钥写入配置。在连接条目中加入以下字段：

```json
{
  "headers": { "X-ContextDepot-Key": "${CONTEXT_DEPOT_KEY}" }
}
```

变量必须在运行 Pi 或 ThinkRail 的进程中可见。对由服务启动的 ThinkRail，只在终端设置变量不生效；更新服务的启动环境后，需要重启服务。扩展也支持静态请求头，但**不会执行 `!command`，也不会复用 OAuth 或宿主登录态**。因此，普通 MCP 工具可以工作，而自动捕获仍可能因密钥不可解析而被禁用。

没有唯一候选、密钥不可用、宿主未公开同一连接的 `session_capture`、服务端未提供该工具，或可信项目覆盖同名连接时，扩展会跳过捕获。修改连接配置后重载宿主，再用新回合验证。

停止自动捕获时，在 Pi 移除该包，或在 ThinkRail 的扩展管理中禁用 **ContextDepot Session Memory**。从 npm 0.1.0 升级后，宿主中仍启用的扩展也会自动捕获，旧版的启用开关和项目清单会失效。

### 捕获行为

- 符合条件的已完成用户回合会在 Pi 的 `agent_settled` 事件后提交，聊天无需等待。
- 请求仅包含用户可见的提问原文和最终回复原文，由 ContextDepot 根据当轮主题和密钥权限自动路由 Workspace。
- 独立 Pi 记录 `agent: "pi"`，ThinkRail 记录 `agent: "thinkrail"`。
- 跳过命令、模板、非交互输入、中断的回合、分支不明确或正文超限的回合。配置无效时，扩展会给出原因，提示中不包含凭据或对话正文。
- 请求重试次数有限，同一回合的重试使用相同标识。提交结果不明时，用户仍可继续对话。
- 扩展会通过系统提示词提醒 AI 避免重复捕获。同一宿主的 MCP 工具仍可用来检索知识或查询已有收据的状态。
- 取得 `turnReceiptId` 后，可在原连接调用 `session_capture_status`。`accepted` 只表示服务端接纳并入队；`workspace_no_match` 表示没有匹配到 Workspace，不是连接失败。

## English

Starting with 0.1.4, background capture requires MCP `2026-07-28`. Upgrade your server before the extension. Legacy-only servers receive no turns. The host negotiates ordinary tool calls independently.

`@danvic712/pi-context-depot` adds automatic Session Memory capture to standalone Pi's interactive TUI and ThinkRail's main chat. The package includes the ContextDepot Skill.

### Install

Once a version with automatic activation is available on npm, run the following in Pi.

```sh
pi install npm:@danvic712/pi-context-depot@latest
```

In ThinkRail, open **Settings → Extensions & skills → Install package…**, enter `npm:@danvic712/pi-context-depot@latest`, then enable **ContextDepot Session Memory**.

To pin either installation, replace `@latest` with a published version. If you previously used a local build, remove its Pi file entry or ThinkRail directory entry before installing. The package already includes the ContextDepot Skill. If you installed that Skill separately, keep one copy in the host.

### Activity source

In a release that includes source-header support, the extension labels its own background `session_capture` requests `pi` or `thinkrail`. An existing `X-ContextDepot-Agent` header takes precedence; this header is independent of `session_capture.agent`. The extension does not control ordinary MCP tool calls. Follow the [host connection instructions](../../README.md#copy-the-pi-or-thinkrail-setup-prompt) to label those calls. A single connection entry shared by both hosts cannot use one fixed label to distinguish them.

### Automatic activation

Once loaded, the extension looks for exactly one enabled entry declaring an `X-ContextDepot-Key` header in the host's user-level `mcp.json`. It reuses that entry's endpoint and headers, **not the host's authenticated connection**. You can use any valid alias. No separate configuration file or project list is required. Enable Session Memory on the ContextDepot server and grant the key access to the intended Workspaces.

Use a Streamable HTTP endpoint with an HTTPS URL ending in `/mcp`. HTTP works on loopback. Prefer an environment variable reference to keep the key out of the configuration. Add this field to the connection entry:

```json
{
  "headers": { "X-ContextDepot-Key": "${CONTEXT_DEPOT_KEY}" }
}
```

The variable must be available to the Pi or ThinkRail process. If ThinkRail runs as a service, setting the variable in a terminal is not enough; update the service's launch environment and restart it. The extension also supports literal headers, but **does not execute `!command` headers or reuse OAuth or host sign-in credentials**. Ordinary MCP tools may therefore work even when automatic capture is disabled because the extension cannot resolve the key.

Capture is skipped if there is no unique candidate, the key is unavailable, `session_capture` is not exposed on the matching host connection or offered by the server, or a trusted project overrides the same alias. Reload the host after changing the connection configuration and verify with a new turn.

To stop automatic capture, remove the package in Pi or disable **ContextDepot Session Memory** in ThinkRail's extension settings. Upgrading from npm 0.1.0 also starts automatic capture if the extension is still enabled. The old enable switch and project list no longer apply.

### Capture behavior

- Each eligible completed user turn is sent after Pi's `agent_settled` event, without waiting in the chat.
- The request contains the exact visible user text and final assistant text only, and ContextDepot routes each turn to a Workspace based on its topic and the key’s permissions.
- Standalone Pi records `agent: "pi"`; ThinkRail records `agent: "thinkrail"`.
- Commands, templates, non-interactive input, interrupted turns, ambiguous branches and over-limit messages are skipped. If capture is enabled but its configuration is invalid, the extension reports the reason without printing credentials or chat content.
- Retries are bounded and use the same deterministic idempotency identity. An uncertain timeout does not block the next chat turn.
- The extension adds a short system-prompt note so the AI does not duplicate the automatic capture. It can use the existing host MCP tools and connection name for user-requested reads or status checks.
- If you have a `turnReceiptId`, call `session_capture_status` on the original connection. `accepted` only confirms that the server queued the turn. `workspace_no_match` means no Workspace matched, not that the connection failed.

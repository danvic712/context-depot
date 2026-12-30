# ContextDepot Session Memory for Pi & ThinkRail

[简体中文](#简体中文) · [English](#english) · [npm](https://www.npmjs.com/package/@danvic712/pi-context-depot)

## 简体中文

把聊天中值得长期保留的项目决定、约定和偏好交给 ContextDepot，不用每次手动保存。扩展在 **Pi 交互式终端**和 **ThinkRail 主聊天**中后台提交符合条件的回合，由 ContextDepot 匹配有权限的工作空间并提取知识。扩展包也包含 ContextDepot Skill，可用于主动检索和保存知识。

### 兼容性

| 场景 | 要求 |
| --- | --- |
| 后台捕获（扩展 `0.1.4` 起） | ContextDepot 服务端须支持 MCP `2026-07-28`。先升级服务端，再升级扩展。宿主调用普通 MCP 工具时仍独立协商协议。 |
| ThinkRail（扩展 `0.1.5` 起） | 需要扩展 API `1.1`，稳定版 ThinkRail `v0.6.2` 已支持。仅支持 API `1.0` 的 ThinkRail 请先升级宿主，或继续使用扩展 `0.1.4`。独立 Pi 不受此限制。 |

### 安装

**Pi：**

```sh
pi install npm:@danvic712/pi-context-depot@latest
```

**ThinkRail：**打开 **Settings → Extensions & skills → Install package…**，输入 `npm:@danvic712/pi-context-depot@latest`，启用 **ContextDepot Session Memory**。

`@latest` 安装 npm 上已发布的最新版本，不一定与仓库中的版本相同。要固定版本，请将 `latest` 换成已发布的版本号。若之前使用本地扩展，请先移除旧入口；ContextDepot Skill 在宿主中也只需保留一份。

### 自动启用

1. 在 ContextDepot 中[启用会话记忆](https://github.com/danvic712/context-depot/blob/main/README.zh-CN.md#可选启用会话记忆)，并为访问密钥授权目标工作空间。
2. 在宿主的用户级 `mcp.json` 中，仅保留一个已启用、声明了 `X-ContextDepot-Key` 的连接。连接别名可自定义。使用 Streamable HTTP，端点为以 `/mcp` 结尾的 HTTPS 地址；回环地址可用 HTTP。将下列字段加到对应连接条目中：

   ```json
   {
     "headers": { "X-ContextDepot-Key": "${CONTEXT_DEPOT_KEY}" }
   }
   ```

3. 确保这个连接在宿主中公开 `session_capture`，并让 **宿主进程**能读取 `CONTEXT_DEPOT_KEY`。如果 ThinkRail 由服务启动，请在服务的启动环境中设置变量并重启服务；只在当前终端设置变量不够。

扩展用端点和请求头建立独立连接，不复用宿主登录态。支持环境变量和静态请求头，不支持 `!command`、OAuth 或宿主登录凭据。即使普通 MCP 工具可用，候选连接不唯一、请求头无法解析、可信项目覆盖了同名连接，或宿主或服务端未提供 `session_capture`，都会导致自动捕获跳过。

**停用：**在 Pi 中移除该包，或在 ThinkRail 中禁用 **ContextDepot Session Memory**。从 `0.1.0` 升级时请留意：已启用的扩展会按上述条件自动捕获，不再读取旧开关或项目清单。

### 捕获哪些内容？如何验证？

- 每个符合条件的回合结束后，扩展在后台发送**用户可见的提问原文和最终回复原文**，以及处理所需的会话标识。不发送隐藏推理、工具参数或结果、附件。ContextDepot 只会在获授权的空间中处理知识。
- 命令、模板、非交互输入、中断回合、分支不明确或正文超限的回合会跳过。发送有次数有限的重试，同一回合沿用同一标识，不阻塞下一轮聊天。不要再为同一回合手动调用 `session_capture`。
- 更新配置后重启宿主。在聊天中说明一项明确的项目决定，然后到 ContextDepot 的 **活动 → 会话捕获**查看。若有 `turnReceiptId`，也可以在原连接调用 `session_capture_status`。`accepted` 只表示已入队，不代表知识已保存；`workspace_no_match` 表示没有匹配到空间，不表示连接失败。

### 活动来源

后台请求中的 `session_capture.agent` 标识宿主（`pi` 或 `thinkrail`）。扩展也会默认用该值标注 `X-ContextDepot-Agent` 请求头，但会保留显式配置的头；头部不会改变 `session_capture.agent`。普通 MCP 工具调用由宿主发送，需[单独配置其来源](https://github.com/danvic712/context-depot/blob/main/README.zh-CN.md#复制提示词让-pi-或-thinkrail-配置)。两个宿主若共享一个连接条目，不要为普通调用写死其中一个宿主的标签。

### 本地项目关联

默认由服务端匹配工作空间。只有在目录专属于一个项目时，才建议在用户级 `mcp.json` 旁创建 `context-depot-projects.json`：

```json
[
  {
    "directory": "/example/repositories/context-depot",
    "server": "context-depot",
    "endpoint": "https://example.invalid/mcp",
    "workspace": "projects/context-depot",
    "id": "11111111-1111-4111-8111-111111111111"
  }
]
```

将示例值替换为实际配置。目录使用解析符号链接后的绝对路径；最具体的目录优先。`server` 和 `endpoint` 必须与当前连接完全一致，`workspace` 和 `id` 来自已授权的工作空间。扩展发送工作空间路径和预期 ID，不发送本地目录路径；目录不受信任、绑定冲突、连接变更或服务端不支持 ID 校验时，不会退回自动投递。不要绑定存放多个项目的共享根目录。移除对应条目并重启宿主即可恢复自动匹配。

### 注册宿主与连续对话

默认关闭。先升级服务端和扩展，在服务端应用 `WorkspaceRecovery` 和 `CaptureHostContinuity` 迁移。为每个可信宿主生成独立的随机 ID（32 个小写十六进制字符）和密钥（32 个随机字节，编码为 64 个十六进制字符）。通过安全的服务端配置设置 `CaptureHosts__<id>__KeyId`（已有 MCP 访问密钥的 UUID）和 `CaptureHosts__<id>__Secret`（独立宿主密钥）。

在用户级 `mcp.json` 旁创建仅本人可读写的 `context-depot-host.json`，填写匹配的连接别名和端点，然后重启两端。不要把宿主密钥放进仓库、工具参数或公共请求头。

```json
{
  "id": "<32-lowercase-hex>",
  "secret": "<64-hex>",
  "server": "context-depot",
  "endpoint": "https://example.invalid/mcp"
}
```

- **沿用空间：**仅适用于受信任目录中的完整自动回合，显式绑定优先。若上一轮已移交到仍获授权的空间，「这个项目默认使用中文」这样的延续决定可以沿用该空间；单说「继续」或已经切换项目则不会。切换分支、编辑已签名的祖先回合、重启或超过 512 个原生会话节点都会中断继承。
- **补录上一轮：**服务端开启待确认暂存后，明确说明「上一轮的 `session_capture` 属于 ContextDepot」可触发尚未清理的上一轮重新处理，前提是上一轮仍在等待，且只有目标空间的简介包含该独立标识。两轮各自提取知识。
- **建议绑定目录：**同一目录跨至少两个会话，至少三次手动指定同一空间且已移交后，后续捕获可能提示绑定。Pi 与 ThinkRail 分别确认；共享目录请选择取消。确认仅影响后续回合。要撤销，停止宿主，删除提示中指定的 `context-depot-approved-<摘要>.json`，再启动宿主。要停用连续对话，移除本地注册和对应的服务端配置，再重启两端。

## English

Keep useful project decisions, conventions, and preferences from chat without saving every turn by hand. In **standalone Pi’s interactive TUI** and **ThinkRail’s main chat**, this extension submits eligible turns in the background. ContextDepot matches them to an authorized workspace and extracts durable knowledge. The package also includes the ContextDepot skill for on-demand recall and saving.

### Compatibility

| Use case | Requirement |
| --- | --- |
| Background capture (extension `0.1.4` onward) | The ContextDepot server must support MCP `2026-07-28`. Upgrade the server before the extension. Ordinary MCP tool calls still negotiate their protocol independently. |
| ThinkRail (extension `0.1.5` onward) | Requires extension API `1.1`, supported by stable ThinkRail `v0.6.2`. If your host only supports API `1.0`, upgrade ThinkRail or stay on extension `0.1.4`. This requirement does not apply to standalone Pi. |

### Install

**Pi:**

```sh
pi install npm:@danvic712/pi-context-depot@latest
```

**ThinkRail:** Open **Settings → Extensions & skills → Install package…**, enter `npm:@danvic712/pi-context-depot@latest`, then enable **ContextDepot Session Memory**.

`@latest` installs the newest published npm release, which may differ from the version in this repository. To pin an installation, replace `latest` with a published version number. Remove any previous local extension entry before switching to npm, and keep just one copy of the ContextDepot skill in the host.

### Automatic activation

1. [Enable Session Memory](https://github.com/danvic712/context-depot/blob/main/README.md#optional-enable-session-memory) on the ContextDepot server and grant the client’s access key permission to the intended workspaces.
2. In the host’s user-level `mcp.json`, keep exactly one enabled connection that declares `X-ContextDepot-Key`. Any valid connection alias works. Use a Streamable HTTP endpoint with an HTTPS URL ending in `/mcp`; HTTP is allowed on loopback. Add the following to that connection entry:

   ```json
   {
     "headers": { "X-ContextDepot-Key": "${CONTEXT_DEPOT_KEY}" }
   }
   ```

3. Expose `session_capture` on that connection and make `CONTEXT_DEPOT_KEY` available to the **host process**. If ThinkRail runs as a service, set the variable in the service’s launch environment and restart it. Setting it only in your terminal is not enough.

The extension opens its own connection using the configured endpoint and headers. It supports environment variables and literal headers, not `!command` headers, OAuth, or host sign-in credentials. Ordinary MCP tools can still work when capture is skipped: check for multiple candidates, unresolvable headers, a trusted project override of the same alias, or a missing `session_capture` tool on the host or server.

**To stop capture:** Remove the package from Pi or disable **ContextDepot Session Memory** in ThinkRail. When upgrading from `0.1.0`, an enabled extension captures automatically when the requirements above are met. The old switch and project list no longer apply.

### What gets captured, and how can I check?

- After an eligible turn completes, the extension submits the **exact visible user prompt and final reply**, along with the session identifiers needed for processing. It does not send hidden reasoning, tool arguments or results, or attachments. ContextDepot processes knowledge only in authorized workspaces.
- Commands, templates, non-interactive input, interrupted turns, ambiguous branches, and oversized messages are skipped. Retries are limited, reuse the same turn identity, and do not block the next chat turn. Don’t call `session_capture` manually for the same turn.
- After changing configuration, restart the host and finish a turn with a clear project decision. Check **Activity → Session capture** in ContextDepot. If you have a `turnReceiptId`, you can also call `session_capture_status` on the original connection. `accepted` means queued, not saved; `workspace_no_match` means no workspace matched, not that the connection failed.

### Activity source

Background requests identify the host in `session_capture.agent` (`pi` or `thinkrail`). The extension also defaults the `X-ContextDepot-Agent` header to that value, but preserves an explicitly configured header. The header does not change `session_capture.agent`. Ordinary MCP tool calls come from the host; [configure their source separately](https://github.com/danvic712/context-depot/blob/main/README.md#copy-the-pi-or-thinkrail-setup-prompt). If both hosts share one connection entry, don’t set a fixed source for ordinary calls.

### Local project bindings

By default, ContextDepot matches the workspace. To pin a directory dedicated to one project, create `context-depot-projects.json` next to the user-level `mcp.json`:

```json
[
  {
    "directory": "/example/repositories/context-depot",
    "server": "context-depot",
    "endpoint": "https://example.invalid/mcp",
    "workspace": "projects/context-depot",
    "id": "11111111-1111-4111-8111-111111111111"
  }
]
```

Replace the example values with your configuration. Use absolute directory paths with symlinks resolved; the most specific matching directory wins. `server` and `endpoint` must match the connection exactly; `workspace` and `id` come from the authorized workspace. The extension sends the workspace path and expected ID, not the local directory path. If the directory is not trusted, bindings conflict, the connection changes, or the server cannot verify the ID, capture does not fall back to automatic routing. Don’t pin a shared root used for multiple projects. To restore automatic matching, remove the entry and restart the host.

### Registered hosts and continuity

This is off by default. Upgrade both the server and the extension, then apply the `WorkspaceRecovery` and `CaptureHostContinuity` server migrations. Generate a separate random 32-character lowercase hex ID and secret (32 random bytes encoded as 64 hex characters) for each trusted host. In the server’s secure configuration, set `CaptureHosts__<id>__KeyId` to the existing MCP access key UUID and `CaptureHosts__<id>__Secret` to the separate host secret.

Create a private `context-depot-host.json` next to the user-level `mcp.json`. Use the exact connection alias and endpoint, then restart both ends. Keep the host secret out of repositories, tool arguments, and public request headers.

```json
{
  "id": "<32-lowercase-hex>",
  "secret": "<64-hex>",
  "server": "context-depot",
  "endpoint": "https://example.invalid/mcp"
}
```

- **Inherit a workspace:** Only complete automatic turns in trusted directories qualify; explicit bindings take precedence. A follow-up decision such as “This project must use English” can inherit the direct parent’s workspace if that turn was handed off and the workspace is still authorized. “Continue” alone or a change of project won’t qualify. Switching branches, editing a signed ancestor, restarting, or exceeding 512 native session nodes breaks inheritance.
- **Recover the previous turn:** With server-side retention for unmatched turns enabled, an explicit clarification such as “The previous turn about `session_capture` belongs to ContextDepot” can retry a still-waiting turn when the identifier occurs as a standalone term only in the target workspace’s description. Each turn is processed separately. Purged turns cannot be recovered.
- **Suggest a directory pin:** After at least three successful manual assignments to the same workspace across at least two sessions from the same directory, a later capture may suggest a pin. Pi and ThinkRail require separate confirmation. Decline for shared directories; accepting affects only future turns. To unpin, stop the host, delete the named `context-depot-approved-<digest>.json` file, and restart. To disable continuity, remove the local registration and the matching server configuration, then restart both ends.

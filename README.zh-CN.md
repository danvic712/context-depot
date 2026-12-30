# ContextDepot

[![发布版本](https://img.shields.io/github/v/release/danvic712/context-depot?include_prereleases&sort=semver&style=flat)](https://github.com/danvic712/context-depot/releases) [![npm 包版本](https://img.shields.io/npm/v/@danvic712/pi-context-depot?label=pi-context-depot&style=flat)](https://www.npmjs.com/package/@danvic712/pi-context-depot) [![构建与测试](https://img.shields.io/github/actions/workflow/status/danvic712/context-depot/build-and-test.yml?branch=main&label=build%20and%20test&style=flat)](https://github.com/danvic712/context-depot/actions/workflows/build-and-test.yml?query=branch%3Amain) [![Docker 镜像构建与发布](https://img.shields.io/github/actions/workflow/status/danvic712/context-depot/release-container.yml?event=release&label=docker%20image%20build%20and%20publish&style=flat)](https://github.com/danvic712/context-depot/actions/workflows/release-container.yml) [![Docker Hub 拉取量](https://img.shields.io/docker/pulls/danvic712/context-depot?style=flat)](https://hub.docker.com/r/danvic712/context-depot/tags) [![许可证](https://img.shields.io/github/license/danvic712/context-depot?style=flat)](https://github.com/danvic712/context-depot/blob/main/LICENSE)

[English](README.md) · [简体中文](README.zh-CN.md)

ContextDepot 为你的 AI 助手提供一个共享的知识存储。把事实、偏好、决策和 Markdown 文档保存下来，在其他任务或对话中继续使用。助手通过 MCP（模型上下文协议）读写知识，你可以在网页中浏览、搜索和管理这些内容。

本教程带你完成部署、连接助手，并保存第一条知识。Codex、Pi 和 ThinkRail 还可以按需开启[会话记忆](#可选启用会话记忆)。

## 开始前准备

- **部署服务：** 安装 Docker 和 Docker Compose。应用镜像已包含网页和运行环境，无需另外安装 .NET 或 Bun。
- **连接助手：** 使用支持 MCP Streamable HTTP 连接的客户端。
- **搜索知识：** 不配置模型也能使用关键词搜索。如需按内容含义搜索，请在**设置 → 模型服务**中添加搜索模型（Embedding）。

**空间**用来归集同一项目或主题的知识，在 MCP 工具中称为 **Workspace**。简短的事实或决策保存为**上下文条目**，长篇笔记保存为 **Markdown 文档**。**访问密钥**决定一个应用可以使用哪些空间。

## 1. 启动 ContextDepot

### 推荐：使用 Docker Compose

使用仓库根目录的 [docker-compose.yaml](docker-compose.yaml) 和 [.env.example](.env.example)，或将两个文件复制到独立的部署目录。在该目录中创建配置文件：

```sh
cp .env.example .env
```

编辑 `.env`，为 `POSTGRES_PASSWORD` 设置较长的随机密码，仅使用英文字母和数字。其他选项可按需调整：

| 变量 | 默认值 | 用途 |
| --- | --- | --- |
| `CONTEXTDEPOT_VERSION` | `latest` | 应用镜像标签；填写已发布的版本标签可固定版本 |
| `HTTP_PORT` | `8080` | 网页和 MCP 使用的端口 |
| `DATA_DIR` | `./data` | 持久化数据目录 |

启动服务：

```sh
docker compose up -d --wait
```

Compose 会启动 PostgreSQL 17、启用 pgvector，再启动 ContextDepot。`database-init` 容器完成初始化后退出属于正常现象。ContextDepot 会在启动时创建所需的数据表。

在部署机器上打开 **http://localhost:8080**；如果修改了 `HTTP_PORT`，请使用对应端口。

**需要从其他设备访问？** Compose 默认只监听本机回环地址。可以通过 HTTPS 反向代理提供访问，也可以将应用的端口映射改为 `"${HTTP_PORT:-8080}:8080"`，在服务器的网络接口上开放端口。请保护网页的访问，MCP 访问密钥不能代替部署层面的访问保护。网页和 `/mcp` 使用同一个可访问的服务地址。

### 其他方式：连接已有 PostgreSQL 数据库

准备已安装 pgvector 的 PostgreSQL 17，以及有权限创建应用数据表的数据库用户。在该数据库中启用扩展：

```sql
CREATE EXTENSION IF NOT EXISTS vector;
```

替换下方的数据库占位符。数据库主机必须能从容器访问；端口不是 `5432` 时也需要修改。在部署目录中运行：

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

此命令会在服务器的网络接口上开放 `8080` 端口，请按上文做好访问保护。需要时修改 `--publish 8080:8080` 中的第一个端口；将 `latest` 替换为已发布的版本标签可固定版本。

### 可选：外发系统遥测

可在**设置 → 系统遥测**将追踪与指标发送到 HTTPS Collector。本地 MCP 活动记录不依赖外发。

## 2. 完成首次使用向导

1. **创建空间。** 填写容易识别的名称和标识，例如 `my-project`，并描述这里准备保存什么。
2. **设置搜索，或先跳过。** 搜索模型用于语义搜索，也可以稍后在**设置 → 模型服务**中添加；关键词搜索无需配置模型。
3. **连接应用。** 创建访问密钥，建议用要连接的应用命名。密钥出现时请立即保存，它只显示一次。也可以稍后在**设置 → 访问密钥**中创建。
4. **确认并开始。** 检查选择后，点击**保存并开始使用**。

向导会在最后一步统一保存设置。完成前请保持页面打开，不要刷新。

## 3. 连接你的助手

如需自动捕获，请[按宿主选择会话记忆配置](#可选启用会话记忆)。也可以让本机助手配置连接：使用 [Codex 提示词](#复制提示词让-codex-配置)或 [Pi 与 ThinkRail 提示词](#复制提示词让-pi-或-thinkrail-配置)。

在**活动 → 工具调用**打开 `session_capture`，可查看后台处理进度、新增或复用的数量及未采用原因。开启活动采集后，新调用的脱敏结论随本地活动记录保留，即使临时消息到期仍可查看。旧调用不回填。**活动 → 会话捕获**按会话展示保留期内的可见回合，未送达的消息不会出现。撤销密钥或原空间授权后不再展示对应结果。

**活动记录**页面通过 `X-ContextDepot-Agent` 显示 MCP 请求的实际发送方，例如 `codex`、`pi` 或 `thinkrail`。它不识别模型，也不授予权限；缺失或无效时显示「未知」。关闭**设置 → 采集活动记录**即可停止本地采集，已有记录仍可查看。Pi 与 ThinkRail 扩展的后台捕获和普通 MCP 调用分开发送。

在客户端的 MCP 设置中选择 **Streamable HTTP**，填写：

- **服务地址：** ContextDepot 地址加上 `/mcp`，例如 `https://context-depot.example.com/mcp`。
- **请求头：** 名称为 `X-ContextDepot-Key`，值为你的访问密钥。ContextDepot 不使用 Bearer 认证。

只有客户端与服务运行在同一台机器上时，才使用 `http://localhost:8080/mcp`。远程客户端请填写它能访问的地址，通过网络连接时使用 HTTPS。

对于使用 `mcpServers` 配置的客户端，可以参考：

```json
{
  "mcpServers": {
    "context-depot": {
      "url": "https://context-depot.example.com/mcp",
      "headers": {
        "X-ContextDepot-Key": "<YOUR_ACCESS_KEY>",
        "Accept-Language": "zh-CN"
      }
    }
  }
}
```

替换地址和 `<YOUR_ACCESS_KEY>`。不同客户端的格式可能不同，请按实际客户端调整，并避免将密钥提交到版本库。

在**设置 → 访问密钥**中，为这把密钥授权目标空间。允许应用创建空间时，只有通过这把密钥新建的空间会自动授权；已有空间和其他方式创建的空间仍需单独授权。

### 可选：安装 ContextDepot Skill

[Skill](skills/context-depot/SKILL.md) 可以指导兼容的助手检索和保存知识。先配置 MCP，再使用 Node.js 和 [skills 安装工具](https://github.com/vercel-labs/skills)安装：

```sh
npx skills add danvic712/context-depot --skill context-depot --global
```

安装目标仅选择当前使用的助手。`--global` 让该助手在不同项目中都能使用此 Skill。从本地仓库安装时，将 `danvic712/context-depot` 替换为 `./skills/context-depot`。

安装 Skill 不会增加空间权限，也不会开启自动捕获。只要助手能够访问 MCP 工具，就可以尝试下面的请求。

## 4. 保存第一条知识

将下面的请求发给已连接的助手，并把 `my-project` 替换为你的空间标识：

> 在 `my-project` 空间记住这项偏好：合并代码前先审查改动，并解释重要的取舍。

打开 ContextDepot 的**空间**页面，确认偏好已出现在目标空间中。然后开启一次新对话，尝试读取：

> 继续 `my-project` 的工作前，先从 ContextDepot 读取相关偏好和决策。

需要保存长篇内容时，提供正文并告诉助手：

> 把这份项目设计保存为 `my-project` 空间中的 Markdown 文档，路径为 `project-design.md`。

通过**搜索**查找已保存的知识。网页用于浏览和阅读；需要更新或归档时，可以让已连接的助手操作。

## 可选：启用会话记忆

1. 在**设置 → 模型服务**中配置**对话模型（Chat）**。使用向量搜索候选空间时，再配置搜索模型（Embedding）。
2. 在**设置 → 访问密钥**中，为客户端的密钥授权项目空间或父空间。如果希望客户端可以创建独立的项目空间，为该密钥开启创建根空间的权限。
3. 在**设置 → 会话记忆**中打开应用级开关，再配置客户端的捕获方式。同一回合只启用一种捕获方式。

| 宿主 | 自动捕获配置 |
| --- | --- |
| Codex | [原生 MCP Hook](#codex-原生-mcp-hook) |
| Pi | [ContextDepot Pi Package](#pi-与-thinkrail-扩展) |
| ThinkRail | [ContextDepot 扩展](#pi-与-thinkrail-扩展) |

### 空间匹配与补录

已注册的 Pi 和 ThinkRail 可在同一分支沿用直接父回合的空间、用明确澄清补录上一轮，并在多次人工指定后建议固定目录。默认关闭，见[注册与撤销](extensions/pi/README.md#注册宿主与连续对话)。Codex 两阶段 Hook 继续使用单轮匹配或专属绑定。

升级前先备份数据库。迁移 `20261228145647_WorkspaceRecovery` 新增空间别名与路由恢复字段，再应用 `20261228231514_CaptureHostContinuity` 添加宿主关联字段。暂存默认关闭。所有消费者升级后再开启。降级前关闭暂存并确认没有待确认或正在恢复的回合。

1. 在空间详情打开「项目关联」，每行填写一个明确别名，最多 12 个。简介中的业务关键词帮助召回，不能单独决定写入。
2. 在「设置 → 会话记忆」启用捕获和「暂存未匹配回合」，选择 1 至 24 小时。时限从首次接纳开始，受原保留期限制。缩短时限或关闭会清理超出范围的等待正文。
3. 在「活动追踪 → 会话捕获」筛选「待确认空间」，展开会话并点击「指定空间」。选择同一项目的回合，核对可用空间后确认并提取。项目元数据发生变化且仍有尝试次数时可重新匹配。刷新查看新增、复用、未识别长期知识或失败。已经清理正文的旧记录不能恢复。

Codex 专属项目可从「项目关联」复制绑定字段，在已有 Hook 模板的两个 `input` 中同时替换 `workspaceMode` 并添加 `workspace`、`expectedWorkspaceId`。仅用于支持该参数的服务端。不要并行启用全局自动和项目显式两套 Hook。从 Vault 等多项目目录工作时保留自动模式。Pi 与 ThinkRail 见[本地项目关联](extensions/pi/README.md#本地项目关联)。

### Codex 原生 MCP Hook

Codex 会在提交提问和结束回合时分别发送可见的提问、回复和会话标识。ContextDepot 处理完整回合，复用匹配的已授权空间。当用户原话支持长期记忆且权限允许时，也可以创建项目空间。

自动选择空间仍处于预览阶段。真实模型的质量评测和安装版 Codex 的端到端验收尚未完成。

#### 复制提示词让 Codex 配置

在要配置的机器上打开一个本地 Codex 聊天，粘贴整段提示词。Codex 会直接从 GitHub 获取 Hook 模板，无需克隆 ContextDepot 仓库。自动抓取需要客户端支持原生 [`mcp_tool` Hook](https://learn.chatgpt.com/docs/hooks#configure-an-mcp-tool-hook)。已有连接时可保留「自动识别」，首次连接请填入实际的 `/mcp` 地址。密钥在本机配置。

```text
请直接在这台机器上为 Codex 配置 ContextDepot。
MCP 地址：自动识别（首次连接请替换为实际的 https://你的服务地址/mcp）
自动抓取范围：当前项目（可改为“全局”或“仅连接 MCP”）

1. 查找实际的 Codex 用户配置目录（CODEX_HOME，默认 ~/.codex）和当前项目根目录。
   检查用户配置及当前受信任项目中与 ContextDepot 有关的 MCP 和 Hook 设置。
   只显示服务器名、文件路径和验证结果，密钥留在本机。
2. 复用在所选范围可用、与 ContextDepot 地址匹配的连接，保留连接名和密钥来源。
   连接有歧义或缺少地址时，询问要用的连接名或实际地址。首次配置时，在用户
   config.toml 新增 [mcp_servers.<连接名>] 并填写实际 url，优先用未被占用的
   context-depot。缺少密钥来源时，添加以下单行 TOML 配置：
   env_http_headers = { "X-ContextDepot-Key" = "CONTEXTDEPOT_MCP_TOKEN" }
   如需补密钥，告诉我如何让 Codex 进程读取该环境变量，或在私有的用户 config.toml
   用 http_headers 设置该请求头。在同一连接的 http_headers 和 env_http_headers
   中忽略大小写检查 X-ContextDepot-Agent；仅在两处都未声明时，把
   "X-ContextDepot-Agent" = "codex" 合并到 http_headers。保留已有值（包括空值）、
   密钥来源和其他设置。不要重复定义 http_headers，也不要将活动来源头写入 Hook 参数。
3. 选择“仅连接 MCP”时跳过 Hook 安装。否则直接从 GitHub 读取 JSON 模板：
   https://raw.githubusercontent.com/danvic712/context-depot/main/scripts/codex/hooks.example.json
   将 UserPromptSubmit 和 Stop 合并到所选范围的 hooks.json。当前项目使用
   <项目根目录>/.codex/hooks.json，全局使用 Codex 用户配置目录下的 hooks.json。
   两处 server 填实际连接名，保留模板 input 和 ${...} 原样。保留其他 Hook，
   跳过已有的相同规则。发现旧 Hook 会重复抓取、连接或 Hook 被禁用，或配置无法解析时，
   告诉我具体冲突，由我决定如何处理。
4. 校验 TOML 和 JSON、适用的 Hook 及其服务器名和范围。报告实际改动路径、
   密钥配置状态和 MCP 连接是否已验证。说明活动来源已补写还是沿用，不输出配置值。
   提示我重启 Codex 以加载配置。若安装了 Hook，
   让我到桌面端“设置 → Hooks”或 CLI 的 /hooks 审查并信任规则。
   按实际验证结果报告 Hook 信任和抓取状态。
```

选择全局时，这台机器上读取该用户配置的本地 Codex 聊天都可能提交对话。由 Hook 抓取后，同一轮对话只保留这一条抓取途径。普通 MCP 检索和显式保存仍可使用。

#### 手动配置参考

在 Codex 用户目录的 `config.toml` 中配置或复用 MCP 连接。填写实际可访问的 `/mcp` 地址，并让启动 Codex 的进程读取密钥环境变量。

```toml
[mcp_servers.context-depot]
url = "https://context-depot.example.com/mcp"
env_http_headers = { "X-ContextDepot-Key" = "CONTEXTDEPOT_MCP_TOKEN" }

[mcp_servers.context-depot.http_headers]
"X-ContextDepot-Agent" = "codex"
```

如需在私有的用户 `config.toml` 保存密钥，删除 `env_http_headers`，并在现有 `http_headers` 表内加入 `"X-ContextDepot-Key" = "<YOUR_ACCESS_KEY>"`。在本机编辑密钥，不放进聊天、项目配置或 Hook 文件。有现成连接时请合并，勿重复建表。普通调用和复用该连接的原生 Hook 共用活动来源头；它与 Hook 的 `agent` 参数无关。

将 [GitHub 上的 Hook 模板](https://github.com/danvic712/context-depot/blob/main/scripts/codex/hooks.example.json) 中的两条规则合并到选定的 `hooks.json`。两处 `server` 要与实际连接名一致，例如有的配置使用 `context_depot`。

从旧版本升级时，更新服务端和数据库即可。已有的 `session_capture` Hook 保留 `workspaceMode: "auto"`，服务端升级后便会按新流程处理。

#### 确认保存结果

重启 Codex 以加载配置，再开启新聊天。使用项目级 Hook 时，请在该受信任项目中开启。用 `/mcp` 确认 ContextDepot 已连接且提供 `session_capture`，并在桌面端**设置 → Hooks**或 CLI 的 `/hooks` 中审查并信任两条规则。

说一条明确、希望长期保留的项目决策，带上项目名。若要验证创建子空间，也可以写明一个现有的父空间。完成一轮后，在 ContextDepot 网页的目标空间搜索该决策。新回合配对完成后会唤醒后台处理，每分钟另有定时扫描。在「设置 → 会话记忆」查看已配对回合的处理概况。

如果从 MCP 调用的结构化结果中取到了 `receiptId` 或 `turnReceiptId`，可以任选其一用 `session_capture_status` 查询。`accepted` 表示已入队，`saved` 表示已保存。用返回的 Context ID 调用 `context_get` 可以检查空间、摘要和用户原文。

#### 使用时需要了解

- **隐私：** 最小必要的用户原文证据会随知识长期保存，即使临时对话正文已经过期。请在获得相应同意后开启捕获；敏感信息检测无法保证排除所有敏感内容。
- **连接限制：** Hook 需要 MCP 已连接，不会自行重连、重试或离线补发，调用失败可能丢失消息。示例使用五秒活动执行超时，不保证每条消息恰好送达一次。
- **重复回复：** 重复 Stop 事件会去重。首个被接收的助手正文会保留，后续不同正文会冲突，而非替换，不能据此保证捕获到最终修改版。
- **关闭功能：** 不再接收新会话和新捕获，尚未领取的任务暂停；已经领取的任务可能完成。已有记忆保留，清理期限继续计算，重新开启后仅恢复未过期任务。
- **旧部署迁移：** 即使以前使用过 `AgentSessions__Enabled`，也需要在网页中开启，此环境变量已不再控制开关。当前实例直接应用此开关，无需重启；定时配置刷新改为每分钟执行，只运行一个应用实例。

如需使用受管会话的生命周期、检索和状态工具，而非原生 Hook，请参考 [Skill 的 Session Memory 说明](skills/context-depot/SKILL.md#session-memory)。同一轮对话只使用一种捕获工作流。

### Pi 与 ThinkRail 扩展

在独立 Pi 的交互式终端或 ThinkRail 主聊天中，ContextDepot 扩展会在后台提交符合条件的回合。它发送用户可见的提问和最终回复原文，以及会话标识，不发送隐藏推理、工具参数或结果、附件。ContextDepot 将回合匹配到已授权的工作空间，并提取可长期保留的知识。npm 包也包含可主动检索和保存知识的 ContextDepot Skill。

**版本要求：**从扩展 `0.1.4` 起，后台捕获需要服务端支持 MCP `2026-07-28`，请先升级服务端。从扩展 `0.1.5` 起，ThinkRail 需要扩展 API `1.1`（稳定版 `v0.6.2` 已支持）。仅支持 API `1.0` 的 ThinkRail 请先升级宿主，或继续使用扩展 `0.1.4`。独立 Pi 不受 ThinkRail API 限制。

- **Pi：**运行 `pi install npm:@danvic712/pi-context-depot@latest`。
- **ThinkRail：**在 **Settings → Extensions & skills → Install package…** 中输入 `npm:@danvic712/pi-context-depot@latest`，然后启用 **ContextDepot Session Memory**。

`@latest` 安装 npm 上已发布的最新版本。需要固定版本时，将 `latest` 换成已发布的版本号。从本地版切换到 npm 时，先移除旧扩展入口；宿主只需保留一份 Skill。

自动捕获要求宿主的用户级 `mcp.json` 中仅启用一个声明了可解析 `X-ContextDepot-Key` 请求头的连接，并在该连接中公开 `session_capture`。扩展建立独立连接，不复用宿主的认证连接。请确保宿主进程能读取密钥环境变量；后台捕获不支持 `!command` 请求头、OAuth 或宿主登录态。[查看连接要求和停用方式](extensions/pi/README.md#自动启用)。

后台捕获请求默认标注 `pi` 或 `thinkrail`，显式配置的来源头优先。普通 MCP 调用由宿主发送，可用下方提示词配置连接或单独标注来源。

#### 复制提示词让 Pi 或 ThinkRail 配置

在需要配置的宿主所在机器打开本地聊天，替换两处占位项后粘贴。此步骤配置普通 MCP 调用，不会安装扩展或开启会话记忆。

```text
请在这台机器配置 ContextDepot MCP 连接。
实际发送请求的宿主：<Pi 或 ThinkRail>
ContextDepot 地址：<已有连接或实际的 https://你的服务地址/mcp>

1. 确认所选宿主的生效 MCP 配置（包括可信项目的覆盖项）和 ContextDepot 地址。
   不要只按连接别名判断。宿主、地址、生效条目或是否共享不明确时，先询问我。
   不要输出密钥。
2. 复用匹配的连接和密钥来源。首次连接时，在该宿主的用户级 mcp.json 添加
   Streamable HTTP 条目，使用我提供的地址，并让 X-ContextDepot-Key 请求头引用
   ${CONTEXTDEPOT_MCP_TOKEN}。告诉我如何让宿主进程读取该变量，不要在聊天中索要
   密钥。不要更改审批、启用状态、工具公开范围或其他服务器。
3. 仅在连接条目由所选宿主独用，而且 headers 未声明 X-ContextDepot-Agent
   （忽略大小写）时，补写该头：独立 Pi 用 pi，ThinkRail 用 thinkrail。即使模型
   是 Codex，只要 MCP 请求由 ThinkRail 发送，就用 thinkrail。保留已有显式值，
   包括空值。若两个宿主共用同一条目，不要写固定来源；告诉我区分普通调用需要
   隔离的配置。
4. 校验 JSON，只报告改动范围和仍需审批或验证的事项。告诉我如何重载连接、
   发起一次只读调用，并在启用活动采集时通过 ContextDepot 的**活动记录**页面确认来源。
```

#### 验证捕获

修改配置后重启宿主，完成一轮包含明确项目决定的对话，然后到 ContextDepot 的 **活动 → 会话捕获**查看。若有 `turnReceiptId`，也可以在原连接调用 `session_capture_status`。`accepted` 只表示已入队，不代表知识已保存；`workspace_no_match` 表示没有匹配到工作空间，不表示连接失败。

### 查看捕获结果

通过 `session_capture_status` 查看处理阶段 `processingStage` 和可选的候选结果 `candidateResults`。同一轮可能新增一条、跳过另一条。`reused` 表示复用等价记录，`rejected` 表示校验未通过。`skipped` 的原因为 `conflict` 或 `supersedes` 时，原值仍然生效。先核对当前知识，再明确要求更正。语义索引不完整或不可用时，系统可能保守跳过写入。

CaptureQuality 迁移会增加索引和修订号触发器。升级前请备份并预留建索引时间。新回合可能在原有预算内增加一次复核请求和一次批量向量请求。降级前应使用兼容版本处理完未完成的 v2 计划。

## 知识审核

从首页进入「知识审核」，或在搜索结果和阅读页标记疑点。也可以选择一个空间，检查可能重复或冲突的知识。确认前先预览变更，替代后的旧版本仍可从历史查看。

捕获证据默认关闭。在受信任的管理端打开「设置 → 会话记忆 → 允许在知识审核中查看捕获证据」，符合条件的新冲突即可进入审核队列。查看原文片段仍受保留期和来源密钥的空间权限限制。关闭后隐藏这些问题和证据，人工标记和空间检查仍可使用。

无需手动配置指纹密钥。数据库迁移将授权设为默认关闭，服务端首次启动时生成随机密钥并加密保存。授权开关和密钥都从数据库读取。若提示「证据不可用」，请检查审核设置和 Data Protection 密钥环是否完整。已有密文不会被自动替换，仍可关闭授权和使用会话记忆。

**升级与回退**　升级前请备份数据库和 Data Protection 密钥环。旧版会拒绝新增的设置键。若要回退到仅含 `KnowledgeReview` 迁移的版本，请先停止服务，保留当前备份，使用新版迁移工具将数据库回退到 `20261212054331_KnowledgeReview`，再启动旧版。回退会删除两项审核设置，保留审核记录。再次升级时应从备份恢复原密钥密文和匹配的密钥环，避免相同问题生成不同指纹。

## 后台处理

仅运行**一个应用实例**。会话捕获补扫、知识审核、索引修复、应用设置刷新和推理刷新通过同进程的 Hangfire.InMemory 每分钟执行一次。同类任务重叠时跳过，不并发执行。捕获吞吐仍受现有单轮处理上限限制，配置变更可能经过多个分钟周期才被所有后台任务使用。

Hangfire 的定义、排队任务和执行历史只保存在内存中。重启会清空这些状态并重新注册定时任务；下一周期扫描 PostgreSQL 中已有的业务队列，中断的业务工作可能等待原租约到期后再继续。不补跑错过的分钟。PostgreSQL 仍用于业务数据，但不新增 Hangfire schema 或数据库权限，也不提供 Hangfire Dashboard。

升级时先停止旧应用进程，再启动新版。启动迁移会删除数据库中废弃的 `IndexRepair:PollIntervalSeconds` 设置。应用忽略 JSON 中的 `ContextDepot:IndexRepair:PollIntervalSeconds` 和环境变量 `ContextDepot__IndexRepair__PollIntervalSeconds`，它们不再影响调度，也无需在启动前手动移除。旧的 `AgentSessions:PollIntervalSeconds` / `AgentSessions__PollIntervalSeconds` 同样被忽略。这些废弃项可从部署配置中清理；其他索引配置名仍严格校验，批次、超时和业务重试约束不变。

若回滚到依赖旧数据库设置的版本，先停止新版并回退这项清理 migration，再启动旧版。回退会恢复历史默认的 30 秒间隔，不覆盖已有设置，也不会恢复删除前的自定义值。保留全部业务数据；无需备份或迁移 Hangfire 内存状态。

## 备份与更新

空间是知识组织的最高层，在 MCP 工具中称为 Workspace。可以创建独立的根空间，也可以通过子空间组织相关知识。每把访问密钥分别获得空间授权。

如果旧数据库仍有 Depot 表，请先备份 PostgreSQL 和 Markdown 目录。升级会移除 Depot 表，并保留现有密钥、Workspace ID、授权和原位置的 Markdown 文件。如果旧数据库有多个 Depot，迁移会停止。若需回退到仍使用这些表的版本，请恢复升级前的备份。

**升级前先停服并备份。** 一起更新镜像和 Compose 文件。沿用原宿主机目录或卷，将容器挂载目标从 `/home/context-depot` 或 `/home/.context-depot` 改为 `/var/lib/context-depot`。检查旧的密钥、日志和 Markdown 路径覆盖，删除过时配置，避免读取空目录。

`CONTEXTDEPOT__DATAROOT` 指定容器内的绝对路径，默认是 `/var/lib/context-depot`。修改时请同步修改挂载目标。Azure App Service Linux 自定义容器设置 `WEBSITES_ENABLE_APP_SERVICE_STORAGE=true` 和 `CONTEXTDEPOT__DATAROOT=/home/.context-depot`，已有部署请填原有持久化目录。

让 Markdown、密钥、Skills 和译文 使用彼此独立的目录。不要将这些目录或日志放在 Web 静态目录下，也不要把日志写入上述目录。启动时会检查路径冲突，相对日志路径以应用内容根目录为基准。

支持 MCP Skills 的客户端可通过原连接发现内置的 `context-depot`。如需发布其他 Skill，在独立目录用 `npx skills` 下载并审核，将完整目录复制到数据根目录的 `skills/<name>/`，设置容器环境变量 `CONTEXTDEPOT__SKILLS__PUBLISHEDNAMES__0=<name>` 并重启。继续添加时递增索引。保留名称 `context-depot` 和 `locales` 不可用于用户包。每个包最多 512 个文件、合计 16 MiB，包含 `SKILL.md`。所有有效访问密钥均可读取已发布包及附件，禁止放入秘密、符号链接或私有数据。服务端不执行脚本。

要让客户端默认获取简体中文 Skill，在现有 MCP HTTP 请求头中加入 `Accept-Language: zh-CN`。重新列举 Skills 后，按返回的 URI 读取正文。没有匹配译文时返回原文，内置包的原文为英文。通过 `npx skills` 安装的本地文件不受请求头影响。

发布用户译文时，在数据根目录创建 `locales/zh-CN/skills/<name>.md`，可参考[内置中文译文](locales/zh-CN/skills/context-depot.md)。YAML 头仅填写译文摘要 `description` 和 `sourceHash`。后者为 `sha256:` 加原始 `skills/<name>/SKILL.md` 完整文件的小写 SHA-256 值，可用 `shasum -a 256` 计算。正文写完整译文。附件沿用原包。更新原包后需复核翻译、更新摘要值并重启服务，过期译文会被跳过。

Compose 将持久化数据保存在 `DATA_DIR` 下，默认是 `./data`：

| 目录 | 内容 |
| --- | --- |
| `data/postgresql` | PostgreSQL 数据库文件 |
| `data/context-depot` | Markdown 文档、用户 Skills、日志和加密密钥 |

使用文件复制方式备份时，先停止服务，再复制整个数据目录以保持一致：

```sh
docker compose down
# 继续之前，先备份数据目录。
docker compose pull context-depot
docker compose up -d --wait context-depot
```

请保留加密密钥，读取已保存的模型服务凭据需要原有密钥。如需固定版本，在 `.env` 中将 `CONTEXTDEPOT_VERSION` 设置为已发布的版本标签。两种部署示例都启用容器日志轮转，每个容器最多保留 3 个 10 MB 日志文件。

通过 `docker run` 部署时，除 `data/context-depot` 外，还需单独备份外部数据库。使用 `docker stop context-depot` 停止应用，拉取目标镜像后，用 `docker rm context-depot` 删除已停止的容器，再使用相同数据目录重新执行原来的启动命令。

## 常见问题

- **应用无法启动：** 运行 `docker compose logs context-depot database-init`；独立容器使用 `docker logs context-depot`。
- **客户端无法连接：** 确认客户端可以访问服务地址，地址以 `/mcp` 结尾，并通过 `X-ContextDepot-Key` 请求头传入有效密钥。
- **某个空间不可用：** 在**设置 → 访问密钥**中检查该空间是否单独授权。父空间的访问权限不会自动授予子空间。
- **无法按含义搜索：** 在**设置 → 模型服务**中检查搜索模型。关键词搜索仍然可用。
- **没有生成记忆：** 先用 `/mcp` 看连接，再在 Hooks 设置中确认两条规则已信任。检查会话记忆开关、对话模型和空间授权，然后[验证保存结果](#确认保存结果)。

## 许可证

[MIT License](LICENSE)

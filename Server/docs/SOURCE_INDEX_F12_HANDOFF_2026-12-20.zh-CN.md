# SimpleTranslatorCS 来源索引重构与 F12 工作台交接

2026-12-20 · 服务端工作区 1.5.0 · 协议 2 · 配套客户端基线 ConfigurationManager.zh-cn 2.14.1

## 可直接发给 F12 工作台 AI 的任务

> 请在 ConfigurationManager.zh-cn 现有服务端工作台中接入可选能力 `source-index-status`。先阅读本文及相邻 SimpleTranslatorCS 的实际 DTO。工作台打开时显示后台建索引进度，首次建立或强制重建期间保留草稿和权限，暂缓依赖来源的操作，完成后只刷新一次对应身份的目录。普通后台刷新期间可继续使用上一份完整快照。请处理重载成功但目录暂时为空、旧服务端、Fika 玩家、断线换服、冲突和重复请求。保持原有权限检查、同步、回执和计费任务保护。不要重发写入或付费请求。补充模拟响应和界面测试，分别检查 Mono、IL2CPP 与使用同一接口的网页工作台。

本轮只改了服务端、配置模板、测试和文档，未改 F12 和网页客户端，未部署服务器。新旧构建均可能显示 1.5.0。用 `features` 判断能力，不能靠版本号判定是否包含修复。配套差异文件 `source-index.patch` 的基线是本轮开始时的工作区，包含原有未提交修改的上下文。当前工作区已经包含本轮改动，无需再应用补丁。

## 问题及处理结果

旧版在服务器启动时同步扫描兄弟模组的 JSON/JSONC。每匹配一个候选 ID，评分逻辑又搜索整行。单行内包含大量引用时，耗时接近平方增长。换行还可能让数组内的普通引用比真实定义得分更高。其他模组也能触发该问题，服务端没有写死任何 PBT 目录或名称。

- 启动仍同步注册已有译文和可用领域，来源识别交给后台任务。读文件、解析和写索引缓存都在工作台锁外进行。锁内只调度或发布索引，目录生成和原有译文事务仍按原来的锁保护。
- 普通目录、任务目录或分页校对请求在距上次完工 30 秒后可触发增量检查。没有常驻的 30 秒轮询。正在检查时提供上次完整快照，完成后整体替换。重建会话时取消旧任务，旧结果无法写回新会话。
- 管理员 `reload` 绕过缓存。为兼容旧客户端，服务端在锁外最多等待索引 250 ms，再执行原有译文重载。这个时间只限制等待索引的步骤。若索引仍未完成，响应的 `catalog` 为 null。正在普通扫描时收到强制重建，会在其后合并执行一次强制扫描。
- 首次建立和强制重建期间，暂停依赖来源的目录与保存。拉取、实时同步和手动文件管理继续可用。已运行的翻译任务会在批次检查点异步等待，发请求前检查原文、来源和缺译资格，提交前再次核对来源与当前目录修订。若状态在两次检查之间变化，写入仍可能因冲突被拒绝。
- 分组依据仍是启发式判断。精确的 `_id` 或 `id` 字符串值优先于完整 ID 属性名，之后才是一般引用或文本中的 ID。同级按最高分证据的次数，再按模组名排序。没有定义时保留原来的引用兜底，无证据时返回 `base-game`。单独的 locale 域仍为 `other-locales`。客户端不可从文件名倒推所有者。

## 响应约定

先按现有流程读取 `/simpletranslator/v1/capabilities`。仅当 `features` 包含 `source-index-status` 时启用新逻辑。没有新增路由，没有改变管理员密钥、会话和 Fika 的验证规则。下表使用 `/simpletranslator/v1/workbench/` 前缀。

| 路径 | 本次变化 |
| --- | --- |
| `access` | 成功时包含 `isAdmin`、`pullCooldownSeconds` 和 `sourceIndex`，可在已有身份验证流程中轻量检查进度。普通玩家的 `isAdmin=false` 不代表索引失败 |
| `catalog` | 成功仍是带 `revision` 的裸快照，无需 `ok=true`。新增 `sourceIndex`，未就绪时返回下面的业务错误 |
| `contribution-catalog` | 获准的玩家目录保留 `ok=true` 和已过滤条目，附加 `sourceIndex`。不返回管理员文件列表 |
| `review` | `page>0` 的分页结果附加状态。旧非分页查询保持原格式 |
| `reload` | 顶层包含 `sourceIndex`。即使 `catalog=null`，也要先按原有逻辑应用 `values`、`removedKeys` 和 `restartRequired` |
| `save`、`review-save`、批准投稿、手工提交、翻译任务启动等 | 通过原有校验后若索引不可用，可能返回索引业务错误。权限、请求参数、限流及已有任务/投稿回执仍须按各自字段处理 |
| `live`、`pull`、`locale-notify` | 继续用原有译文同步协议。来源索引就绪不会单独推送语言表通知 |

### 首次扫描时的目录响应示例

```json
{
  "ok": false,
  "indexPending": true,
  "retryAfterSeconds": 2,
  "error": "正在建立来源索引（37/120），请稍后刷新目录。",
  "sourceIndex": {
    "state": "building",
    "ready": false,
    "totalFiles": 120,
    "processedFiles": 37,
    "cachedFiles": 28,
    "skippedFiles": 1,
    "retryAfterSeconds": 2
  }
}
```

### 服务端已重载译文，后台仍在建索引

```json
{
  "ok": true,
  "liveApplied": true,
  "applied": 1,
  "locale": "ch",
  "values": { "example Name": "示例" },
  "removedKeys": [],
  "restartRequired": false,
  "sourceIndex": {
    "state": "building", "ready": false,
    "totalFiles": 120, "processedFiles": 41,
    "cachedFiles": 0, "skippedFiles": 0, "retryAfterSeconds": 2
  },
  "catalog": null
}
```

### 状态与操作

| state | ready | 客户端处理 |
| --- | --- | --- |
| `building` | false | 显示“正在建立来源索引”，暂停新任务及依赖分组的保存。等待建议的 2 秒，再查状态 |
| `refreshing` | true | 保留可用快照，可显示“正在检查模组变化”。完成后重新获取一次目录并比较 revision |
| `ready` | true | 就绪。即使跳过了部分文件也可使用，提示用户检查服务端日志 |
| `failed` | false 或 true | 全局构建失败。为 true 时仍有上次快照。为 false 时不提供新目录，错误中 `indexPending=false`。提示检查日志，约 30 秒后允许重试 |

文件枚举期间 `totalFiles` 可为 0，先显示不确定进度。已处理数包括命中缓存和跳过的文件。这些计数按每轮扫描重置，不能拿已处理数等于总数代替 `ready`。响应不包含服务器文件路径。过期检查由目录类请求触发，`access` 在无可用索引时也可触发到期重试。不要使用 `reload` 轮询。

## F12 下一步改动位置

1. `src/Integration/ServerTranslationFeature.cs` 复用 `SupportsFeature`。在 `src/Integration/ServerWorkbenchClient.cs` 增加可选状态 DTO，处理 `RefreshAccessAsync`、`RefreshAsync`、`ParseSnapshot`、`ReloadAsync`。旧服务端省略该字段时沿用现有行为。
2. `PostCheckedAsync` 当前会把大部分 `ok=false` 转成普通异常。保留未授权、限流和任务不存在的分支，在丢掉 JSON 前识别 `indexPending` 与 `sourceIndex`。只将只读目录请求转为等待，其他操作保留错误和用户输入。不要清除管理员密钥或重启任务。
3. 复用原有连接代次、`BeginOperation` 和 `CheckOperation`。同一连接只运行一个可取消的等待流程。按建议间隔查询 `access`，面板关闭、退出、换服、切换身份后停止。设置等待上限并提供手动刷新。进度就绪后按权限请求 `catalog` 或 `contribution-catalog`。延迟任务应在原刷新操作退出后再触发，避免撞上 `_refreshing` 提前返回。
4. `src/Workbench/TranslationPanel.cs` 及 `TranslationPanel.Start.cs`、`TranslationPanel.Player.cs` 在没有快照时也要显示进度。保留输入、已选分组和草稿，更新后只保留仍存在的 ID 和分组。若修订变化，重新核对英文原文及资格，由用户确认后再写入。
5. `WithFollowupAsync` 先应用同步，再刷新目录。重载已经成功而目录为空时只延迟读取目录。不要再次发送重载、保存、批准或可能计费的请求。不要把索引等待显示成鉴权失败、零条待翻或译文未生效。
6. 独立网页工作台若另有 HTTP 封装，核对其响应解析与 F12 是否一致。找出实际消费服务端目录的代码，再决定修改位置。保留现有 Fika 玩家通道、请求编号去重、投稿回执和写权限限制。

## 服务端文件及维护边界

| 文件 | 本轮职责 |
| --- | --- |
| `src/Workbench/SourceJsonScanner.cs` | UTF-8 流式读取、BOM、JSONC 注释、尾随逗号、转义、分块续读和证据计分 |
| `src/Workbench/WorkbenchSourceIndex.cs` | 遍历一级模组、按文件隔离、过滤目录、归并证据、进度与慢文件日志 |
| `src/Workbench/SourceIndexCache.cs` | 缓存版本、候选集合指纹、文件大小和 UTC 修改时间、临时文件原子替换 |
| `src/Workbench/SourceIndexSession.cs` | 后台调度、合并重复刷新、原子发布、取消和进度状态 |
| `src/Workbench/TranslationWorkbench.cs` | 初始化、状态响应、保存保护、校对、重载和任务检查点 |
| `src/Workbench/SimpleTranslatorRouter.cs`、`WorkbenchContributions.cs`、`src/Providers/ServerTranslationExecution.cs` | 能力声明、玩家目录及回填、任务启动和批次复核 |
| `src/Startup/ModConfig.cs`、`SimpleTranslator.cs`、`config.jsonc` | 读取排除列表并接入服务端日志 |
| `tests/SimpleTranslatorCS.Tests/` | 新增 `SourceIndexTests.cs`，同步 `S0RegressionTests.cs` 能力断言和 `TranslationWorkbenchTests.cs` 初始化等待 |
| `docs/` | 玩家手册、AI 接手指南、文档导航和本交接文档 |

- 默认 `"sourceIndexExcludedMods": []`。只识别 `user/mods` 一级文件夹全名，忽略大小写，配置变更需重启。跳过自身目录、重解析点、`.git`、`cache`、`logs` 和 `node_modules`。现有译文照常读取。
- 扫描器从 64 KiB 缓冲开始，单个未解析片段最多 4 MiB，JSON 深度最多 128，单文件最大 128 MiB，解析预算 5 秒。预算在读取前后及每 1024 个标记检查，不能中断操作系统已经阻塞的磁盘读取。超限、格式错误或扫描中发生变化的文件整份弃用。UTF-16 等非 UTF-8 文件建议转为 UTF-8。
- 日志前缀为 `[文本汉化][来源索引]`。耗时达到 250 ms 的文件记录相对路径、大小和耗时。每轮逐条显示最多 20 条文件或目录警告，余下汇总。跳过有问题的文件可能导致来源回退，保存前请核对分组。
- 缓存为 `cache/workbench/source-index.json`，只存相对路径、指纹、候选 ID 和评分。最多缓存 5 万个文件、30 万条文件内 ID 记录，文件上限 32 MiB。损坏时重新扫描，写入失败仍能使用当轮结果。大小与修改时间均未变的内容改动可用手动重载排除。调整计分算法时更新 `SourceIndexCache.Schema`。无需删除译文记录或其他缓存。

## 验证和后续验收

三个 Release 目标各通过 150 项测试，无跳过。两项目的共享源码校验通过。以下命令从 SimpleTranslatorCS 根目录按顺序执行，当前工作区已有恢复好的依赖。新环境先恢复依赖，5.0 BE 需要匹配的本机运行时。

```powershell
foreach ($target in @('4.0','4.1','5.0be')) {
    dotnet test tests/SimpleTranslatorCS.Tests/SimpleTranslatorCS.Tests.csproj --no-restore -c Release "-p:SptTarget=$target" -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw "Failed $target" }
}
& ./tools/Verify-Foundation.ps1 -OtherProject ../ConfigurationManager.zh-cn
```

在 .NET 10.0.16 下用 SPT 4.1 DLL 直接调用来源索引。样本为包含 32,000 个不同的 24 位十六进制候选 ID 的 JSON 数组，以逗号加空格或逗号加换行分隔，两份均为 896,000 字节。每种取三次中位数，新版强制重建，包含写入缓存。

| 格式 | 旧版 12 月 12 日构建 | 本轮重构实测 |
| --- | ---: | ---: |
| 单行 | 1,899.42 ms | 46.80 ms |
| 多行 | 42.07 ms | 44.10 ms |

另一个专项测试用 8,000 个不同 ID 重复 40 次，单行共 8,640,001 字节。一次 4.1 测试的冷扫描为 122 ms，复用缓存为 15 ms。时间用于说明量级，测试断言关注完整性和归属。没有取得报告者的 PBT 原始文件，未启动游戏、进行 Fika 联机或调用真实翻译接口。

建议下一轮用模拟响应覆盖以下场景，再用实际 PBT 数据做启动和重载验收。

- [ ] 旧服务端没有能力位时按旧流程加载，管理员和玩家都能读取获准的内容。
- [ ] 首次 `building → ready`、普通 `refreshing → ready`、`failed` 有无可用快照、零文件和跳过文件。
- [ ] 重载返回 `ok=true, catalog=null` 时译文同步成功，随后目录只刷新一次。
- [ ] 切换服务器、关闭面板和切换管理员身份后，旧请求不会覆盖新快照。
- [ ] 付费请求期间触发重载，旧修订保存被拒绝时保留用户输入，不重复计费或自动提交。
- [ ] 用真实 PBT 冷启动、热启动和手动重载，记录耗时、跳过文件数、来源分组与输出文件名。

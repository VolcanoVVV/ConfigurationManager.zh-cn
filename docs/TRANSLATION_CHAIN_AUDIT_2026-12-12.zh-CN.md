# F12、网页汉化工作台与 SimpleTranslatorCS 联动审核

2026-12-12 · ConfigurationManager.zh-cn 与网页 2.14.2 · SimpleTranslatorCS 1.5.0

> 本文记录改动前的复现结果。后续修改、升级步骤与保留限制见[统一翻译规则与词条身份](TRANSLATION_RULES_V2.zh-CN.md)。

## 发布判断

三端已能完成采集、翻译、审核、落盘和刷新。建议保留现有架构，优先修复会导致**译错对象、漏译、错误放行和付费请求失败**的环节。对跨版本复用、同名枚举和无人值守大批量任务，建议在下列 P1 验收通过前保留人工抽查。

本次按两个仓库的当前工作区审核，含未提交的权限、批次和网页连接改动。提交基线分别为 `5360864` 和 `cc9703e`。下文路径默认相对客户端仓库，`Web/` 指 `tools/web-workbench/`，`ST/` 指相邻的 SimpleTranslatorCS 仓库。行号对应本次工作区。报告中“复现”指临时数据上的实际执行结果，“代码检查”指由调用链确认的风险，未推定发生频率。

## 一、到底由谁翻译、由谁保存

| 入口 | 翻译请求与术语 | 保存与生效 | 主要差异 |
|---|---|---|---|
| F12 插件设置 | 客户端调用供应商，读取本机术语 | 按插件、译文层写 JSONC，刷新 F12 | 只认已采集的设置，动态控件需要实际绘制 |
| 网页 F12 | 网页本机进程复用客户端翻译核心，读取本机术语 | 网页写草稿，游戏检查后逐插件保存并回执 | 每批翻译最多 30 条，单份草稿最多 100 条。跨插件存在部分成功状态 |
| 网页离线 CFG | 网页解析 CFG，AI 使用本机术语 | 下载单插件 `_API.jsonc`，需要与已有文件合并 | 每次最多 120 字段。没有运行时类型全名、自绘控件和实际显示别名 |
| F12 服务端任务 | 客户端提交本次参数和凭据，ST 调供应商，读服务端术语 | 管理员任务保存，符合政策的玩家任务进审核队列 | 供应商配置版本、目录版本、任务归属和取消在服务端处理 |
| 网页经游戏投稿 | 网页本机翻译服务端快照，使用本机术语 | 网页只暂存 manual，F12 预览并投稿，服务端审核后发布 | 玩家会话、连接标识、快照、投稿回执参与校验。Fika 受管理员访问限制 |
| 网页管理员直连 | 网页本机翻译，使用本机术语 | 直接调用 ST 保存，可选人工、AI、机翻层 | 有管理员权限即可发布，不经过游戏投稿队列。保存后要刷新目录 |

**产品含义。** 同一条游戏文本从不同入口处理，最终层级、是否待审、使用哪份术语、谁持有任务和停止按钮作用范围都可能变化。建议在发起前和回执中固定展示“由谁请求 · 术语来源 · 目标层 · 审核或发布 · 生效方式”。保留玩家投稿与管理员发布的权限边界。

验证入口见 `src/Integration/ServerWorkbenchClient.cs:308–330, 762–803`、`src/Workbench/WebWorkbenchBridge.cs:270–315, 343–408, 438–508`、`Web/Program.cs:353–405, 548–645`、`ST/src/Workbench/SimpleTranslatorRouter.cs:198–226`、`ST/src/Providers/ServerTranslationExecution.cs:528–550, 735–790`。

## 二、优先修复的五个问题

### P1-1　语境变了，旧草稿仍能写入〔跨端复现〕

临时插件的 `Mode` 原属 Audio，说明为 `Speaker output mode`。由客户端导出，真实网页接口保存“扬声器模式”草稿。保持 GUID 和键不变，把当前分类改成 Graphics、说明改成 `Screen render mode`，在游戏重新导出快照前调用客户端应用草稿。结果为“已保存 1 条”，新显示值仍为“扬声器模式”。

唯一名称的存储键通常只有显示名。名称的 Context 只含字段标签和存储键。分类与说明提示虽已导出，却未参加草稿应用时的当前语境判断。基准匹配也只看 Source 和 Context。已正确实现的快照版本、源文本、目标层旧值检查无法覆盖此情形。

**修复与验收。** 为字段建立稳定身份，优先使用插件 GUID 和原始 ConfigDefinition 的 Section、Key。另记录会改变含义的分类、完整说明哈希、候选类型和用途。回写与基准跟踪共同使用。相同名称迁组应提示复核，纯版本号变化且文本与语境相同可继续复用。旧格式缺信息时允许预览和人工确认。

证据见 `src/Localization/JsoncLocalization.cs:720–760`、`src/Localization/LocalizationModels.cs:102–108`、`src/Localization/TranslationTracking.cs:23–50`、`Web/Program.cs:582–587, 917–920`、`src/Workbench/WebWorkbenchBridge.cs:372–383`。

### P1-2　同名枚举跨插件串译〔客户端 DLL 复现〕

两个插件分别使用 `A.Mode.Auto` 和 `B.Mode.Auto`，传统词典都用短名 `Mode.Auto`，分别保存“自动驾驶”和“自动调整”。第二个插件按工作项预览为“自动调整”，按实际枚举绘制方法查询却为“自动驾驶”。网页快照中两个枚举的 manual 均为空。

绘制入口只传 Type 和成员名，枚举查询会遍历全局快照并接受短名，先命中的词典胜出。工作项路径有插件与短名别名约束，传统词典库存查询又只读取全名。普通枚举、Flags、BetterBepInEx 均调用这套绘制查询。即使使用全名，多个插件共用同一个枚举类型仍需区分所属插件。

**修复与验收。** 把正在绘制的设置所属 GUID 传入枚举解析器。限定插件后先匹配完整类型名，再允许该插件内唯一的短名。悬空或歧义时显示原文并记录诊断。统一库存、预览、网页与实际绘制。交换插件加载顺序、增加嵌套枚举和同类型跨插件用例，结果应保持一致。

证据见 `ConfigurationManagerZhCnPlugin.cs:437–450, 473–478`、`src/Integration/BetterBepInExCompatibility.cs:365`、`src/Localization/JsoncLocalization.cs:289–302, 968–976, 1058–1074, 1129–1144`。

### P1-3　网页“只看未译”会漏掉真正缺译的条目〔跨端复现〕

1. 传统词典原本把 `Enable feature` 译为“启用功能”。建立基准后把说明改成 `Disable feature`。游戏正确回退到新原文，F12 库存判为无有效译文，但导出快照仍写入 `manual=启用功能` 且标注“已修改”。请求网页 `missing=true`，列表实际没有 Description。
2. ST 将中文槽仍等于英文原文的词条纳入缺译目录，临时目录已验证。经游戏导出时直接把 Chinese 放进 manual，网页又按非空过滤。代码检查表明这类条目会被隐藏。管理员直连没有填该字段，两个入口会给出不同清单。

**修复与验收。** 分开保存原始层值、有效性、实际显示来源和失效原因。由 F12 的库存判定及 ST 的目录资格决定缺译，网页消费显式状态。保留旧译文供比对，避免丢失并发保护所需的原始值。验收应逐个比较三端条目 ID 集合，涵盖人工明确保留、旧手工词典、临时机翻、过期覆盖和待审状态。

证据见 `src/Localization/JsoncLocalization.cs:305–319, 483–503`、`src/Workbench/WebWorkbenchBridge.cs:227–243, 279–283`、`Web/Program.cs:473–483`、`Web/wwwroot/workbench.js:919`、`ST/src/Workbench/TranslationWorkbench.cs:671–696`。

### P1-4　受保护内容可能改变含义，服务端还存在反向误拒〔两端校验器复现〕

| 原文与回填 | 实测 | 建议 |
|---|---|---|
| `Wait 250 ms` → 等待 250 秒 | 两端放行 | 数字和单位绑定，允许 ms ↔ 毫秒，禁止 ms ↔ 秒的等值照搬 |
| `Range -10` → 范围 10 | 服务端放行，F12 的 `-10 to +5` 也能丢符号 | 识别一元正负号、区间和倍率 |
| `Press K` → 按下 J | 两端放行 | 在明确按键语境保护单键，避免把普通字母都锁住 |
| `Use config/foo.ini` → 使用 config/bar.ini | F12 放行 | 扩充相对路径与斜杠路径识别 |
| `Set {Name}` → 设置 {name} | 网页服务端模式及 ST 放行 | 占位符按原始大小写比较，快捷键另行规范化 |
| `Label\n` → `标签\n`，末尾为真实换行 | 客户端裁掉换行并放行，ST 拒绝 | 先拆出边缘空白，校验正文，再恢复格式。存储时也应保留 |
| `Press F12` → 按下 F11、`Value {0}` → 值 {1} | F12 正确拒绝 | 保留为对照回归组 |

当前主要比较标记集合、标签顺序和换行数。建议共享一份有类型的标记解析与测试数据，分开配置 F12 和游戏文本规则。只对确定的结构性错误拦截。目标为中文时，类似 `Mode` → `Mode!` 的弱变化应进复核队列，避免对品牌和缩写一律强制中文。

证据见 `src/Translation/TranslationSafety.cs:21–52, 115–132, 161–219, 298–318`、`ST/src/Providers/ServerTranslationExecution.cs:29–45`、`ST/src/Workbench/TranslationWorkbench.cs:456–458`。

### P1-5　Claude 默认请求模板与供应商协议冲突〔参数实测及官方文档〕

从本地预设生成 Claude 请求，默认带 `response_format={"type":"json_object"}`。客户端和服务端默认启用，网页常规页默认勾选，离线 CFG 没有开关且沿用开启状态。[Anthropic 兼容接口说明](https://platform.claude.com/docs/en/cli-sdks-libraries/libraries/openai-sdk)明确指出该值会返回 HTTP 400，结构化输出仅接受符合要求的严格 JSON Schema。这里核对了出站参数和协议，未向供应商发起收费请求。

**修复与验收。** 在共享策略按供应商和模型声明输出能力。先对 Claude 省略不兼容字段，继续使用提示词与本地逐条校验。需要强约束时再按其支持范围生成 Schema。常规页面可先关闭 JSON 输出，离线 CFG 需修复模板或换兼容预设。自动化测试对三个入口捕获最终请求体，确保不发送冲突参数，也不要在 400 后盲目重发。

证据见 `Shared/TranslationProviderPresets.cs:14–24`、`Shared/TranslationRequestPolicy.cs:25–39`、`ConfigurationManagerZhCnPlugin.cs:187`、`Web/Program.cs:872–880`、`Web/wwwroot/workbench.js:1599–1600`、`ST/src/Providers/ServerTranslationExecution.cs:80, 283–289`。

## 三、F12 各类键值的翻译规则

F12 把一个设置拆成多个独立显示字段。以插件内唯一的 `[Graphics] Mode` 为例，运行时通常生成 `setting|Mode|Category`、`setting|Mode|DispName`、`setting|Mode|Description`。跨分类重名时使用 `[分类]名称`，仍重复时尝试从底层配置取得稳定键。离线 CFG 始终用限定键。翻译写入以 GUID 分隔的词典，运行时配置项仍用原始标识。

| 输入类型 | 进入翻译的部分 | 需要保留及边界 |
|---|---|---|
| 插件、分类、设置项 | PluginName、Category、DispName、Description | 分类按设置存储，同插件同源分类可在请求中去重。插件标题可参考前两条非空说明 |
| Boolean | 名称、分类、说明，通用开关界面走 UI 文字替换 | true/false 及默认值保持原状 |
| 整数、浮点、范围、滑条 | 标题、分类、说明、可见静态标签 | 数值、上下限、步长和实际赋值不进普通翻译字段，说明中的符号和单位需补强 |
| 普通字符串、路径、自由输入 | 名称、说明及分类 | 不把当前输入或默认值当翻译素材。若开发者在说明或控件标题中嵌入内容，该文字仍可能进入队列 |
| 枚举、Flags | `enum|完整类型|成员`，按成员翻译 | 不改成员名、底层数值和组合位。Flags 绘制跳过零值，组合项与大整数需要实机抽查 |
| 非枚举下拉列表 | 含字母的候选项进入 `CustomControls[设置键][原文]` | 只改标签，候选原对象保持不变。纯数字候选过滤。离线 CFG 当前跳过 String 等基础类型候选 |
| KeyCode、KeyboardShortcut | 标题、说明、通用控件文字，真正枚举可采集成员 | 保留组合键和绑定值。允许原样返回的键名有白名单，未穷尽全部平台键码 |
| Color、Vector、复合对象 | 标题、说明和可捕获静态文字 | 不翻译分量、颜色值和序列化内容。自绘控件按实际绘制路径决定 |
| 自绘按钮、标签、开关 | 已观测到的可识别标签，按设置键和原文保存 | 每插件 256、每设置 64、单条 512 字符。运行时新标签含任意数字就被视为动态，手动捕获后仍不参加普通批量和网页导出 |

主要显示顺序为人工覆盖、传统人工、AI、持久机翻、临时机翻、原文，受层开关与基准约束。自定义控件的 ResolveCustom 未走传统人工词典，同名枚举的短名处理也有例外。建议把实际命中的层和跳过原因直接放到预览行。

证据见 `src/Localization/LocalizationModels.cs:43–87, 211–281`、`src/Localization/JsoncLocalization.cs:211–249, 719–784, 957–986`、`ConfigurationManagerZhCnPlugin.cs:437–519, 532–549`、`Web/CfgImport.cs:45–130`。

### 本机 CFG 抽样

使用现有 CfgImport.Parse 读取四个调试目录 `BepInEx/config` 顶层、带标准 Plugin GUID 头的 CFG。仅统计类型注释和解析结果，不记录设置值。不同版本可能重复安装同一插件。

| 目录 | 带 GUID 且解析成功 / 顶层 CFG | Setting type 注释 | 带明确候选的设置 | 其中 String 候选设置 | 导出的枚举成员 |
|---|---:|---:|---:|---:|---:|
| 3.11 | 43 / 44 | 2,047 | 129 | 6 | 643 |
| 4.0 | 52 / 54 | 2,280 | 103 | 3 | 1,280 |
| 4.1 | 45 / 47 | 1,943 | 156 | 34 | 979 |
| 5.0 BE | 9 / 10 | 788 | 44 | 2 | 477 |
| 合计 | 149 / 155 | 7,058 | 432 | 45 | 3,379 |

149 份文件都能建立队列。45 个 String 候选设置会被离线枚举逻辑跳过，约占有候选设置的 10.4%。这并非 45 个已确认漏译的可见标签，部分可能是标识符。建议在离线预览单列类型、候选和跳过原因，优先用 F12 快照核对实际存储键，再允许导出 CustomControls。不要默认翻译赋值行。

## 四、API 核心模块与稳定性

### 已有保障

- 两个仓库的共享源码校验都通过。F12 和网页直接编译同一份 TranslationClients、TranslationSafety，ST 有独立的请求、解析和落盘实现。共享参数策略、模型发现、术语和预算代码可继续复用。
- AI 路径按条数和字符预算拆分，用临时 ID 对应译文。发出前预留请求和 token，缺 usage 时保留预留值。限流和部分服务错误可按配置重试，超时及无效翻译不会自动整批重发。服务端保存前复查词条资格，按修订号防止旧目录写入。
- F12 网页草稿按旧值检查并发修改，跨插件逐个提交，失败时能出部分成功回执。网页直连使用独立目录和管理员验证，游戏投稿有独立回执。上述路径建议保留。

### P2 优化清单

| 问题与证据 | 用户影响与建议验收 |
|---|---|
| 自动同步失败后缺少同版本补偿。客户端先消费通知，失败时没有放回，同一版本的后续通知又被去重。见 `src/Integration/ServerLocaleSynchronizer.cs:59–63, 99–104, 135–136, 182–210` | 网络瞬断或语言管理器未就绪后可能一直等到下次发布。分开记录已观察、待处理和已应用版本。失败时有限退避重试，切服、关闭同步时取消。测试应经 Tick 驱动恢复，现有 LiveSyncTests 是直接再次调用 RunAsync |
| 直连静默丢弃超过 4,000 字符的原文。临时 ST 目录给出 3 条，含 4,001 字符说明，直连仅见 2 条。ST 保存单条允许 50,000，网页草稿译文上限为 4,000。见 `Web/DirectServerConnection.cs:92–104`、`Web/Program.cs:569, 608`、`ST/src/Workbench/TranslationWorkbench.cs:451` | 长条目从目录消失，其他入口也可能付费后无法暂存。展示跳过数量和原因，在请求前标记无法保存的条目，支持长文本独立校对或分段后整条验证 |
| 三条 AI 路径的上下文不等价。`src/Translation/TranslationClients.cs:524–545` 主要发送 field 加设置键或枚举成员，并未把完整枚举类型放入请求。`Web/Program.cs:950–965` 把 Custom 重建为 Setting 且丢失所属键。网页和 F12 手工提示词只给编号与原文 | 同名 Auto、Default、Mode 缺少用途。建立统一输入结构，携带插件、分类、设置名、类型、说明摘要、同组候选、游戏文本域和字段。手动导出也保留这些上下文，只允许返回 ID 到译文的映射 |
| 游戏文本术语与校验冲突。网页读本地示例能命中 Scav → 拾荒者，但 ServerGameText 与 ST 要求保留 Scav。实测 `Loot Scav` → 搜刮拾荒者、`PMC ready` → PMC已就绪 均遭 ST 拒绝。ST 自带 AI 提示词未明确列出这些边界。见 `Web/Program.cs:809–816, 837`、`src/Translation/TranslationSafety.cs:75–86`、`ST/src/Providers/ServerTranslationExecution.cs:29–45, 268–283` | 需为游戏文本和插件设置分别过滤术语，生成提示词时排除与保护规则冲突的条目。对英文缩写与汉字相邻的格式明确是否允许，提示和校验同步修改 |
| 网页离线回填用 JSON.parse，重复键会保留最后值。F12 手动回填拒绝重复键，AI 客户端隔离坏 ID，ST 对重复 ID 拒整批。见 `Web/wwwroot/workbench.js:1334–1349`、`src/Translation/TranslationExchange.cs:25–49`、`src/Translation/TranslationSafety.cs:298–318`、`ST/src/Providers/ServerTranslationExecution.cs:328–345` | 让后端先读原始 JSON 并报告重复、缺失、多余和非字符串 ID，再决定部分接收。手动回填显示批次标识，防止不同队列的 t1 混用 |
| 网页检查点指纹未包含输出上限、JSON 开关、提示模板版本，且同一工作区只读取上一份检查点。见 `Web/Program.cs:838–890`。F12 标题跨插件集中翻译，等待整个标题任务返回后才逐个保存，见 `src/Translation/TranslationBatch.cs:100–130` | 改参数时可能复用旧结果，切批或取消时也可能失去已完成的部分。将译文复用与消费账本分开，按任务和稳定条目保存，每个成功子批立即持久化。验收取消第二批、重启、改参数、换批再返回时不重复消费已确认结果 |
| “紧急停止 API”按进程和 AI 路径生效。网页只在 AI 模式显示，机翻另有取消等待。百度、有道逐条发请求，子批后段失败时前段成功结果可能未交回。见 `Web/wwwroot/workbench.js:112–127, 278, 341`、`Web/Program.cs:619, 819–826`、`src/Translation/TranslationClients.cs:392–417`、`ST/src/Providers/ServerTranslationExecution.cs:405–445` | 明确按钮覆盖哪些任务，界面区分已取消等待、已阻止后续请求、服务端已确认停止。机翻按实际请求记账和保存，先预检整批长度。验证第 2 条超限时不会丢失已计费的第 1 条 |
| 模型控制项显示与实际请求不同。用 128 生成参数时实际输出上限被抬至 256。Gemini 的 off 映射 low，通用适配器可能不发送推理参数。见 `Web/wwwroot/index.html:245`、`Shared/TranslationRequestPolicy.cs:25–52` | 显示实际生效值和不支持的项。增加脱敏请求预览、模板能力测试和明确的预算停止原因。避免向用户保证所有模型均可关闭推理 |
| Flags 绘制异常路径在 catch 后回退原始绘制，若中途抛错，已经打开的布局组可能未闭合。见 `ConfigurationManagerZhCnPlugin.cs:482–519` | 用 finally 对称关闭已开启的组并恢复 GUI 状态。补测高位枚举、组合值、窄窗口、缩放和设置回调抛错。此项仅代码检查 |

### 模板核对范围

共享目录当前为 10 个 AI 预设、6 个机翻预设，网页按 AdminOnly 筛为 8 个 AI、5 个机翻。已在本机生成 10 个 AI 预设的参数，未给任何外部供应商发送原文或凭据。除 Claude 冲突外，抽查了 [DeepSeek 的推理控制](https://api-docs.deepseek.com/guides/thinking_mode/)、[OpenAI 默认模型的推理档位](https://developers.openai.com/api/docs/models/gpt-5.6-luna)和[通义千问的结构化输出能力](https://help.aliyun.com/zh/model-studio/qwen-structured-output)。同一供应商的不同模型也有功能差异，不能据此认定全量预设均能在线调用。

## 五、测试证据和发布验收

| 范围 | 结果 |
|---|---|
| 客户端编译 | Mono 使用 3.11、4.0、4.1 本地引用构建成功。5.0 BE IL2CPP 构建成功，出现 ServicePointManager 过时警告 |
| 客户端回归 | RegressionTests 输出 552 条回归断言通过，另打印 53 条审计断言通过。4.1 安装目录的原版 ConfigurationManager 下拉框布局和指令检查通过。IL2CPP 条件编译的模拟 AI、机翻、术语和模型查询通过 |
| 网页 | Release 构建、Python 回环工作流、Chrome 测试通过，覆盖草稿、HTTP/HTTPS 直连、API 声明、跨页选择、停止恢复、200% 控件及最后标签页退出。HTTPS 用例初次在沙盒握手失败，在沙盒外原样重跑通过 |
| 服务端 | `dotnet test tests/SimpleTranslatorCS.Tests` 分别指定 4.0、4.1、5.0be，三轮各 134 项通过，零跳过。相同套件在三个目标上重复运行 |
| 补充联动 | 真实客户端 DLL 导出 → 真实网页进程查询、暂存 → 临时目录转交草稿 → 客户端应用。另用临时回环宿主把网页 DirectServerConnection 与 ST 实际能力、准入、目录和保存方法连接，保存 1 条、内存中文表更新、旧修订重提被拒。宿主替代了 SPT 网络路由和玩家会话 |
| 明确未测 | 未启动 EFT、SPT 或 Fika 多人实例。未做真实供应商扣费、外网延迟和长时间压力测试。本机没有找到 BetterBepInEx.dll 供单独实测。未覆盖所有第三方自绘方法与动态显示组合 |

建议按以下次序验收。

1. 先用 P1-1 至 P1-3 的固定样例同时比对游戏显示、库存、网页缺译列表和落盘层值。要求不串插件、不静默套用旧语境、不遗漏过期条目。
2. 把 P1-4 的正反例作为两端共享测试集，并给每种 API 预设增加请求体断言。Claude 三个入口、长文、重复 ID 和中断续传应在发版前跑完。
3. 在 4.1 Mono 和 5.0 BE 实机各做一次 F12 → 网页 → 游戏闭环。另测 Fika 管理员和玩家各一端，覆盖投稿、审核、掉线、切服、语言初始化延迟、删除译文与再次同步。最后确认除用户主动操作外，原始 CFG 值和快捷键没有变化。

本次只新增审核文档，未修改产品源码或部署到游戏。复现探针、临时词典和构建验证使用隔离目录或项目构建输出。

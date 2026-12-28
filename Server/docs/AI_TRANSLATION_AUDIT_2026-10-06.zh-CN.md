# 两个汉化项目的 AI 翻译检查

后续状态：检查报告记录的是优化前状态。用户随后授权的实现已进入 1.12.0 / 2.12.0，见 [优化与维护说明](TRANSLATION_OPTIMIZATION_2026-10-06.zh-CN.md)。下面保留原始发现，便于对照。

检查日期：2026-10-06。检查对象：当前工作区 SimpleTranslatorCS 1.11.0、ConfigurationManager.zh-cn 2.11.0，包含尚未提交的代码。本次仅增加检查报告，没有修改功能、供应商配置或游戏译文，也没有调用收费 API。

## 1. 结论与实际职责

服务端游戏文本已实现“客户端发起、发起者提供自己的密钥、服务端执行和保存、普通玩家贡献需审核”的主流程。但没有实现“每位玩家自带自己的 API 地址和模型”，也没有给普通玩家提供粘贴现成译文的贡献入口。F12 插件设置是另一条独立的客户端翻译流程。

| 工作 | 服务端游戏文本 | F12 插件设置 |
| --- | --- | --- |
| 收集原文 | SimpleTranslatorCS 扫描已加载 SPT 数据库 | ConfigurationManager 收集本机插件字段 |
| API 地址、模型 | 服务端 translation-providers.jsonc 统一指定 | 玩家在客户端选择或输入 |
| API 密钥 | 发起者填写，随任务传给当前服务器 | 玩家填写，客户端直接调用供应商 |
| AI 调用、分批、重试 | SimpleTranslatorCS | ConfigurationManager |
| 校验、保存 | 服务端校验，写公共译文或待审队列 | 客户端校验，写本机翻译层 |
| 生效与同步 | 管理员保存/批准后更新服务端中文；客户端主动拉取 | 本机刷新 F12 界面 |

服务端任务请求只有 mode、revision、sourceGroups、apiKey、appId 和管理凭据，没有 endpoint、model 或逐条选中的 ID。见 [任务请求及执行](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/ServerTranslationExecution.cs:11)、[客户端发起任务](V:/EFToffline/DeveloperMod/ConfigurationManager.zh-cn/ServerWorkbenchClient.cs:251)。

具体流程：

1. 管理员或玩家在客户端选择来源文件夹并填写自己的供应商密钥。
2. 服务端检查供应商配置、目录版本、资格和任务占用，再调用 AI。
3. 管理员结果通过 SaveBatchJson 写入 translations/ch/API 或 MT、缓存及可写中文词典。
4. 普通玩家无需管理员密钥；每次最多 30 条、至少间隔一分钟。结果进入 cache/contributions/pending-contributions.json，管理员可修改后批准或拒绝。批准时重新校验原文、缺失资格和受保护结构。
5. 普通玩家只能查询/取消自己的贡献任务。其他客户端通过拉取同步公共译文，当前玩家在线时没有自动广播全部变更。普通玩家默认拉取冷却 180 秒。

服务端 Mod 不读取旧的 translation-provider-secrets.jsonc。只有发起任务时提供的凭据参与调用，因此密钥所属的供应商账户承担 API 用量；Mod 本身没有支付系统。服务端任务不会由启动扫描自动触发：现有正常入口是客户端按钮，或者开发者自行调用任务路由。

服务器执行时必然接触到密钥；本 Mod 的配置、候选队列和诊断不保存它，携带密钥的供应商目标要求 HTTPS。这不等于证明 SPT 宿主、代理或其他 Mod 不会记录原始请求。F12 密钥默认只留内存，可选使用 Windows DPAPI 加密记住；这个选项不适用于服务端游戏文本页。

自动目录覆盖物品、任务、成就、商人、角色外观、手册等已证明归属的 Global locale 键。地点、藏身处、邮件、Dialogue 等不在当前自动 AI 范围内；人工覆盖有独立路径。Dialogue 变更需要重启。

## 2. 当前选项与成本设计

| 选项 | F12 客户端翻译 | 服务端游戏文本 |
| --- | --- | --- |
| 供应商 / endpoint / 模型 | UI 可选择、可编辑 | 管理员编辑 JSONC，玩家仅查看供应商、模型、主机名 |
| 目标语言、术语提示词 | UI 可编辑 | JSONC 可编辑 |
| 每批文本 | 默认 40，范围 1–60 | 默认 40，执行限制 1–60 |
| 单批字符预算 | 默认 12000，范围 1000–60000 | 相同；只是字符预算，不是 token/费用硬上限 |
| 重试 | 默认 1，范围 0–3 | 相同 |
| 超时 | 默认 120 秒，范围 10–600 | 配置默认 90 秒，另有实际 100 秒 HTTP 上限，见问题 A2 |
| 翻译范围 | 插件多选，名称/分类/说明/枚举/自定义控件开关 | 来源文件夹多选；没有传给任务的字段/单条筛选 |
| 已有结果保护 | 默认跳过已有有效汉化，另有强制重翻 | 严格缺失；已有不同于英文的非空译文被跳过 |
| 缓存 | 每条原文/语境与模型配置指纹持久化；另有进程内容缓存 | 持久保存原文/译文记录，主要通过已生效中文跳过；没有跨批内容缓存 |

现有合理设计：

- 分批顺序执行，逐批保存有效条目；个别漏译、占位符或标签校验失败，不自动重翻整批。
- 默认只对 429/5xx 自动重试一次，可设 0；超时和断网不自动重发。服务端 413、客户端可识别的上下文过大错误允许有限拆批。
- 使用短 ID，缩短固定提示词，不累积历史对话。服务端复用来源名称，同批相同来源/域/原文合并。
- 客户端缓存按供应商、endpoint、模型、语言、提示词、原文和语境判定。强制重翻会清除进程请求缓存，但仍需要关闭“跳过已有有效汉化”才能更新已有译文。
- 诊断统计请求次数及供应商报告的输入/输出 token。没有 usage 时不能当作免费；日志计数也不是供应商账单。
- 测试 API 会发送一条 Hello，属于真实推理调用，可能计费；“校验配置”只是结构检查，不证明模型可用或余额充足。

默认 40 条和 12000 字符作为通用起点合理，实际应按短标题/长说明及模型能力调整。短文本批量能摊薄固定规则；长文本应减小条数，并给足输出预算。不能仅根据字符数或条数承诺费用。

## 3. 已确认问题

### A1：管理员仍会重翻待审核的玩家贡献

[StartJson](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/ServerTranslationExecution.cs:390) 仅在 contribution=true 时过滤待审 ID。管理员获取的严格缺失目录不排除 pending。

本地模拟：先为一个缺失项加入玩家候选，再发起管理员任务，供应商被调用 1 次、又保存 1 条，旧候选仍留队列。玩家已经付费的成果可能被管理员再次付费翻译；后续批准旧候选还会因缺失资格消失而失败。

建议：管理员默认跳过当前原文匹配的待审候选，UI 单列“已有待审贡献”；需要重翻时提供显式选择。启动任务和每批请求前重新检查资格，减少任务期间目录变化导致的付费后保存冲突。

### A2：服务端超时设置超过 100 秒不能完整生效

[静态 HttpClient](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/ServerTranslationExecution.cs:83) 使用默认 Timeout。本地读取实际实例为 100 秒；SendAsync 的取消源允许 600 秒，但不能延长 HttpClient 自身上限。客户端同类实例已设置 InfiniteTimeSpan。

建议：服务端也设无限 HTTP 超时，统一由单次任务的取消源控制；测试超过 100 秒的配置行为。当前调大 timeoutSeconds 不应被当作可靠的慢模型解决办法。

### A3：英文原样返回的成功/有效状态存在矛盾

服务端 [Validate](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/ServerTranslationExecution.cs:24) 只验证结构，不验证是否产生译文；而 [BuildCatalog](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/TranslationWorkbench.cs:498) 仍把与英文相同的中文值列为缺失。

本地模拟 AI 原样返回英文：saved=1、rejected=0，但目录仍有 1 条待翻。再次发起任务会继续花 token。

客户端 [IsEffectiveTranslation](V:/EFToffline/DeveloperMod/ConfigurationManager.zh-cn/TranslationSafety.cs:96) 只对 Plugin 标题排除原样英文；Setting、Enum、Custom 等只要非空便可有效。反射调用验证：Setting 原文 Enable feature、结果同为 Enable feature 时返回 true。[库存统计](V:/EFToffline/DeveloperMod/ConfigurationManager.zh-cn/JsoncLocalization.cs:399) 和持久复用使用这个结果，但显示读取又会把相同原文当作没有译文，导致“已汉化/缓存命中”却仍显示英文。

建议：统一“已翻译 / 有意保留专名 / 未产生译文”三种状态。普通英文说明原样返回应标记失败；品牌、型号等允许人工标记“保留原文”，避免无限重翻，也避免盲目强制所有文本含汉字。

### A4：待审候选按 ID 排除，过期候选仍阻止玩家翻译

[FilterAvailable](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/WorkbenchContributions.cs:50) 只看 ID，不比较 Source。本地模拟相同 ID 的原文变化后，可译数量仍为 0。管理员虽然能看到 stale 标记，但处理前该项对玩家一直不可用；过期记录也占队列容量。

建议：只锁定 ID+当前原文匹配的候选；过期候选归档或单列清理，不占活跃资格。

### A5：服务端内容去重只覆盖单批

[AiAsync](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/ServerTranslationExecution.cs:174) 在收到一批后才去重；任务先按条数切批。构造 41 个同来源、同域、同原文条目，默认每批 40：实际调用 2 次、模型处理重复原文 2 次、保存 41 条。

建议：先按必要语境对整个任务去重，再按独立文本切批，并映射回所有 ID；增加每个任务的内容复用。持久翻译记忆再按模型/语言/提示词版本/原文/语境存储，避免随意跨语境复用。

### A6：没有思考强度、输出 token 上限和任务总预算

两边的 AI payload 都只有 model 和 messages，见 [服务端请求](V:/EFToffline/DeveloperMod/SimpleTranslatorCS/ServerTranslationExecution.cs:181)、[客户端请求](V:/EFToffline/DeveloperMod/ConfigurationManager.zh-cn/TranslationClients.cs:468)。未设置 thinking、reasoning_effort、max_tokens/max_completion_tokens、response_format，也没有任务总 token/费用停止条件。

当前 [DeepSeek 官方文档](https://api-docs.deepseek.com/guides/thinking_mode/) 明确默认启用思考、默认 high。其 [请求说明](https://api-docs.deepseek.com/api/create-chat-completion/) 给出了输出上限和 JSON 输出参数。代码未覆盖这些默认值，简单翻译可能产生额外思考输出开销和等待时间；需要真实 usage 才能量化，不能把模拟测试当实际账单。

OpenAI 预设 gpt-5.6-luna 在 [官方模型文档](https://developers.openai.com/api/docs/models/gpt-5.6-luna) 中存在并支持 Chat Completions；其默认思考强度为 medium。不能仅凭名称较新判定模型不存在，也不能把通用 temperature 参数硬套给所有推理模型。

建议：供应商适配后的“不思考/低/默认/高”选项，支持时默认采用省 token 翻译模式；可选结构化 JSON 输出；输出上限预留完整 JSON 和译文空间；显示 token 估算、任务总预算和供应商报告值，超预算前停止新请求。新增影响译文的选项须加入缓存指纹。token 估算、已报告 usage 和供应商最终费用应分开显示。

### A7：服务端新配置仍默认使用旧 DeepSeek 模型名

服务端默认 deepseek-chat，客户端预设 deepseek-v4-flash。官方 [更新公告](https://api-docs.deepseek.com/updates/) 宣布 deepseek-chat/reasoner 的停用时间为 2026-07-24；当前 [接入说明](https://api-docs.deepseek.com/) 推荐 deepseek-flash，并说明 deepseek-v4-flash 仍被接受、转到新 Flash 模型。

建议：更新新安装默认值，既有配置仅提示迁移，由管理员决定；补充模型检测，区分“地址/字段格式正确”和“供应商实际可用”。本次没有调用真实接口确认用户账号下的可用性。

其他质量限制：服务端压缩 ID 后只传 domain/group/text，没有 Name、ShortName、Description 等字段语义。同原文不同字段可能被合并，无法分别要求短名称和完整描述。建议增加简短 field 语境，并把它加入去重键；节省元数据也应保留对译文质量必要的信息。

## 4. 玩家高级自主选项建议

优先保留服务端扫描、版本校验、公共词典和贡献审核的职责，在客户端增加任务级配置：

1. 选择服务器批准的供应商预设，提供自己的对应密钥；管理员可管理 endpoint、模型、支持的参数及上下限。
2. 在预设允许范围内选择模型、术语表、思考强度、批次/字符预算、输出 token 上限、总任务预算和是否重试。
3. 显示完整目标地址或至少明确的预设标识，提供按域、字段、单条选择、预览待翻数量，以及“仅失败项重试”。
4. 管理员能管理这些服务端设置的 UI；普通玩家只能设置自己的任务，不能修改全服默认配置。若接受用户自定义 endpoint，服务端应校验允许目标和参数，而非把任意 URL 直接当请求目标。

目前客户端页的高级设置仅作用于 F12，改那里的模型、timeout 或 prompt 不会改变服务端游戏文本任务。这一点应在界面明确说明。

翻译目标虽可编辑，目前文件和生效位置固定为客户端 zh-cn、服务端 ch，不能把它理解成完整多语言文件管理。

## 5. 不使用 Mod 内 API 时的 AI 网页路径

目前只存在 F12“机翻 → 网页翻译”：百度、有道、Google；复制一条原文、打开网站、手动贴回，校验后临时应用到本机内存，退出进程清空。见 [网页实现](V:/EFToffline/DeveloperMod/ConfigurationManager.zh-cn/TranslationPanel.cs:1579)。AI 页的“官方文档”按钮打开接入文档，不是 AI 聊天网站翻译流程。

没有对应的 AI 网站模式，也没有服务端网页任务导出/回填流程；普通玩家不能直接粘贴自己或网页产生的现成游戏译文来投稿。管理员可以手工制作服务器 Manual JSONC，但它不是现有集成的一键网页流程。

建议增加独立“AI 网页/离线回填”模式：

1. 选择文本，生成带规则、简短 ID 和原文的翻译包；复制到剪贴板或导出文件，打开所选 AI 聊天网站。Mod 不发送 API 请求、不填写密钥。
2. 用户自行在网页粘贴并获得 JSON 结果，回到工作台粘贴/导入。
3. F12 可选“本次临时应用”或“保存到人工层”。服务端管理员校验后保存；普通玩家通过新的“提交现成候选”入口进入审核队列。
4. 服务端核对导出快照、原文、资格、ID、占位符/数字/标签，再保存或入队。管理员决定后其他玩家拉取。

此方案能让 AI 推理发生在网页，同时保持服务器作为公共译文的管理者。打开网站不会自动授权 Mod 读取网页结果；需要手工回填或导入。网页账号和额度由对应平台决定，不能承诺免费，也不能把网站登录当作已有 API 密钥。

## 6. 验证与后续顺序

- 服务端：dotnet test tests/SimpleTranslatorCS.Tests/SimpleTranslatorCS.Tests.csproj --no-restore，通过 97/97。
- 客户端：从当前源码编译到 bin/Audit，0 警告/0 错误；回归程序引用该 DLL，通过 189 个断言。
- 补充临时探针：使用供应商 SendOverride、临时数据和假密钥，验证待审重复请求、跨批重复原文、原样英文、过期候选过滤，并读取实际 HTTP 超时及客户端有效性判断。未请求真实供应商。
- 临时探针构建出现 NU1900（NuGet 漏洞数据网络不可达），不影响构建和运行；不代表真实平台集成验证通过。
- 本次没有游戏内多人验证、真实付费 API 验证，也没有重新构建/验证 IL2CPP 或 SPT 4.0/5.0 全套产物。结论以当前源代码和上述运行范围为准。

建议先修 A1/A2/A3/A4，再做全任务去重、供应商思考与输出预算、模型默认值维护；随后增加管理员设置 UI 和任务级预设，最后补齐 AI 网页导出、回填和玩家手工贡献。

# 汉化工作台文本提取与保护

前期基线见[文本来源审计](TEXT_SOURCE_AUDIT.zh-CN.md)。客户端和网页工作台当前为 2.14.3，服务端为 1.5.0，使用发布目录及 SHA256SUMS.txt 区分构建。

## AI 判断与付费保护

- F12 的进度包含 AI 明确保留的字段。悬停可查看统计、原始配置定义、隐藏项和未匹配项。未匹配可能是菜单过滤或绑定时机差异，不能直接计为漏翻。
- API 在同一次请求中判断并翻译混排、短名与缩写。正常译文使用字符串，明确保留使用 `{"action":"keep"}`，无法判断用 `{"action":"skip"}`。跳过项不算完成，不自动重发。复制提示词回填仍使用字符串。普通机翻继续跳过疑似项。
- 保留决定直接使用本地原文。F12 把明确保留标记和原文记录一起保存，原文或上下文变化后重新判定。服务端使用来源记录或局部记录。网页只生成草稿，须应用或提交获批后才能长期生效。已有纯中文、按键、危险上下文及技术标识仍由本地过滤。简中目标要求混排中的连续中文片段完整、按顺序保留，这项检查不能证明语义正确。
- 自费声明已更新，首次进入 API 需要重新确认。试译、判断后保留、跳过、无效输出和已发出的取消请求都可能产生费用。遇到配额错误先核对平台账单，建议给翻译使用单独的 API 密钥并设置供应商侧消费上限。
- 单个 AI 任务在发送前预留一次请求和估计用量，禁止同一预算并发发送。输入按 UTF-8 字节数加 256 估算，再加本批输出上限。未报告完整有效用量时保留预留额。失败不退回预留额。默认 100 次及 120000 Token，网页默认每批 12 次及 120000 Token。这里的上限用于控制任务发出的请求，不能代表供应商侧的实际金额。
- 已取消自动重试与 HTTP 413 拆分。429、5xx、超时、网络错误、截断或整批无有效结果均停止后续请求。部分成功保存有效项，未通过项留给用户处理。F12 同一任务内完全相同且已通过验证的请求可以复用。网页使用本地检查点，服务端按任务 ID 去重。手动重新提交、另开工作台、切换平台、重启或中断后重做可能再次计费。不同端和任务不共享账户总额度。
- 复核可运行 tests/ExchangePolicyTests.cs、tests/TextEligibilityTests.cs 和服务端 TranslationPolicyTests、ScopedLocaleTests 对应的回归项目。只使用模拟接口。真实供应商的兼容性、账单、Fika 联机和游戏显示需另外验收。

## 实际使用

- 服务端范围页分别显示可自动翻译和需核对的数量。人工填写页支持“只看待核对”。网页列表会标出仅可人工处理的字段。英文槽为空且只有俄文的任务或对话会进入人工核对。英文槽中直接出现的俄文正文可以作为自动候选。
- 普通玩家没有任务解锁证明。Fika 的普通投稿目录、队列和服务端代翻任务均排除任务、对话与未分类的语言表来源。管理员可查看并校对，单机继续使用原有本机授权。不要向玩家分发工作目录、密钥、草稿和审核记录。
- 全局语言表保留现有加载和同步方式。5.0 的任务内置文本、支持版本的角色对话写入服务端模组目录下的 `translations/scoped/ch.json`。先备份该文件，重启服务端，并重新进入游戏确认。不会修改 SPT 原始数据库，也不会把局部键塞进全局增量同步。停服后移走该文件可停用这批局部覆盖，保留文件供恢复。升级或备份时连同整个 translations 目录一起保留。

## 维护要点

| 范围 | 入口与边界 |
|---|---|
| 共享规则 | [TextEligibility.cs](../Shared/TextEligibility.cs) 对纯文本作自动、保护、核对、排除判定。外部数据缺少语境时应保守处理。更新源码后同步 Shared/manifest.json。 |
| F12 | [JsoncLocalization.cs](../src/Localization/JsoncLocalization.cs) 使用配置定义核对可见项，以最终显示信息和可选值采集，枚举身份保持原始成员名。只在插件自绘上下文处理按钮、标签、开关与提示。未打开的自绘分支仍需人工触发。 |
| 服务端 | [ScopedLocales.cs](../Server/src/Workbench/ScopedLocales.cs) 以来源类型、所属实体及局部键区分同名条目。重复身份隔离，局部覆盖与全局层同批落盘。加载时检查原文、原有目标文本、格式及上下文，写入目标语言副本。 |
| 接口 | 协议仍为 2，增加 scoped-locales、text-eligibility 与 dialogue。目录条目的 manualOnly 指示只允许人工处理。服务端保存时重新判定，UI 的过滤不能代替身份检查。建议同步更新两端以保证计数一致。 |
| 测试环境 | tests/RegressionTests.csproj 在 CoreCLR 上使用 HarmonyX 2.16.1，避免游戏 Mono 版 2.9 的 AccessTools 初始化问题。此依赖仅供测试，游戏发行包不带 Harmony。 |

## API 判断版的快照回放

以下统计来自历史构建 releases/API-2.14.2-20261228。对历史快照使用实际 AI 入队规则，4.1 的 4,574 个字段中有 2,329 个 AI 候选，较普通机翻多 158 个。5.0 的 1,164 个字段中有 149 个 AI 候选，较普通机翻多 41 个。候选数尚未扣除已有汉化或缓存，也没有按批次合并。请勿将增幅理解为费用比例。

## 回放结果（旧版分类基线）

| 已有快照 | 总行数 | 自动候选 | 保护 | 待核对 |
|---|---:|---:|---:|---:|
| 4.1，31 个插件 | 4,574 | 2,171 | 2,245 | 158 |
| 5.0，9 个插件 | 1,164 | 108 | 1,015 | 41 |

| 5.0 静态数据 | 非空来源，含俄文回退 | 中文为空或与来源相同 | 自动候选 |
|---|---:|---:|---:|
| 任务内置表 | 5,487 | 468 | 78 |
| 角色对话 | 4,890 | 175 | 14 |

本次 5.0 静态库复核中，AI 候选分别为任务 78、对话 14，和该样本的普通机翻候选数量一致。

旧版 F12 表中“待核对”列是新版 AI 可处理的额外候选，仍受敏感信息过滤。服务端的来源冲突与俄文回退继续只允许人工处理。快照命令输出的 AiOnly 表示仅供 AI 判断的额外候选，aiCandidates 包含普通候选和 AiOnly。上表统计历史输入与静态表，未计算付费请求量、翻译正确率或真实界面覆盖率。不同任务的同名键分别计数。服务端扫描按原文非空统计，模组加载后实际数据可能变化。自动候选之外还包括核对、保留及排除。

## 复核命令

从仓库根目录运行。抽样回放不调用外部翻译平台。

```powershell
./tools/Build-TranslationSuite.ps1
foreach ($v in '4.1','5.0') {
    dotnet tests/bin/Release/net8.0/ConfigurationManager.zh-cn.Tests.dll --audit-snapshot "../../EFToffline - ${v}debug/BepInEx/plugins/zh-cn/web-workbench/f12.snapshot.json"
}
$env:CM_AUDIT_DATABASE = (Resolve-Path '../../EFToffline - 5.0debug/SPT_Runtime/SPT_Data/database').Path
dotnet test Server/tests/SimpleTranslatorCS.Tests/SimpleTranslatorCS.Tests.csproj -c Release -p:SptTarget=5.0be --filter FullyQualifiedName~ScopedLocaleTests --logger "console;verbosity=detailed"
Remove-Item Env:CM_AUDIT_DATABASE
python -X utf8 tests/test_web_workbench.py
python -X utf8 -m unittest discover -s tests -p test_translation_coverage.py
pwsh -NoProfile -File tools/F12Preview/Preview.ps1 -Output out/TextAudit-preview
```

## 实机质量验收

单独标注游戏内实际出现的位置，包括未被工作台提取到的条目。按版本、插件、来源、任务阶段和角色分层。测试单机、Fika 加入端及管理员，覆盖换服、撤销权限、投稿开关、旧草稿、任务阶段和重启。测试前备份本机译文，优先使用测试档案。自绘控件要打开对应页面并触发提示，不采集配置值、账号或私信。

`tools/audit_translation_coverage.py` 使用两份本地 JSONL，每行记录一个位置。scope 和 id 必须成对唯一。标签文件的 expected 可取 translate、native、preserve、exclude。第一份文件示例如下。

```json
{"scope":"5.0/F12/demo","id":"01","expected":"translate"}
{"scope":"5.0/F12/demo","id":"02","expected":"native"}
```

第二份文件记录同一位置是否被发现、是否自动发送、是否改写、最终显示是否正确。correct 需结合实际语境核对，不能根据翻译文件存在直接赋值为真。

```json
{"scope":"5.0/F12/demo","id":"01","found":true,"sent":true,"changed":true,"correct":true}
{"scope":"5.0/F12/demo","id":"02","found":true,"sent":false,"changed":false,"correct":true}
```

执行 `python tools/audit_translation_coverage.py labels.jsonl observations.jsonl`。按总体和分组检查发现率、正确显示率和入队准确率，目标各至少 99%。原生中文误改、非文本外发、越权应为零。missed_position_numbers 对应标签文件中从 1 开始的记录序号。未观察的应译项保留在分母中，空分母显示 null。unverified 非零或关键分组缺失时，不得视为验收通过。

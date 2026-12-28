# BossNotifier 快捷键重复工作项修复（2026-11-07）

版本号保持 2.13.1。本轮修正工作项规范化遗漏，并生成新的 Mono / IL2CPP 客户端包；保留既有依赖保护和 P1/P2 修正。

## 反馈与根因

Report.txt 的核心异常为：

```text
setting|@config:25:Mattdokn.BossNotifier.cfg7:General17:Keyboard Shortcut|Category
TranslationTracking.Compare -> JsoncLocalization.GetChanges -> TranslationPanel.DrawSidePanel
```

这个标识表示配置文件 Mattdokn.BossNotifier.cfg、真实配置节 General、真实配置键 Keyboard Shortcut 的分类工作项。数字是各身份部分的长度，不是配置值。日志说明同一身份的工作项重复进入更新检查，不能据此证明配置文件损坏、缺少 Newtonsoft.Json 或 BossNotifier 本身错误，也不能确认上游重复收集的具体来源。

第一次修正让不同真实配置使用不同标识，并在 RegisterAndApply 的字典入口合并等价工作项；但 LocalizationSnapshot 仍保留多个设置包装器。更新检查、编辑器、批量和回填重新调用 CreateWorkItems 时，仍会生成重复项，Compare 内的直接 ToDictionary 因此报错。此前验证仅覆盖收集索引的去重，遗漏了后续消费者。

修复前用反馈中的完整键名及两个等价快照条目，复现了完全相同的重复键异常；还验证了不同 ConfigSettingEntry 包装器实际指向同一 ConfigEntry 的情况。

## 构建识别

日志程序集标识 40b0504cc8f240aea39e549be557cbc8 与本机早期 bin/BugDiagnosis/ConfigurationManager.zh-cn.dll 的 MVID 一致。该标识不是版本号；一直沿用的 2.13.1 无法单独区分多次构建。

后续源码已有侧栏准备异常隔离，但它只用于保留本体可用性，不能消除重复工作项本身。本轮同时修复根因；新包的 DEPENDENCIES.txt 记录插件 MVID 和 SHA256，打包时校验其与实际 DLL 一致。

本轮 Mono MVID：e0b1bda272cb48ceb095f83e7e647f7b。

本轮 IL2CPP MVID：52d42b61323d41ea8b957206e497f331。

## 修复规则

- 保留原设置列表和快照的逐项对应关系，以便两个包装器均可正确显示并使用原配置值。
- 所有工作项生成统一规范化：ID、插件身份、来源、上下文、类型和字段等内容等价时，只保留一项，并保持首次出现顺序。
- 相同 ID 对应不同来源或上下文时，明确拒绝，避免静默覆盖或串译；继续由插件级/界面级边界回退。
- Compare 和网页回填使用统一索引入口；编辑器、库存统计和批量任务从源头获得唯一工作项，不重复计数或重复发起翻译。
- 重新收集时先合并以前观测到的自绘控件，再生成并发布统一索引，避免快照与索引遗漏不同。

## 验证与安装

391 项 C# 回归断言通过；新增覆盖反馈原键、真实重复包装器、更新检查、基准对比、编辑器/批量计数、网页回填和内容冲突。Mono / IL2CPP 构建及 IL2CPP API 冒烟检查通过。

客户端包位于 releases/2026-11-07-duplicate-work-items，带既有 CLR JSON 依赖保护和 SHA256SUMS.txt。关闭游戏后安装匹配运行时的包，确认插件目录只保留一份 ConfigurationManager.zh-cn.dll，再完整重启；无需删除个人配置或译文。

本轮没有获得反馈者的完整插件安装目录，尚未在其真实游戏组合中复测。上游为什么产生多个包装器仍需完整启动日志或具体插件组合进一步确认。

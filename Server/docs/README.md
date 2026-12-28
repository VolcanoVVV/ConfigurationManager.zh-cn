# SimpleTranslatorCS 文档导航

- [玩家、服主与二次开发手册](PLAYER_GUIDE.zh-CN.md)
- [AI、接口与移植接手指南](AI_MAINTAINER_GUIDE.zh-CN.md)
- [术语表使用说明](GLOSSARY_EDITOR.zh-CN.md)
- [术语编辑器维护](GLOSSARY_EDITOR_MAINTENANCE.zh-CN.md)
- [版本号约定](VERSION_POLICY.zh-CN.md)

项目入口见 [README](../README.md)。以下设计和进度文档保留当时的实现、版本与决策记录。使用和维护时优先参考上面的当前文档及源码。

## F12 工作台交接

- [来源索引重构、协议样例与回归清单（2026-12-20）](SOURCE_INDEX_F12_HANDOFF_2026-12-20.zh-CN.md)

## 历史设计与验证记录

1. [三项目现状与复用评估](PROJECT_INVENTORY.zh-CN.md)：已检查代码、可复用能力、运行时差异、当前缺口。
2. [集成设计与接口草案](INTEGRATION_DESIGN.zh-CN.md)：职责、数据模型、翻译流程、接口、刷新、兼容与存储。
3. [实施路线、验收与 AI 接手](IMPLEMENTATION_HANDOFF.zh-CN.md)：阶段依赖、任务清单、验收矩阵、待决策项、下一次工作入口。
4. [原始服务端架构评估](ARCHITECTURE_REVIEW.zh-CN.md)：4.0.9/4.0.13/4.1.2/4.1.3 的缓存差异与先前隔离实验。
5. [本轮复核与验证记录](progress/2026-09-19-S0-复核与客户端探针.zh-CN.md)：修复复核遗漏、实际程序集实验及客户端边界。
6. [当前需要手动测试的步骤](MANUAL_TEST_S0.zh-CN.md)：两版测试插件的安装、主菜单刷新、恢复和反馈模板。
7. [工作台优先的新开发方向](WORKBENCH_FIRST_DIRECTION.zh-CN.md)：双板块界面、严格缺失规则、内部 bridge、鼠标抓取和实施顺序；后续实现以此为准。
8. [W0 可选服务端板块实现记录](progress/2026-09-19-W0-可选服务端板块.zh-CN.md)：跨游戏隐藏、SPT capabilities 握手、tooltip 和双版本验证。
9. [W1 目录、批量翻译与基准](progress/2026-09-20-W1-目录批量翻译与基准.zh-CN.md)：真实目录、文件开关、严格缺失批量任务、JSONC 缓存和基准差异。
10. [W2 部署与真实服务器验证](progress/2026-09-20-W2-部署与真实服务器验证.zh-CN.md)：1.6.0/2.5.0 的双版本部署、Fika 鉴权和真实 HTTP 冒烟。
11. [W3 复核与边界修复](progress/2026-09-21-W3-复核与边界修复.zh-CN.md)：接手复核发现的问题、1.6.1/2.5.1 修复、验证证据和当前人工测试入口。
12. [W4 大文件续翻与 F12 抓取](progress/2026-09-21-W4-大文件续翻与F12抓取.zh-CN.md)：字符预算、失败重试、检查点保存、F12 自动定位和插件标题格式。
13. [W5 API 凭据与控件兼容](progress/2026-09-22-W5-API凭据与控件兼容.zh-CN.md)：DPAPI 可选凭据记忆、UIFixes 快捷键校验修复、标题重译、纯文本标签与非枚举下拉支持。
14. [W6 权限、手动拉取与六项缺陷修复](progress/2026-09-22-W6-权限拉取与缺陷修复.zh-CN.md)：管理员密钥文件、普通玩家拉取冷却、主线程刷新、恢复语义和异常隔离。
15. [W7 SPT 文本覆盖盘点与后续计划](progress/2026-09-22-W7-SPT文本覆盖盘点与后续计划.zh-CN.md)：SPT 上游模型对照、缺失文本域、Dialogue 扁平化、旧 bridge 清理边界、大来源分页方案及客户端改动矩阵。
16. [W8 服务端职责迁移与审计日志](progress/2026-09-23-W8-服务端职责迁移与审计日志.zh-CN.md)：4.1debug 实际职责核对、服务端翻译任务目标边界、API 密钥归属及玩家/管理员审计日志。
17. [SPT 5.0 BE 适配与发布打包](progress/2026-09-23-5.0be-发布打包.zh-CN.md)：三版服务端、双运行时客户端发布包和验证边界。
18. [IL2CPP 客户端异常复核](progress/2026-09-23-IL2CPP-客户端异常复核.zh-CN.md)：5.0 BE 日志根因、2.8.1 修复、API 烟测和待验收边界。
19. [W9 自带密钥与玩家候选译文](progress/2026-09-23-W9-自带密钥与玩家候选译文.zh-CN.md)：个人 API 密钥、玩家提交队列、管理员审核、权限及验证边界。

较新的历史记录包括 [旧目录兼容与日志](LEGACY_GLOSSARY_QUIET_SYNC_2026-10-07.zh-CN.md)、[术语编辑器的历史验证](GLOSSARY_EDITOR_MAINTENANCE.zh-CN.md) 与 [供应商及热同步的早期实现](PROVIDERS_LIVE_SYNC_2026-10-07.zh-CN.md)。

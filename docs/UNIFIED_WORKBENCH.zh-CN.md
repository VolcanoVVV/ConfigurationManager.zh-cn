# 汉化工作台的统一构建与独立部署

统一解决方案为 `ConfigurationManager.zh-cn.sln`。客户端继续使用根目录的两个项目，服务端在 `Server/`，网页端在 `tools/web-workbench/`。各组件独立编译，没有共享运行时 DLL。服务端原始历史保存在[独立仓库最终提交](https://github.com/VolcanoVVV/SimpleTranslatorCS/commit/7e6c716df21706b4b5de8e1008da5eb8038df6ee)。

## 从源码构建

在仓库根目录用 PowerShell 7 执行。完整验证需要现有项目引用的本机游戏副本、对应 .NET SDK、Mono 开发引用、Python 以及本机回环测试权限。只构建服务端无需客户端或网页工具。

```powershell
# 完整测试，生成两套客户端、三套服务端、三套整合包、网页包和校验清单
./tools/Build-TranslationSuite.ps1 -Package
# 只构建一个服务端，目标可选 4.0、4.1、5.0be
dotnet build Server/SimpleTranslatorCS.csproj -c Release -p:SptTarget=5.0be
# 只构建并打包客户端或网页端
python tools/package_client_release.py --target client
python tools/package_client_release.py --target web
```

整合包在 `releases/suite-时间/`。发布前检查 `SHA256SUMS.txt`，同一台机器不重复解压整合包和独立包。服务端单独构建的目标目录依次为 `Server/dist-4.0`、`Server/dist`、`Server/dist-5.0be`。在三个目标分别构建完成后，可从 `Server` 执行 `python tools/package_release.py --server-only`。以上命令不操作游戏安装目录。

## 安装与回退

1. 退出客户端和服务端，备份 `BepInEx/plugins/zh-cn`、原插件以及服务端的 `user/mods/Volcano-SimpleTranslator`。客户端需要匹配的 ConfigurationManager 本体。
2. SPT 4.0 和 4.1 使用 Mono，5.0 BE 使用 IL2CPP。3.11 只提供客户端。Full 包按游戏根目录解压，4.0 服务端在 `SPT`，4.1 和 5.0 在 `SPT_Runtime`。Full 包把服务端配置示例放在说明目录，缺少配置时采用内置默认值。服务器独立包提供默认配置，升级已有安装请保留服主自定义配置。
3. Fika 加入端一般只需客户端。服主在服务器单独安装服务端。工作台按连接和协议能力选择功能，旧服未明确声明 Fika 状态时不自动取本机管理密钥。自动授权失败时可手动验证。网页端可以单独运行。
4. 保存、发布和审核由服务端验证。玩家提交只进待审队列，投稿开关关闭时仍可同步和查本人回执。不要把 `workbench-admin.jsonc`、活动密钥、投稿缓存或日志发给玩家。切换服务器或重新授权后重新核对网页草稿。
5. 回退时先停服，用备份恢复对应组件与其配置，保留升级后新增的译文另行核对。只升级界面无需替换服务器，涉及新协议能力时优先更新服务器。

## 维护

文本保护、5.0 任务与对话的独立存储、快照回放及实机验收见[文本提取与保护](TEXT_ELIGIBILITY.zh-CN.md)。

共享翻译规则只编辑根目录 `Shared/`，同步更新 `manifest.json` 中按 LF 规范化的校验值。运行 `tools/Verify-Foundation.ps1` 检查三个运行时项目的引用。不要复制管理员凭据读取逻辑到服务端公共协议或依据客户端提供的角色决定写权限。

发布前实际联机复核本机无 Fika、Fika 普通玩家和管理员三种身份。需要覆盖关停投稿、重连换服、管理员退出、旧快照拒绝、审核和热同步。测试脚本不替代真实多人连接。

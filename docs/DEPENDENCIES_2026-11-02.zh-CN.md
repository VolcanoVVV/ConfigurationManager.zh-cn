# 独立 JSON 程序集与打包约定（2026-11-02）

Newtonsoft.Json（Json.NET）负责 JSON 序列化/反序列化，不是翻译模型或网络服务。本插件通过它读取 UI.json、JSONC 译文和原文跟踪记录，处理 AI/机翻及服务端工作台请求/响应，保存日志和凭据的 JSON 结构。人工汉化也会使用它，并非仅在开启 AI 后才需要。

当前实现对 Json.NET 的依赖较深。客户端与网页工作台源码合计约有 560 处 `JObject`、`JArray`、`JToken`、类型检查、深拷贝、结构比较和严格读取调用，核心 JSON 数据在多个模块之间直接以 LINQ-to-JSON 对象传递。代码几乎不使用 `JsonConvert` 这类简单对象序列化入口，因此把引用名称替换成 `System.Text.Json` 不是局部改动。

## 客户端版本核对

| 客户端 | 程序所需 JSON 程序集 | 正常安装位置 | 发布包策略 |
| --- | --- | --- | --- |
| SPT 4.0 / Mono | 项目独立的 `ConfigurationManager.Json`，13.0.0.0，netstandard2.0 | BepInEx/plugins/ConfigurationManager.Json.dll | 不再依赖游戏 Newtonsoft.Json |
| SPT 4.1 / Mono | 同上 | 同上 | 同上 |
| SPT 5.0 BE / IL2CPP | 同上 | 同上 | 同上 |

5.0 BE 的 BepInEx/interop/Newtonsoft.Json.dll 是生成的 IL2CPP 代理，引用 Il2CppInterop.Runtime / Il2Cppmscorlib、公钥标记为 null。它虽然同名且版本号也为 13.0.0.0，不能替代项目的独立 JSON 程序集，也不能拿它来编译或打包。

## 多 mod 共存规则

`Newtonsoft.Json.dll` 的文件名相同，不代表程序集相同。当前项目已将 Json.NET 重写为程序集 `ConfigurationManager.Json`，使用无公钥标记的唯一名称；`BepInEx/interop` 下的 `Newtonsoft.Json.dll` 代理仍然必须排除。多个 IL2CPP mod 若各自把不同构建的原始 CLR DLL 放进 `BepInEx/plugins`，加载顺序可能决定所有 mod 实际使用哪一份，出现版本差异时就会互相影响。

本项目的检测脚本会检查 BepInEx 的独立程序集目录，发现兼容实现后保留现有文件，不覆盖也不再安装备用副本；发现版本或程序集身份不匹配的文件则停止并报告路径。游戏自带的 Newtonsoft.Json 和 IL2CPP interop 代理都不参与 ConfigurationManager 的依赖解析。

独立网页工作台的 DLL 位于自己的程序目录，不进入 BepInEx 扫描范围，不参与游戏插件之间的依赖竞争。源码、测试输出和离线备用目录中的同名文件也不属于运行时插件副本。

本机 `BepInEx/plugins/subtitle/Volcano.Subtitle.Json.dll` 是另一种隔离方案。它的程序集名是 `Volcano.Subtitle.Json`，但仍提供 `Newtonsoft.Json` 命名空间和 Json.NET API；`Subtitle.dll` 也明确引用这个唯一程序集名。它不是把文件简单改名，因此不能满足已经编译为 `Newtonsoft.Json, PublicKeyToken=30ad4fe6b2a6aeed` 的插件。若要采用同类方案，必须把依赖程序集和客户端引用一起改成项目自己的唯一程序集名，并完成 IL2CPP 游戏内回归，不能只替换 DLL 文件名。

本次检查的本地 2.13.1 根目录和 2026-10-10 安装包：IL2CPP ZIP 已包含 CLR 依赖，Mono ZIP 未另附依赖。不能据此证明用户手中的每个历史下载包都相同；诊断旧包仍应核对实际 ZIP 和报错日志。

上述核对针对客户端；SimpleTranslatorCS 服务端是另一进程，不能用服务器中的同名 DLL 来补客户端依赖。

本机三个 SimpleTranslatorCS 服务端构建的程序集引用中均没有 Newtonsoft.Json，分别以 net9.0 / net10.0 / net10.0 为目标；本次不把客户端 JSON DLL 塞入服务端 Mod。

## 缺失时如何处理

完整解压后，关闭游戏，在游戏根目录运行：

```powershell
powershell -File .\Check-Dependencies.ps1 -CheckOnly
powershell -File .\Check-Dependencies.ps1
```

第一条只检查；第二条仅在独立程序集缺失时，把 `Dependencies/ConfigurationManager.Json/ConfigurationManager.Json.dll` 安装至 BepInEx/plugins。已有兼容副本保持原样；发现不兼容副本则报出位置，不盲目覆盖。此脚本不需要联网，不执行被检查 DLL。完成后重启游戏。

## 维护者打包入口

客户端：

```powershell
python tools/package_client_release.py
```

更新原始 Json.NET 文件后，先运行 `powershell -File .\tools\Build-PrivateJson.ps1`，再重新构建和打包。该脚本会重写程序集身份、复制许可证并更新固定哈希。

默认重新构建两种运行时，发布到本项目 releases/2026-11-02-dependencies。每包先在临时目录生成并检查，通过后才替换目标 ZIP；失败不发布半成品。正式打包必须使用此入口或已委托此入口的服务端组合脚本，不能手动压缩 bin 文件夹。

每个 ZIP 强制包含独立 DLL、MIT 许可证、依赖信息和检测脚本；Mono 与 IL2CPP 都在 BepInEx/plugins 使用同一份独立程序集。校验会读取 PE 元数据，核对运行时、引用身份、目标框架、JSON API 和固定依赖哈希。游戏 Newtonsoft.Json、interop 代理、错误运行时插件、缺件或校验失败都不能替代独立程序集。

源码中的 Dependencies/ConfigurationManager.Json 保存重写后的独立程序集、许可证和固定校验值；Mono、IL2CPP 和网页工作台都引用该位置。更新依赖时必须同步重写程序集身份、检查 manifest、兼容性测试和发布包，不能只替换游戏里的某份 DLL。

包内默认不含个人译文、活动术语表、缓存、密钥和调试符号。版本号仍遵循维护者约定，不因重新打包自动增加。

## 本轮验证

- SPT 4.0 与 4.1 的实际 Mono 引用分别构建并运行回归测试，各通过 382 项断言。
- IL2CPP 使用源码附带的 CLR DLL 构建成功；AI / 机翻 / 模型查询 / 术语 API 冒烟检查通过。
- 14 项发布依赖测试通过，覆盖依赖遗漏、错误运行时、interop 代理、篡改、缺失宿主，以及检测脚本补齐/保留/拒绝覆盖的行为。
- 原组合打包入口在 SimpleTranslatorCS/releases/2026-11-02-dependencies 成功生成并校验五个 ZIP；本项目 releases/2026-11-02-dependencies 提供两个客户端 ZIP 与 SHA256SUMS.txt。
- 保留历史发布目录；尚未向公开下载站上传或替换游戏安装中的 DLL。程序集元数据与本地夹具验证不能替代完整游戏内复测。

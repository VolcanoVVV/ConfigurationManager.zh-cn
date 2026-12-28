# 2.12.0 使用与维护

F12「人工」页新增 AI 网页 / 离线手动回填：复制短 ID JSON 提示词到网站翻译，将 JSON 贴回、校验后保存为人工译文。插件不自动登录或调用网页；网站登录与额度由平台决定。

F12「AI 翻译 → 高级选项」新增参数适配器、思考强度、输出 token 上限、JSON 模式、任务请求上限、已报告 token 预算和请求间隔。默认关闭可关闭的思考模式，最多 100 次请求、8192 输出 token。generic + default 可兼容未知网关；旧模型不支持完全关闭思考时使用 low。预算在新调用前检查，不是精确的金额封顶。超时、断网、格式错误、漏译与截断不自动重发；拆分成功的一半也会保留结果。

连接 SimpleTranslatorCS 1.12.0 后，可选择管理员的供应商预设与批准模型，并调整本次任务选项。玩家使用个人密钥贡献或网页回填，正式写入必须管理员审核；玩家不能提交任意服务端访问地址。管理员密钥仅保留本次会话，旧 cfg 中的值加载后清空；连接身份变化时清空服务端凭据。服务端运营者能够接触到任务密钥，网页回填不需要把 API 密钥交给服务端。

人工、AI、机翻与网页回填统一保护占位符、数字、快捷键、标签及换行。自动模式不将英文原文当作译文，人工可以明确保留专有名词并建立基准，避免重复付费。F12 不发送配置当前值或默认值；新增生成参数纳入缓存指纹。

公共请求策略和有界 HTTP 读取放在 `Shared/`，兼容 C# 7.3、Mono 与 IL2CPP；通过 `tools/Verify-Foundation.ps1` 校验源码与 manifest。修改公共源码后应同步 SimpleTranslatorCS 的副本并更新 manifest；两个仓库独立构建。运行时接入集中在现有 `ServerTranslationFeature`、`ClientLocaleRefresher`、`MainThreadDispatcher`；未来 SPT 请求通道不能识别服务器身份时停止凭据发送，便于维护者补适配。

5.0 BE 使用 SPTushonka.Common 请求通道，已与 SPT.Common 一起支持。`RuntimeLocaleCollections` 处理 IL2CPP 原生字典，管理器字段与属性包装均可读取，UpdateLocales 两参数／可选第三 bool 参数按已识别签名调用。若合并替换了字典实例，会在新容器中移除旧覆盖；服务器不能将中文合并指向英文语言表。夹具测试不初始化游戏 native runtime，真实 UI 刷新仍需游戏内验收。

构建：

```powershell
dotnet build ConfigurationManager.zh-cn.csproj -c Release -p:MonoGamePath=<Mono游戏根目录>
dotnet run --project tests/RegressionTests.csproj -p:PluginAssemblyPath=../bin/Release/ConfigurationManager.zh-cn.dll
dotnet build ConfigurationManager.zh-cn.IL2CPP.csproj -c Release -p:Il2CppGamePath=<IL2CPP游戏根目录>
dotnet run --project tests/Il2CppApiSmoke/Il2CppApiSmoke.csproj -p:JsonAssemblyPath=<ConfigurationManager.Json.dll路径>
```

这里只展示参数位置，带空格的路径需按 PowerShell 参数规则加引号。游戏依赖通过路径引用，不包含在源码仓库。回归只用临时数据与本机 HTTP 夹具，不调用付费接口。跨项目完整矩阵脚本位于 SimpleTranslatorCS 的 `tools/Verify-TranslationMatrix.ps1`。

完整的服务端配置、Fika 权限边界、覆盖范围与跨项目维护说明见同版本 SimpleTranslatorCS 的 `docs/TRANSLATION_OPTIMIZATION_2026-10-06.zh-CN.md`。服务端其他语言表文本为可选范围，硬编码 UI 与私有模组文本仍需独立适配；本次没有进行真实多人战局及游戏内 UI 实测，也没有自动部署到游戏目录。

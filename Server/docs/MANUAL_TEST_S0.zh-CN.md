# S0 手动测试：两版主菜单刷新与服务端冒烟

更新：2026-09-20。当前代码已推进到需要真实 HTTP、JSONC 和 Unity 界面观察的位置。先做 W1，再做 A、B；两版分别记录。不要在未备份语言包时用正式翻译密钥运行大批量任务。

## W1. 目录、文件开关、批量翻译和基准

测试前退出游戏与服务器，备份 SimpleTranslatorCS 的 `db/locales/ch`、`workbench`（若已存在）以及两边 DLL。安装下表对应 DLL 后启动服务端和游戏：

| 目标 | ConfigurationManager.zh-cn | SimpleTranslatorCS |
| --- | --- | --- |
| 4.0 | `dist-workbench-preview/4.0/ConfigurationManager.zh-cn.dll` | `dist-4.0/SimpleTranslatorCS.dll` |
| 4.1 | `dist-workbench-preview/4.1/ConfigurationManager.zh-cn.dll` | `dist/SimpleTranslatorCS.dll` |

1. 打开工作台的“服务端游戏文本”，点击刷新。应显示当前严格缺失总数，并分别显示“原版游戏内容”和“Mod 游戏内容”数量；F12 板块仍正常。
2. 在“范围显示”中只能看到“中文 / 英文”两个选项，不应出现双语模式。切换后预览文字变化，ID、物品/任务和原版/Mod 标签保持不变。
3. 在“手动精翻”中核对 `db/locales/ch` 的手写 `.jsonc` 数量和相对路径。`_workbench/10-machine.jsonc`、`20-ai.jsonc` 不应作为人工文件出现。
4. 关闭一个专门准备的测试 JSONC。应生成或更新 `workbench/manual-files.jsonc`，界面提示需要重启。重启服务器后确认该文件不再参与加载；随后重新启用并再次重启恢复。不要用唯一正式语言包做此测试。
5. 在“更新基准”点击更新，应生成 `workbench/baselines/manual.jsonc`。修改测试文件对应键的英文来源条件后再次刷新，应在对应文件显示变化数量；若不便构造英文变更，只确认“已建立基准 / 无变化”。
6. AI 和机翻页应自动显示待翻数量；只选原版、只选 Mod、两者全选和全部取消时，待处理数应对应变化。数量达到 1000 时应显示卡顿警告。
7. 若愿意使用自己的测试接口，先只准备少量缺失键并备份，点击开始后应看到进度条。每个完整分段会写入 `db/locales/ch/_workbench/20-ai.jsonc` 或 `10-machine.jsonc`，并写入 `workbench/cache/<模式>.jsonc`。取消后已完成分段保留，当前未完成分段不应出现半份结果。
8. 完成后点击刷新，成功在线应用时已翻译键应从严格缺失数量中减少。当前已打开的游戏界面若没有即时改变，只记录为“服务端已更新、客户端画面待刷新”，不要判为数据保存失败。

反馈时附上版本、两类数量、手动文件数、生成文件大小、完成/取消条数，以及 `BepInEx/LogOutput.log` 中 SimpleTranslatorCS/RequestHandler 相关行。不要附 API 密钥。

## 0. 新增：可选服务端板块显示/隐藏

这一项继续验证 `ConfigurationManager.zh-cn` 在其他游戏及没有 SimpleTranslatorCS 时仍保持 F12-only，并确认安装兼容服务端后才出现新板块。新板块现已包含目录、文件选择、批量翻译和基准功能。

测试前退出游戏与服务器，备份两边现有 DLL。预览客户端产物：

| 目标 | ConfigurationManager.zh-cn 预览 DLL | SimpleTranslatorCS 服务端 DLL |
| --- | --- | --- |
| 4.0 | `dist-workbench-preview/4.0/ConfigurationManager.zh-cn.dll` | `dist-4.0/SimpleTranslatorCS.dll` |
| 4.1 | `dist-workbench-preview/4.1/ConfigurationManager.zh-cn.dll` | `dist/SimpleTranslatorCS.dll` |

预览目录中的 `zh-cn/UI.json` 与 DLL 一起按原插件目录结构放置；不要复制 `.artifacts` 或构建依赖。

1. **无组件隐藏：**先只安装新的 zh-cn DLL，服务端不安装本次 SimpleTranslatorCS DLL（或使用没有 capabilities 路由的旧版）。启动后打开 ConfigurationManager 和汉化工作台，应保持原 F12 工作台，不出现“服务端游戏文本”按钮。
2. **有组件显示：**关闭两端，安装对应版本的新 SimpleTranslatorCS DLL，启动服务器后再进游戏。工作台标题下应出现“F12 设置汉化 / 服务端游戏文本”。
3. 鼠标悬浮“服务端游戏文本”，tooltip 应同时说明：物品名称/短名称/说明、任务名称/目标/说明、成就、商人；以及 F12 负责插件名称、分类、配置项、说明、枚举、自定义控件。
4. 点击服务端板块，应显示服务端版本、协议 1、可用范围“物品、任务”，并能按 W1 步骤刷新目录。
5. 切回 F12，检查原来的人工、AI API、机翻、范围、更新、外观仍可操作。关闭工作台再打开，不能因为服务端板块存在而影响 F12 数据。
6. 如有另一个兼容的 BepInEx + ConfigurationManager 游戏，可安装同一 zh-cn 插件做跨游戏检查：工作台不应出现服务端板块，日志不应尝试调用 SimpleTranslator 路由。不要为了此检查把 EFT 专用依赖复制到其他游戏。

失败时保存 `BepInEx/LogOutput.log` 中包含 `SimpleTranslatorCS capabilities`、`RequestHandler` 或 `server-text workbench` 的行。回退时恢复两份 DLL 备份；本测试不修改存档或语言包。

## A. 客户端刷新探针（每版约几分钟）

目标：验证“已存在的文本键 → 客户端缓存更新 → 通知 → 实际可见文字更新 → 恢复”，同时确认 net471 DTO 在 Unity Mono 中可运行。此步骤无需更换服务端 SimpleTranslatorCS，也不需要 ConfigurationManager.zh-cn。

### 1. 安装

退出对应游戏后，仅复制下面的 `SimpleTranslator.ClientProbe.dll`，不要复制整个 tests/bin 目录。

| 游戏目录 | 本仓库中的探针产物 | 放置位置 |
| --- | --- | --- |
| `V:\EFToffline\EFToffline - 4.0debug` | `dist-client-probe/4.0/SimpleTranslator.ClientProbe.dll` | 游戏目录下 `BepInEx/plugins/SimpleTranslator.ClientProbe/SimpleTranslator.ClientProbe.dll` |
| `V:\EFToffline\EFToffline - 4.1debug` | `dist-client-probe/4.1/SimpleTranslator.ClientProbe.dll` | 游戏目录下同上 |

本机静态检查样本：4.0 游戏 EXE 为 `0.16.9.40087`，4.1 为 `0.16.9.40743`。如果你的测试副本已升级，反馈新的版本；不要假定字段名仍兼容。

若产物不存在，在仓库根目录用 PowerShell 重建：

```powershell
./tests/ClientProbe/Build.ps1 -SptTarget 4.0
./tests/ClientProbe/Build.ps1 -SptTarget 4.1
```

游戏在其他路径时加 `-GameRoot '你的游戏目录'`。构建需要 .NET SDK 和 .NET Framework 4.7.1 引用程序集；脚本只构建并复制自有 DLL 到仓库 dist-client-probe，不自动安装。游戏已有 BepInEx、Unity、Newtonsoft；无需额外复制这些 DLL。

### 2. 执行

1. 正常启动服务端及游戏，进入主菜单；先不要进战局或藏身处。
2. 按 **左 Ctrl+F8** 打开英文诊断面板。只显示面板不会修改词条。快捷键可在 BepInEx 为该插件生成的配置中更改。
3. 点 **Scan visible LocalizedText labels**。应显示 `BOUND`、当前 culture 和 candidates 数量。
4. 用 **Previous / Next** 选择能在主菜单看见的文本 key。也可输入一个已存在的 key；首轮优先选短按钮文字。记下 key，并截取原样作为对照。
5. 点 **Apply [ST-PROBE] marker**。面板应提示 `READBACK PASS; locale event invoked`。观察对应文字是否立刻多出 **[ST-PROBE]**，无需切语言或重开游戏。
6. 点 **Restore original value**。应提示 `RESTORED`，确认可见文字也恢复；再重复一次，确认第二次仍可恢复。
7. 检查 `BepInEx/LogOutput.log` 是否有 **SP-003 DTO PASS**。这表示该游戏实际运行时完成 JSON 样例往返。
8. Ctrl+F8 关闭面板。完成一版后退出游戏，在另一版重复。

三种结果须分开记录：`READBACK PASS` 只证明内存值已变化；事件方法返回只证明调用完成；**实际按钮文字变化才是 UI 验收证据**。探针不把“所有界面都已刷新”作为成功标准。

恢复是有条件的：若其他插件随后改变了同键，显示 `RESTORE SKIPPED` 并保留它的值。离开主菜单或更换语言时探针也尝试恢复，首轮请在原菜单完成整个过程。

### 3. 常见失败与回退

| 现象 | 下一步 |
| --- | --- |
| 面板打不开 | 查日志是否有 `client probe loaded`；确认安装的是客户端 DLL、版本目录正确及快捷键未被占用 |
| 提示需要 MenuScreen / 没有 GameWorld | 回到初始主菜单；若仍失败，保留日志，不需要反复点 Apply |
| BOUND 失败、字段/方法找不到 | 发回 ERROR 及堆栈、游戏版本；这是版本形状不兼容，尚未执行翻译写入 |
| candidates=0 | 记录当前菜单与语言；不要因此把 SP-001 判定通过。可用已知现有 key 测 L1，但可见 UI 仍须另验 |
| READBACK PASS 但没看到前缀 | 确认选中 key 对应可见文字；记录“缓存通过 / UI 未通过”，不要通过重启掩盖刷新结果 |
| 事件或恢复抛异常 | 保存堆栈；退出并重启客户端。探针只改内存，不改服务端翻译文件 |
| 没有 SP-003 DTO PASS | 搜索 `DTO`、`ERROR` 和 Newtonsoft 相关加载异常，保存对应日志 |

卸载：退出游戏，移除这次新增的 `SimpleTranslator.ClientProbe.dll` 并重启。其 BepInEx 配置可保留或自行删除。无需改游戏存档，也无需卸载原有 zh-cn 或 SimpleTranslatorCS。

## B. 服务端旧语言包冒烟（两版分别做）

目的：确认修正后的实际服务端加载、旧包覆盖和 Dialogue 行为。此步骤仍使用启动时加载，不测试文件热加载。

1. 关闭对应服务器，备份当前 SimpleTranslatorCS mod 目录中的 DLL。保留现有 `config.jsonc` 和 `db`。
2. 仅替换 DLL：4.0 使用仓库 `dist-4.0/SimpleTranslatorCS.dll`，4.1 使用 `dist/SimpleTranslatorCS.dll`，复制到对应游戏当前已安装的 SimpleTranslatorCS mod 目录。不要混用版本，也不要整目录覆盖你的语言包。
3. 正常启动服务器，确认无程序集加载/OnLoad 错误；观察日志中的注册覆盖、覆盖基底、新增键是否合理。
4. 用当前已有语言包检查至少一个物品名及引用该物品的任务文本；如已安装包含 Dialogue 翻译的 mod，再查一条已知对话。
5. 需要报告时，备份配置后将 `devMode` 设为 `true`；重启后查看配置指定的报告。胜出是本 mod 内合并结果，“已注册”不证明后加载 mod 或 UI 一定保留它。
6. 改文件后仍提示重启是当前预期。暂未实现自动重载，不能据此误报回归。

如需重新构建发布 DLL：

```powershell
dotnet build SimpleTranslatorCS.csproj -c '4.0 Release'
dotnet build SimpleTranslatorCS.csproj -c Release
```

失败回退：关闭服务器，恢复测试前备份的 DLL 和修改过的配置，保留原语言包。不要用 `git checkout main` 当作代码回滚，main 已经包含另一位 AI 的基础修复。

## 反馈模板

不用先整理全部日志，只需发这两组结果和相关 ERROR 堆栈：

```text
版本：SPT / 游戏 EXE 版本 / 4.0 或 4.1 目录
探针：能否打开 / BOUND 是否成功 / culture / candidates 数
测试 key：
缓存 READBACK PASS：是/否
主菜单文字立刻出现 [ST-PROBE]：是/否
Restore 后文字恢复，第二次也正常：是/否
SP-003 DTO PASS：是/否
相关 ERROR、异常堆栈或 BOUND 中的 MVID：
服务端 DLL 冒烟：未做/通过/失败，出现的 mod 组合和症状
```

收到结果后，下一位 AI 应将成功范围写入进度文档；若失败先修复对应绑定/通知，再继续 S1。不能把单个主菜单标签成功扩写成任务、背包、Dialogue、战局所有界面都支持热刷新。

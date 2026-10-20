# 项目说明（给 AI 协作者）

本文件是这个仓库的「实例事实层」：只写**跟这一台机器、这一个模组绑定**的内容——具体路径、版本号、目录约定、命令。
通用的环世界模组开发知识不写在这里，写进项目技能：`.dsh\skills\<name>\SKILL.md`（开工前先看 `rimworld-mod-101`）。

## 1. 身份

| 项 | 值 |
|---|---|
| Mod 名 | 青的更多特性2【Qing's.More.Traits 2】 |
| packageId | `Qing.More.Traits2` |
| 工坊 PublishedFileId | `3660313939` |
| 内容版本 | 2.6 |
| 作者 | 青茗 |
| 项目根 | `C:\Users\22594\Documents\trae_projects\青的更多特性【More Traits】`（含 `.git`） |
| Mod 本体目录 | `<项目根>\MoreTraits` |
| 部署目标 | `D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits` |

注意三个名字不一样：Mod 显示名带「2」、packageId 是 `Qing.More.Traits2`、程序集/工程是 `QING_Traits`。

## 2. 运行环境（实测）

- RimWorld **1.7.4982 rev1280**（`D:\SteamLibrary\steamapps\common\RimWorld\Version.txt`），程序集版本 1.7.9782.27799。
- `RimWorld.runtimeconfig.json`：`tfm = net10.0`，`includedFrameworks = Microsoft.NETCore.App 10.0.13-waylithclr.dev` —— 1.7 用自研 **WaylithCLR**（基于 CoreCLR）取代 Mono。
- **引擎真身：Unity 已被整个替换，不是 Unity 升版本。** 1.7 跑的是 Ludeon 自研的 **Waylith Engine**，底层取自 RocketWerkz 的 **Brutal** 框架（游戏根目录那堆 `Brutal.*.dll` 就是它）。官方口径：画面玩法不变，性能提升 2–4 倍，1500 mod 的加载从 14 分钟降到 6 分钟。
- 图形栈：**纯 Vulkan**（`Brutal.Vulkan.dll` + `Brutal.Vma.dll`，无 D3D/GL 回退）+ **Slang** 着色器运行期编译（`slang-compiler.dll` 约 25 MB）；窗口走 GLFW（`Brutal.Glfw.dll`），字体走 FreeType，UI 走 ImGui。
- 音频栈：`waylithaudio.dll`（`Waylith.Audio.MiniAudio`）—— 1.6 的 `NAudio.dll` / `NVorbis.dll` 已消失。视频走 `Waylith.VideoDecode.dll`。
- **资源格式没换**：`AssetsTools.NET.dll` 仍在，说明游戏依旧读 Unity 的 `.assets` / `.bundle`。**贴图与音频资产无需任何迁移。**
- 因此：旧的 `RimWorldWin64_Data\Managed` 目录**不存在**；原版程序集平铺在游戏根目录；`Assembly-CSharp.dll` 约 14.9 MB。
- 官方 DLC：Core / Royalty / Ideology / Biotech / Anomaly / **Odyssey**（已装但 `About.xml` 的 `loadAfter` 里没列）。
- 本机 .NET SDK：`9.0.102` 与 `10.0.102`。
- 本机 **只有 Windows PowerShell 5.1，没有 pwsh 7** —— 命令写 `powershell -NoProfile -File`，不要写 `pwsh -File`。

## 2.5 1.7 引擎事实 → 由此推出的制作铁律

> 这一节的每一条都来自本机反编译实测，不是经验推测。写任何 1.7 新内容前先过一遍。

**① `UnityStubs.dll` 是兼容壳，不是 Unity。**
它只有 **930 个类型 / 4919 个方法 / 55 个命名空间**（0.92 MB），而 1.6 那一百多个 `UnityEngine.*Module.dll` 合计远大于此。IMGUI 面完整保留（`GUI` / `GUILayout` / `GUIStyle` / `GUIContent` / `GUISkin` / `GUILayoutUtility` 一个不少，**现有界面代码零改动**），还带着 `TMPro`、`Unity.Mathematics`、`Unity.Collections`、`Unity.Burst`、`Unity.Jobs`、`UnityEngine.InputSystem`、`UnityEngine.UIElements`、`UnityEngine.Video`。
实现方式是**接口转发**：`UnityStubs.Gui.IGuiBackend` 有 31 个抽象方法（`DrawText` / `DrawTexture` / `DrawPrimitives` / `PushScrollView` / `MeasureText` / `RegisterFont` …），由引擎侧 `GuiBackend` 实现，`UnityEngine.GUI.*` 只做参数整理。
→ **铁律：用任何 UnityEngine API 之前，先在 `stubs17` 上下文里查它存在。** 被裁掉的冷门 API（部分 `Physics` / `Terrain` / `AR` 等）会编译失败；1.6 老 DLL 跑到它们会 `MissingMethodException`。

**② 1.6 的 DLL 能免改直接跑，靠的是运行时兼容开关 —— 但本项目不依赖它。**
`RimWorld.runtimeconfig.json` 里有：
```json
"WaylithClr.AssemblyNameRedirects": "UnityEngine*=UnityStubs;Unity.Newtonsoft.Json=;Unity.*=UnityStubs;Assembly-CSharp-firstpass=UnityStubs",
"WaylithClr.LaxAssemblyBinding": true,      "WaylithClr.LaxMemberSignatures": true,
"WaylithClr.LaxCallvirt": true,             "WaylithClr.LaxInheritedFieldRefs": true,
"WaylithClr.LaxInterfaceDispatch": true,    "WaylithClr.LaxTypeRefResolution": true,
"WaylithClr.SkipAccessChecks": true,        "WaylithClr.MonoStringHashCode": true,
"WaylithClr.MonoFloatFormatPrecision": true
```
1.6 DLL 里写死的 `UnityEngine.CoreModule` / `Assembly-CSharp-firstpass` 在运行期被重定向到 `UnityStubs`；连 `string.GetHashCode()` 和浮点格式化都对齐了 Mono 行为。
→ 这些是**给别人家老 Mod 保命**的，不是让本项目偷懒的。本项目的 DLL 永远自己按 net10.0 重编。

**③ Harmony 环境已经为补丁优化过。**
```json
"WaylithClr.JitPatchableAssemblies": "Assembly-CSharp",
"WaylithClr.JitNoInlinePatchableIntoDynamicMethods": true,
"WaylithClr.SkipAccessChecks": true
```
`Assembly-CSharp` 的方法保持可补丁、且不会被内联进动态方法（Mono 时代「补丁被 JIT 内联吃掉」的老坑官方已处理）；`SkipAccessChecks` 让私有成员访问更宽松。`0Harmony.dll` 从 2.34 MB 升到 2.41 MB，补丁三件套（Prefix/Postfix/Transpiler）用法不变。

**④ 渲染天花板很低，特效别指望引擎给。**
默认 frag 无光照、无 HDR、无法线、无 emissive；全屏后处理**只有一个 `saturation` uniform**；**没有抗锯齿**（引擎注释明说 stock 从不挂）。

注意分工：上面说的是**自造渲染**的天花板。**对象级特效原版已经铺好了 71 个可用 ShaderTypeDef**（脉冲/流动/火花/序列帧/色相漂移/光束/水面/扭曲/水花），纯 XML 注入 `shaderParameters` 即可，不需要写 C#、也不需要自绘。做特效前先翻 `1.7特效华丽化指南.md` §3.5 抄配方，别从零自造。

→ 特效优先级固定为：**Fleck / Effecter / Glow ＞ AnimationDef ＞ 软件粒子 ＞ 自绘 Graphics ＞ 自定义 Shader**。细节见 `1.7特效华丽化指南.md`。

**⑤ C# 语言版本 = 14。**
`net10.0` 自带 C# 14，官方也明确承诺模组可用「最新 C# 特性」。本工程 `LangVersion` 已从 12.0 提到 **14.0**（依据：1.6 分支 DLL 冻结、不再重编）。可用：`field` 上下文关键字、`extension` 成员、`params ReadOnlySpan<T>`、无锁 `lock` 等。
→ **若哪天必须重编 1.6，要先把 `LangVersion` 改回 12.0**，否则 C# 13/14 语法编不过。

**⑥ 新增内容仍然只写 `1.7\`，`1.6\` 只读。**

## 2.6 选型梯度：新内容走哪一档

写任何 1.7 新内容前，按这个顺序问自己，**能停在前一档就绝不下探**。

### 第一档：原版 Def 体系（默认，零风险）

`TraitDef` / `HediffDef` / `AbilityDef` / `FleckDef` / `EffecterDef` / `AnimationDef` / `ThingDef`…… 纯 XML，是 Ludeon 自己的契约，1.6 → 1.7 基本没动（实测 `Verse.FleckDef` 的 31 个字段 `addedMembers=[]` `removedMembers=[]`）。

- **1.7 白给的红利是 `Verse.AnimationDef`**：1.6 完全没有，管角色抽搐、甩头、起身、施法摆动，纯 XML 无需编译。原版范例在 `<游戏根>\Data\Anomaly\Defs\AnimationDefs\`。
- 特效优先级（理由见 §2.5 ④）：Fleck / Effecter / Glow ＞ AnimationDef ＞ 软件粒子 ＞ 自绘 Graphics ＞ 自定义 Shader。

### 第二档：`UnityStubs` 的 Unity API（安全，但先查）

IMGUI 面完整，**现有界面代码零改动**；兼容原理与陷阱见 §2.5 ①。两条操作要点：

- 用前先在 `stubs17` 上下文里查存在性，别照 1.6 教程抄。
- 调用了未实现的方法会走 `UnityStubs.StubWarner.LogStub(方法名, 源文件:行号)`，日志搜 `StubWarner` / `LogStub` 定位。

### 第三档：Waylith 引擎层（深水区，默认不碰）

`参考文档\gamedll_1.7\Waylith.dll` 有 857 个类型。`Waylith.Rendering` 是完整的 Vulkan 抽象（`Pipeline`、`BlendState`、`DepthState`、`DrawItemFactory`、`FrameContext`…），另有 `Waylith.Rendering.PostFx`（后处理）与 `Waylith.Rendering.Compute`（GPU 计算）。

代价说清楚：**零文档、无版本契约、引擎小版本升级即可能全废**；一旦依赖就等于给 1.6 分支判死刑（`About.xml` 仍声明 `supportedVersions=1.6`）。要用必须同时满足三条——**非它不可、包在版本分支或 `MayRequire` 里、有降级方案**。查 API 用 `waylith17` 上下文。

## 3. Mod 目录与多版本（LoadFolders）

`MoreTraits\LoadFolders.xml` 的映射：`<v1.6>` → `[/]、[1.6]`；`<v1.7>` → `[/]、[1.7]`。
即**根目录的资源两个版本共享**，版本专属资源放各自的版本目录：

```
MoreTraits\
├─ About\                共享
├─ Languages\            共享（ChineseSimplified (简体中文)\Keyed、English\{About,DefInjected,Keyed}）
├─ Textures\ BookContents\  共享
├─ 1.7\  Assemblies\ Defs\ Patches\      ★ 唯一维护
├─ 1.6\  Assemblies\ Defs\ Patches\      ✗ 冻结，只保存档/旧版兼容
└─ LoadFolders.xml
```

- 加不加 `1.7\` 目录会影响游戏是否把 Mod 标为 `(incompatible version)`，所以**不要删版本目录**。
- 1.6 与 1.7 的 Def/Patches 文件清单目前一致，但 DLL 已分叉：`1.6\Assemblies\QING_Traits.dll` 冻结在 1,184,840 B，不再更新；`1.7\Assemblies\QING_Traits.dll` 是活跃产物，**体积随每次改动变化，此处不做硬记录**（要看当前值直接读文件）。
- 新增内容**只写 1.7**；`1.6\` 只读。

## 4. 依赖

- `About.xml` 的 `supportedVersions` = `1.6`、`1.7`。
- `modDependencies` 里**只有 `brrainz.harmony`**。
- **Biotech 是唯一硬性 DLC 依赖**（描述里中英两处都写明）；Royalty / Ideology / Anomaly / Odyssey 都可不加载 → 引用它们必须条件化。
- `loadAfter` 列了 `brrainz.harmony`、`Ludeon.RimWorld`、`Royalty`、`Ideology`、`Biotech`、`Anomaly` —— 这是**加载顺序**，不等于依赖，别混用。

## 5. 编码与命名规则（违反会被部署脚本或游戏打回）

**编码**

- `MoreTraits\Languages\**` 下的语言文件：**恰好 1 个 UTF-8 BOM**。
- 其余所有 XML / C#：**UTF-8，无 BOM**。
- `Keyed` 目录大小写敏感：首字母大写。`deploy.ps1` 最后一步会纠正，但代码里引用时别写小写。
- `deploy.ps1` 自身必须以 **UTF-8 BOM** 保存（否则 PowerShell 5.1 会按 ANSI/GBK 读，中文注释直接语法错乱）。

**命名**

- **DefName 前缀统一 `QING_`**；XML 里明确标 `ParentName` 或 `Abstract`；`label`、`description` 等必要标签齐全。
- **翻译 key 前缀也是 `QING_`**，格式 `QING_<Feature>_<Element>`；中英各一份，分别放 `MoreTraits\Languages\ChineseSimplified (简体中文)\Keyed\` 与 `MoreTraits\Languages\English\`（**根目录共享，不放版本目录**）。
- **文件名**沿用「英文名_中文说明」：`TraitWorkerBase_工作器基类.cs`、`HediffComp_Shield_护盾系统.cs`。

**Harmony**

- 用 `HarmonyPatch` 特性明确标注目标方法；改前先确认目标上是否已有补丁，能合并就合并，不要重复挂钩（细则见 `.dsh\skills\harmony-patch\SKILL.md`）。

## 6. C# 工程

- 工程文件 `source\QING_Traits.csproj`：SDK 风格，`TargetFramework=net10.0`，`LangVersion=14.0`（C# 14；2026-10 从 12.0 提升，前提是 1.6 分支不再重编），`AssemblyName/RootNamespace=QING_Traits`，`GenerateAssemblyInfo=false`，`AppendTargetFrameworkToOutputPath=false`（→ 产物固定在 `source\bin\Release\QING_Traits.dll`），`DebugType=none` / `DebugSymbols=false`。
- **`EnableDefaultCompileItems=false`：每个 `.cs` 必须显式写在 csproj 的 `<Compile Include>` 里。** 漏登记不会报错，只是你的代码没参与编译——这是本项目最隐蔽的坑。
- 5 个 `<Reference>`（全 `Private=False`），HintPath 均指向 `..\参考文档\gamedll_1.7\`：`Assembly-CSharp.dll`、`UnityStubs.dll`、`0Harmony.dll`、`RimWorld.dll`、`Waylith.dll`。
  - 1.7 已移除 `Assembly-CSharp-firstpass.dll`，本工程不再引用。
  - 1.7 把 8 个 `UnityEngine.*` 模块合并为 `UnityStubs.dll`（原来的 8 个引用精简成 1 个）。
  - `System.*` 由 .NET 10 SDK 自动提供，不需要显式引用。
  - 目录里还有第 6 个文件 `Waylith.UnityCompat.dll`，**未被引用**。
- 1.6 时代的 net472 工程完整备份：`source\QING_Traits.csproj.net472.bak`。
- 源码分层：`source\0 Framework 框架` / `1 Utils 工具` / `2 GameComponents 游戏组件` / `3 TraitSystem 特性系统` / `4 ContentDefs 内容定义` / `5 UI 界面` / `6 Bootstrap 启动`。
- 编译基线：**`0 个警告` + `0 个错误`**（2026-10 实测）。历史上那 2 个 `CS8600` 已在 `source\0 Framework 框架\PatchSystem 补丁系统\Modules 模块\PatchManager_Event_事件管理.cs:1088` 用 `!` 抑制（net10.0 给 `Type.GetMethod` 标了可空返回），现已不再出现。

## 7. API 查询途径

| 目标 | 用什么 | 注意 |
|---|---|---|
| 1.7 原版 API（权威） | **DecompilerServer**（MCP，别名 `decompilerserver`） | 服务启动时**不含任何上下文**：先 `load_assembly` 指向 `<项目根>\参考文档\gamedll_1.7\Assembly-CSharp.dll`，自带 `contextAlias`（如 `qing17`）并 `makeCurrent: true`。加载后约 1.6 万个类型可用 |
| 1.6 行为对照 | **rimsage**（MCP） | 其源码是 1.6 时代（`AssemblyVersion("1.6.9655.19392")`），查到的 API **必须标注"这是 1.6"**，不能直接当 1.7 事实 |
| 本机已注册的 MCP | `json-rimsage`（https://mcp.rimsage.com/mcp）、`custom-decompilerserver`（本地 stdio） | 项目 `.vscode\mcp.json` 是空的 `{"inputs":[],"servers":{}}`，两个 MCP 都在全局连接，**不需要在项目里声明** |

## 8. 常用命令

```powershell
# 编译
dotnet build .\source\QING_Traits.csproj -c Release

# 完整部署（六步：查游戏进程 → 编译 → XML 编码归一 → 拷 DLL 到 1.7\Assemblies → 镜像 Mod → 纠正 Keyed 大小写）
powershell -NoProfile -File .\deploy.ps1
powershell -NoProfile -File .\deploy.ps1 -SkipBuild        # 只同步，不重编译
# 开关：-ModPath / -SkipBuild / -SkipXmlNormalize / -Force

# 翻译：先铺键（1.7 要显式传 DefsRoot），再回填
powershell -NoProfile -File .\tools\Export-DefInjections.ps1 -DefsRoot .\MoreTraits\1.7\Defs -WhatIf
powershell -NoProfile -File .\tools\Apply-Translations.ps1 -TranslationFile .\tools\Translations\XXX.tsv -WhatIf
```

注意：`tools\*.ps1` 两个脚本的**默认路径参数仍写着 `\1.6\`**（历史遗留），1.7 下使用要显式传参。它们的注释示例里出现的 `pwsh` 同样是遗留写法。

## 9. 开发纪律

- `.trae\rules\rule.md` = RIPER-5 工作流（RESEARCH → INNOVATE → PLAN → EXECUTE → REVIEW），每次回复开头标 `[MODE: ...]`；默认从 RESEARCH 开始，**未经批准不动代码**。
- `.trae\rules\项目初始化阅读指南.md` 写明「如果用户没有明确告知使用此文档，请不要阅读此文档」——**不要主动读它**。
- 本项目的标准做法：**先给方案（动哪些文件 + 具体怎么改）→ 停下来等审阅 → 得到明确的"执行"再动手**。
- 改动原版行为前先做调用面体检（`find_callers` / `find_overrides`），把波及面写进方案。
- 同一个验证连续失败两次就停下报告，不要继续换参数试。
- 除非主人明确要求，不要改 `MoreTraits\1.6\`、不要顺手重构、不要清理无关警告。

## 10. 相关技能

`.dsh\skills\` 下（按需自动加载，不触发不消耗上下文）：

| 技能 | 何时看 |
|---|---|
| `rimworld-mod-101` | 开工前、不确定东西放哪 |
| `add-a-trait` | 加/改特性 |
| `harmony-patch` | 改原版行为、写补丁 |
| `def-xml` | 写 Def / PatchOperation / xpath |
| `translation-pipeline` | 中英翻译、DefInjected、BOM |
| `build-and-deploy` | 编译、部署、robocopy |
| `preflight-check` | 收尾自检、交付前 |

## 11. 文档分工（防重复、防失同步）

| 文档 | 定位 | 主要读者 |
|---|---|---|
| `AGENTS.md`（本文件） | **唯一事实源**：路径、版本号、命令、目录约定、制作铁律 | AI 协作者（每次任务自动加载） |
| `README.md` | 仓库门面：这是什么、怎么装、去哪查细节。**不重复事实细节** | 第一次打开仓库的人 |
| `1.7特效华丽化指南.md` | 专项知识：1.7 视觉特效在 Vulkan / Slang 栈上到底能做到什么 | 做特效时查 |

三条硬规矩：

- **游戏版本号、运行时版本、程序集版本只在本文件 §2 写一次。** 其他文档一律写「见 `AGENTS.md` §2」，不要复制数字——复制就会过期（2026-10 就踩过：改完这里忘了改指南）。
- 新增的**通用**模组知识写进 `.dsh\skills\<name>\SKILL.md`；本文件只留「这台机器 / 这个模组」的事实。
- 改动结论同步进文档时，**先改本文件，再让其他文档指向它**，不要反向。

## 12. 项目根的大目录（递归遍历要过滤）

项目根下这几个目录体积大或数量多，**递归列目录务必加过滤条件**：

| 目录 | 内容 |
|---|---|
| `参考文档\` | `gamedll`（1.6 时代）、`gamedll_1.7`（当前编译引用），以及若干说明文档 |
| `可学习mod\` | 第三方模组完整源码，仅供学习 |
| `已归档\` | 已废弃的旧实现 |
| `策划案\` | 需求与设计文档，可能过时，**主人当场说的优先级最高** |
| `TraeSkill\` | Trae 技能与使用指南 |
| `tools\` | 翻译导出 / 套用脚本（`Export-DefInjections.ps1`、`Apply-Translations.ps1`） |

`参考文档\` 与 `可学习mod\` 不进版本库（`.gitignore` 已忽略），`source\bin`、`source\obj` 同样忽略。

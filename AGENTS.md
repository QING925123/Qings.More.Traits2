# 项目说明（给 AI 协作者）

本文件是这个仓库的「实例事实层」：只写**跟这一台机器、这一个模组绑定**的内容——具体路径、版本号、目录约定、命令。
通用的环世界模组开发知识不写在这里，写进项目技能：`.dsh\skills\<name>\SKILL.md`（开工前先看 `rimworld-mod-101`）。

## 1. 身份

| 项 | 值 |
|---|---|
| Mod 名 | 青的更多特性2【Qing's.More.Traits 2】 |
| packageId | `Qing.More.Traits2` |
| 工坊 PublishedFileId | `3660313939` |
| 内容版本 | 2.7.3 |
| 作者 | 青茗 |
| 项目根 | 当前 Git 工作树根（`git rev-parse --show-toplevel`），以下路径均相对该目录 |
| Mod 本体目录 | `<项目根>\MoreTraits` |
| 部署目标 | `D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits` |

注意三个名字不一样：Mod 显示名带「2」、packageId 是 `Qing.More.Traits2`、程序集/工程是 `QING_Traits`。

## 2. 运行环境（实测）

- RimWorld **1.7.5041 rev1065**（`D:\SteamLibrary\steamapps\common\RimWorld\Version.txt`），`Assembly-CSharp.dll` 版本 **1.7.9846.31964**、`RimWorld.dll` **1.7.5041.1065**；`参考文档\gamedll_1.7\` 已于 2026-12-18 与安装源逐份核对 SHA-256，旧版（1.7.9826.40963）备份在 `已归档\02_历史工程与程序集\参考文档\_gamedll_1.7_backup_20261218_045139\`。
- `RimWorld.runtimeconfig.json`：`tfm = net10.0`，`includedFrameworks = Microsoft.NETCore.App 10.0.15-waylithclr.dev` —— 1.7 用自研 **WaylithCLR**（基于 CoreCLR）取代 Mono。
- **引擎真身：Unity 已被整个替换，不是 Unity 升版本。** 1.7 跑的是 Ludeon 自研的 **Waylith Engine**，底层取自 RocketWerkz 的 **Brutal** 框架（游戏根目录那堆 `Brutal.*.dll` 就是它）。官方口径：画面玩法不变，性能提升 2–4 倍，1500 mod 的加载从 14 分钟降到 6 分钟。
- 图形栈：**纯 Vulkan**（`Brutal.Vulkan.dll` + `Brutal.Vma.dll`，无 D3D/GL 回退）+ **Slang** 着色器运行期编译（`slang-compiler.dll` 约 25 MB）；窗口由 `Waylith.Windowing.dll` 选择后端（本机 Windows 的 Auto 默认走 Win32，见 `WindowingPlatform.AutoCandidates`），字体走 FreeType，UI 走 ImGui。
- 音频栈：`waylithaudio.dll`（`Waylith.Audio.MiniAudio`）—— 1.6 的 `NAudio.dll` / `NVorbis.dll` 已消失。视频走 `Waylith.VideoDecode.dll`。
- **资源格式没换**：`AssetsTools.NET.dll` 仍在，说明游戏依旧读 Unity 的 `.assets` / `.bundle`。**贴图与音频资产无需任何迁移。**
- 因此：旧的 `RimWorldWin64_Data\Managed` 目录**不存在**；原版程序集平铺在游戏根目录；`Assembly-CSharp.dll` 约 14.9 MB。
- 官方 DLC：Core / Royalty / Ideology / Biotech / Anomaly / **Odyssey**（已装但 `About.xml` 的 `loadAfter` 里没列）。
- 本机 .NET SDK：`9.0.102` 与 `10.0.102`。
- 本机 **只有 Windows PowerShell 5.1，没有 pwsh 7** —— 命令写 `powershell -NoProfile -File`，不要写 `pwsh -File`。

## 2.5 1.7 引擎事实 → 由此推出的制作铁律

> 这一节的每一条都来自本机反编译实测，不是经验推测。写任何 1.7 新内容前先过一遍。

**① `UnityStubs.dll` 是兼容壳，不是 Unity。**
它只有 **948 个类型 / 5,078 个方法 / 55 个命名空间**（1,040,896 B ≈ 0.99 MB），而 1.6 那一百多个 `UnityEngine.*Module.dll` 合计远大于此。IMGUI 面完整保留（`GUI` / `GUILayout` / `GUIStyle` / `GUIContent` / `GUISkin` / `GUILayoutUtility` 一个不少，**现有界面代码零改动**），还带着 `TMPro`、`Unity.Mathematics`、`Unity.Collections`、`Unity.Burst`、`Unity.Jobs`、`UnityEngine.InputSystem`、`UnityEngine.UIElements`、`UnityEngine.Video`。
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
`Assembly-CSharp` 的方法保持可补丁、且不会被内联进动态方法（Mono 时代「补丁被 JIT 内联吃掉」的老坑官方已处理）；`SkipAccessChecks` 让私有成员访问更宽松。1.7 的 `0Harmony.dll` 是 **2,050,560 B / Harmony 产品版本 3.0.0.0-rc.11**（比 1.6 的 2,485,248 B 反而更小），而且**游戏根目录没有这份 DLL**——它来自 `brrainz.harmony`（workshop `2009463077`）的 `1.7\Assemblies\`，历史运行时日志记录的是旧版 `Harmony Mod v3.0.4.0; Harmony library v3.0.0.0-rc.7`。补丁三件套（Prefix/Postfix/Transpiler）用法不变，但 **rc.7 起无参 `Harmony.PatchAll()` 已标 Obsolete**，必须显式传程序集：`harmony.PatchAll(typeof(SomeType).Assembly)`。

**④ 渲染天花板很低，特效别指望引擎给。**
默认 frag 无光照、无 HDR、无法线、无 emissive；全屏后处理**只有一个 `saturation` uniform**；**没有抗锯齿**（引擎注释明说 stock 从不挂）。

Core 的 ShaderTypes.xml 有 71 个 ShaderTypeDef。对象级效果先查原版材质和参数。自定义 ShaderDef 的注册、编译与显示已在隔离游戏副本验证。残晶屏障通过可选的 1.7 着色器框架接入，实测边界见引擎指南 §3。

→ 特效优先级固定为：**Fleck / Effecter / Glow ＞ AnimationDef ＞ 软件粒子 ＞ 自绘 Graphics ＞ 自定义 Shader**。细节见 `1.7Waylith 新引擎特性指南.md`。

**⑤ C# 语言版本 = 14。**
本工程使用 C# 14。语言特性和目标框架以 `source/QING_Traits.csproj` 为准。
冻结分支只读。若另行要求维护旧版，独立核对目标框架、语言特性和引用，保留主线工程设置。

**⑥ 新增版本专属内容只写 `1.7\`，`1.6\` 只读。贴图统一放公共目录，见 §3。**

**⑦ 富文本标签（`<color>` / `<b>` 等）在 1.7 会被「隐式转换」静默剥掉 —— 补丁里追加文字时必须显式 `ToString()`。**
`Verse.TaggedString` 在 1.7 改了隐式转换的行为（1.6 是直接返回 `RawText`）：

```csharp
public static implicit operator string(TaggedString ts) => ts.RawText.StripTags();  // 1.7 新增 StripTags
public string ToString() => RawText;                                               // 只有 ToString 保留标签
public static TaggedString op_Addition(string t1, TaggedString t2);                // 存在，是陷阱入口
```

`"KEY".Translate()` / `.AsTipTitle()` 之外，凡返回 `TaggedString` 的 API 一旦被当成 `string` 用，标签就没了。**唯一会「连累整串」的写法是 `string + TaggedString` 再赋回 `string`**：

```csharp
// ✗ 致命：op_Addition 先产出 TaggedString，再 op_Implicit → StripTags()，
//   把 __result 里【原有的】<color> 也一并剥掉（不只是新加的那行）
__result += "\n\n" + "QING_XXX_Tip".Translate(pawn.LabelShortCap);
// ✓ 正确：先落到 string，再拼接，不触发隐式转换
__result += "\n\n" + "QING_XXX_Tip".Translate(pawn.LabelShortCap).ToString();
```

**安全名单（不必改）**：`sb.Append/AppendLine(string)`、`string + string`、插值 `$"…{x.Translate()}…"`（走 `ToString()`）、`.Colorize(Color)` 与 `.AsTipTitle()`（两者返回 `string`，内部用 `Resolve()`/`RawText` 拼，标签完好）、`x = "KEY".Translate()` 后单独 `Append`。这些最多只影响自己那一段，不会伤及已有标签。

→ 排查口诀：**看到 `+=` 右边是 `.Translate()` / `.AsTipTitle()` 以外返回 `TaggedString` 的表达式，就补 `.ToString()`**。2026-11 的「记仇」tip 全灰就是这一条（详见 `source\05 Features 具体玩法\TraitFeatures 特性专属机制\记仇\Patch_记仇_恩怨系统.cs` 里 `Trait_TipString_EnmityPatch` 的 `<remarks>`）。
→ 顺带：1.7 的 `Player.log` 在 `<AppData>\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs\Player.log`（首行 `=== Waylith log ===`），**不是** 1.6 时代的父目录根下。

**⑧ 原版 stat 缓存是「写无条件、读看间隔」—— 我们的 StatPart 传 `-1` 是刻意选择，不是疏漏。**

`RimWorld.StatWorker` 上有两层缓存（qing17 实测，`SetCacheability` + `GetValue`）：

```csharp
// 只有 StatDef.cacheable == true 才创建临时缓存表
public void SetCacheability(bool immutable) {
    immutableStatCache = immutable ? new ConcurrentDictionary<Thing, float>() : null;
    if (stat.cacheable) temporaryStatCache = new Dictionary<Thing, StatCacheEntry>();
}

// GetValue(Thing thing, bool applyPostProcess = true, int cacheStaleAfterTicks = -1)
if (cacheStaleAfterTicks != -1 && temporaryStatCache != null && …) return 缓存值;  // 读：间隔必须≠-1
float value = GetValue(StatRequest.For(thing));
if (temporaryStatCache != null) { 写入 (value, TicksGame); }                        // 写：只要 cacheable
```

三条推论：

- `cacheable` 是 **XML 字段**，运行期改无效（`SetCacheability` 只在 Def 加载期跑一次）。要开只能 XML 补丁，且必须配 `[not(cacheable)]` 才幂等。
- **传 `-1` 只写不读**。原版 `Pawn.GetStatValue(def, applyPostProcess)` 的默认值就是 `-1`，所以「只把 cacheable 打开」几乎没有收益 —— 读写要成对改，这正是缓存类优化 mod 还要额外写 Prefix 把 `-1` 换成具体间隔的原因。
- 我们的 `source\06 Content 游戏内容\StatParts 统计部件\StatPart_FactorFromHolder_持有者因子.cs` 与同目录 `StatPart_OffsetFromHolder_持有者偏移.cs` 在 `TransformValue` 里写 `pawn.GetStatValue(statDef, true, -1)`，**是刻意为之**：StatPart 必须反映「此刻」的特性与装备状态，任何过期读都会让特性增减的后效滞后。不要为了省几次计算擅自改成正数。

→ **兼容边界**：玩家若同时装了拉长 stat 缓存间隔的优化 mod（如 Yet another Optimizer 给 `MoveSpeed` 用 20 tick、`GlobalLearningFactor` / `MentalBreakThreshold` 用 120 tick），我们的特性变更到属性生效之间最多滞后 **0.3~2 秒**。这是可接受的表现延迟，**不是 bug**；收到「特性加了属性没变」的报障，先查对方 mod 的 stat 缓存设置，再怀疑我们自己的缓存体系（`source\03 Traits 特性核心\Caches 缓存\`）。

## 2.6 选型梯度：新内容走哪一档

涉及新特性表现、动作、护盾、界面、资源、批量计算或引擎升级，先查 [Waylith 开发流程](.dsh/skills/waylith-development/SKILL.md)。方案中写明复用入口、玩法不变量、降级与验证。普通数值或翻译调整沿用对应专项。

写任何 1.7 新内容前，按这个顺序问自己，**能停在前一档就绝不下探**。

### 第一档：原版 Def 体系（默认，零风险）

`TraitDef` / `HediffDef` / `AbilityDef` / `FleckDef` / `EffecterDef` / `AnimationDef` / `ThingDef`…… 纯 XML，是 Ludeon 自己的契约，1.6 → 1.7 基本没动（实测 `Verse.FleckDef` 的 31 个字段 `addedMembers=[]` `removedMembers=[]`）。

- `Verse.AnimationDef` 在 1.6 已存在，1.7 继续支持。XML 定义动作，播放需要已有触发入口或代码调用。原版范例在 `<游戏根>\Data\Anomaly\Defs\AnimationDefs\`。
- 特效优先级（理由见 §2.5 ④）：Fleck / Effecter / Glow ＞ AnimationDef ＞ 软件粒子 ＞ 自绘 Graphics ＞ 自定义 Shader。

### 第二档：`UnityStubs` 的 Unity API（安全，但先查）

IMGUI 面完整，**现有界面代码零改动**；兼容原理与陷阱见 §2.5 ①。两条操作要点：

- 用前先在 `stubs17` 上下文里查存在性，别照 1.6 教程抄。
- 调用了未实现的方法会走 `UnityStubs.StubWarner.LogStub(方法名, 源文件:行号)`，日志搜 `StubWarner` / `LogStub` 定位。

### 第三档：Waylith 引擎层（深水区，默认不碰）

`参考文档\gamedll_1.7\Waylith.dll` 有 1,005 个类型。`Waylith.Rendering` 是完整的 Vulkan 抽象（`Pipeline`、`BlendState`、`DepthState`、`DrawItemFactory`、`FrameContext`…），另有 `Waylith.Rendering.PostFx`（后处理）与 `Waylith.Rendering.Compute`（GPU 计算）。

代价说清楚：**零文档、无版本契约、引擎小版本升级即可能全废**；一旦依赖就等于给 1.6 分支判死刑（`About.xml` 仍声明 `supportedVersions=1.6`）。要用必须同时满足三条——**非它不可、包在版本分支或 `MayRequire` 里、有降级方案**。查 API 用 `waylith17` 上下文。

## 3. Mod 目录与多版本（LoadFolders）

`MoreTraits\LoadFolders.xml` 的映射：`<v1.6>` → `[/]、[1.6]`；`<v1.7>` → `[/]、[1.7]`。
即**根目录的资源两个版本共享**，版本专属资源放各自的版本目录：

```
MoreTraits\
├─ About\                共享
├─ Languages/English/About/AuthorNote.md   仅冻结版作者说明，旧 DLL 固定路径
├─ Textures\ BookContents\  共享
├─ 1.7\  Assemblies\ Defs\ Patches\ Languages\            ★ 唯一维护
├─ 1.6\  Assemblies\ Defs\ Patches\ Languages\            ✗ 冻结，只保存档/旧版兼容
└─ LoadFolders.xml
```

- 加不加 `1.7\` 目录会影响游戏是否把 Mod 标为 `(incompatible version)`，所以**不要删版本目录**。
- 两个版本独立加载各自的 Def、补丁与程序集。不要依据文件数量、大小或同名关系推断内容一致。
- **所有游戏贴图统一放在 `MoreTraits\Textures\`**，包括仅新版使用的贴图。更换外观时直接更新公共路径下的文件，两版引用同一路径时共用新外观。版本目录下不建贴图目录，不单独维护旧版外观。移动或改名时先核对两版 Def、补丁和源码引用，保留冻结版仍依赖的路径。
- 新增版本专属内容**只写 1.7**；`1.6\` 只读。

## 4. 依赖

- `About.xml` 的 `supportedVersions` = `1.6`、`1.7`。
- `modDependencies` 里**只有 `brrainz.harmony`**。
- **Biotech 是唯一硬性 DLC 依赖**（描述里中英两处都写明）；Royalty / Ideology / Anomaly / Odyssey 都可不加载 → 引用它们必须条件化。
- `loadAfter` 列了 `brrainz.harmony`、`Ludeon.RimWorld`、`Royalty`、`Ideology`、`Biotech`、`Anomaly` —— 这是**加载顺序**，不等于依赖，别混用。

## 5. 编码与命名规则（违反会被部署脚本或游戏打回）

**编码**

- 版本目录的 `Languages\**` 下的语言 XML：**恰好 1 个 UTF-8 BOM**。
- 其余所有 XML / C#：**UTF-8，无 BOM**。
- `Keyed` 目录大小写敏感：首字母大写。`deploy.ps1` 最后一步会纠正，但代码里引用时别写小写。
- `deploy.ps1` 自身必须以 **UTF-8 BOM** 保存（否则 PowerShell 5.1 会按 ANSI/GBK 读，中文注释直接语法错乱）。

**命名**

- **DefName 前缀统一 `QING_`**；XML 里明确标 `ParentName` 或 `Abstract`；`label`、`description` 等必要标签齐全。
- **翻译 key 前缀也是 `QING_`**，格式 `QING_<Feature>_<Element>`。Keyed 和 DefInjected 全部归入各自版本的 Languages，禁止在根目录放语言 XML。1.7 英文作者说明位于 1.7\Languages\English\About，根目录同名文件只供 1.6 旧程序集读取。1.6 仍冻结。
- **文件名**沿用「英文名_中文说明」：`TraitWorkerBase_工作器基类.cs`、`HediffComp_Shield_护盾系统.cs`。

**新增或修改 1.7 特性**按[特性开发流程](.dsh/skills/trait-development/references/trait-def.md)执行。人物正文留在 `degreeDatas`，保留原版悬停。先核对自动生成的机制，再按需在同一 TraitDef 的 `QING_Traits.TraitMechanismExtension` 里补中文，英文随对应字段注入。禁止在正文末尾追加旧绿字。字段用法见[机制面板撰写规范](.dsh/skills/trait-writing/references/机制面板撰写规范.md)。

**新增特性必须过三关**（漏了游戏不报错，只会悄悄掉色、掉标签、没心情）

- **定档** → `MoreTraits\1.7\Defs\TraitRarity\Qing_TraitRarity.xml` 对应档位加一行，或在特性自身挂 `TraitRarityExtension`（二选一，别双写）。
- **打标** → `MoreTraits\1.7\Defs\TraitPool\Qing_TraitTagDefs.xml` 的 `<traitDefNames>` 里加一行（至少 1 个、建议 1~3 个；工业/阅历必须显式判定）。
- **心情线** → 有情绪指向的才写 `ThoughtDef` + `requiredTraits`，纯能力型不需要。
- 判定标准（机制优先的定档标尺、标签语义、心情预算红线）全在 `.dsh/skills/trait-development/references/balance.md`，本文件不复制。

**Harmony**

- 用 `HarmonyPatch` 特性明确标注目标方法；改前先确认目标上是否已有补丁，能合并就合并，不要重复挂钩（细则见 `.dsh/skills/rimworld-implementation/references/harmony.md`）。

## 6. C# 工程

- 工程文件 `source\QING_Traits.csproj`：SDK 风格，`TargetFramework=net10.0`，`LangVersion=14.0`（C# 14；2026-10 从 12.0 提升，前提是 1.6 分支不再重编），`AssemblyName/RootNamespace=QING_Traits`，`GenerateAssemblyInfo=false`，`AppendTargetFrameworkToOutputPath=false`（→ 产物固定在 `source\bin\Release\QING_Traits.dll`），`DebugType=none` / `DebugSymbols=false`，`Nullable=annotations`（2026-11 加入，见下方「可空性」条）。
- **`EnableDefaultCompileItems=false`：每个 `.cs` 必须显式写在 csproj 的 `<Compile Include>` 里。** 漏登记不会报错，只是你的代码没参与编译——这是本项目最隐蔽的坑。
- 5 个 `<Reference>`（全 `Private=False`），HintPath 均指向 `..\参考文档\gamedll_1.7\`：`Assembly-CSharp.dll`、`UnityStubs.dll`、`0Harmony.dll`、`RimWorld.dll`、`Waylith.dll`。
  - 1.7 已移除 `Assembly-CSharp-firstpass.dll`，本工程不再引用。
  - 1.7 把 8 个 `UnityEngine.*` 模块合并为 `UnityStubs.dll`（原来的 8 个引用精简成 1 个）。
  - `System.*` 由 .NET 10 SDK 自动提供，不需要显式引用。
  - 目录里还有第 6 个文件 `Waylith.UnityCompat.dll`，**未被引用**。
- 1.6 时代的 net472 工程完整备份：`已归档\02_历史工程与程序集\source\QING_Traits.csproj.net472.bak`。
- 源码按功能归属。按问题定位入口见[源码架构地图](source/ARCHITECTURE.md)。专属补丁、组件、窗口与缓存跟随功能。编号仅用于排序。旧路径查 `source/SourceMigration_源码迁移清单.csv`（迁移快照，相对 source），后续调整见[路径对照](source/ARCHITECTURE.md#迁移后的路径调整)。
  - `00 Bootstrap 启动入口` 管理生命周期接入、补丁模块装配、方法预热与核心缓存宿主清单。
  - `01 Foundation 基础设施` 管理Harmony 装配框架、调度、缓存框架和事件总线。
  - `02 Shared 公共能力` 管理跨功能数值、文本、随机数和角色工具。
  - `03 Traits 特性核心` 管理特性公共规则、事件处理器、运行时、工作器、特性池、羁绊与稀有度。
  - `04 Systems 通用玩法系统` 管理条件、奖励、事件触发、护盾、伤害、计数、标记等复用机制。
  - `05 Features 具体玩法` 管理独立玩法和特性专属实现。单项特性查 TraitFeatures，复杂特性按名称建子目录。
  - `06 Content 游戏内容` 管理没有专属玩法归属的技能、建筑、物品、任务等。
  - `07 Interface 通用界面` 管理共用控件、绘制、主题、窗口基类和通用弹窗。
  - `08 Settings 模组设置` 管理配置与设置页面。Qing_Mod 启动与保存入口见 Entry 设置与入口，Qing_ModSettings 字段、持久化、应用与概率逻辑见 Data 设置数据，页面导航、事件与任务列表见 Pages 设置页面。
  - `09 Compatibility 模组兼容` 管理外部模组适配、兼容门面和防护补丁。
  - `10 Diagnostics 调试与诊断` 管理日志、启动计时与性能采样。
- **可访问性默认 `internal`（2026-11 起）**：新写的类型除非命中下面三类，一律 `internal`，不要习惯性 `public`。
  - ①**被 XML 引用的 Def 体系类型**必须 `public`：`CompProperties_*` / `HediffCompProperties_*` / `ThoughtWorker_*` / `ModExtension_*` / `QuestNode_*` / `Building_*` / `Hediff_*` / `QING_*Def` 等。RimWorld 靠 `GenTypes.GetTypeInAnyAssembly` + `Activator.CreateInstance` 反射实例化，`internal` 会让它找不到类型（日志报 `Could not find type`，整个 Def 静默丢失）。
  - ②**`[DefOf]` 静态类**保持 `public`。字段由运行时注入，编译器无法推断反射赋值，不要以消除未赋值提示为由改变契约。
  - ③**XML 里以全限定名写死的类型**（`<letterClass>QING_Traits.EventSystem.QING_EventTraitLetter</letterClass>`、`<QING_Traits.EventSystem.QING_EventDef>`）也跟着 ①走，且**改名/挪命名空间时必须同步改 XML**。
  - 其余纯工具类、补丁和辅助类型默认 `internal`。参考 `PatchRegistry` 的模块发现与 `PatchAssembler` 的补丁装配路径，区分模块注册和类级补丁。
  - 例外提醒：`Compatibility_兼容性.cs` 的 `Qing_PatchManager` 是**对外兼容门面**，整体保持 `public`，不要顺手改。
- **可空性上下文**：工程使用 `<Nullable>annotations</Nullable>`，启用注解，默认不启用可空性警告。区分加载期注入与真正可缺失的状态，不要为消除告警大范围修改契约。
  - **天花板很低，别指望它兜空引用**：1.7 的 `Assembly-CSharp` 经 DecompilerServer 检索**不含** `NullableContextAttribute`，原版 API 流入的引用一律被视为非空，编译器不会替我们检查 `pawn.story` / `hediff.def` 这类值。可空性只能保护「我们自己声明并赋值的变量」。
  - 演进方向：新增文件首行写 `#nullable enable`（先例：`source\00 Bootstrap 启动入口\PatchModules 补丁模块装配\PatchManager_Event_事件管理.cs`、`source/04 Systems 通用玩法系统/Abilities 技能管理/Patch_技能描述.cs`、`source/09 Compatibility 模组兼容/Core 兼容基础/Compatibility_兼容性.cs`）；纯自研模型类（`TraitRewardDefs_通用奖励定义.cs`、`ConditionCheckContext_条件检测上下文.cs`、`BookPage_页面定义.cs`）可逐个 enable；RimWorld 继承类（Def / Comp / GameComponent / Patch）保持 annotations，**不要**强行 enable。
- 编译基线为 `annotations` 下零警告、零错误。按实际构建输出报告，单独启用可空性分析的文件以文件内指令为准。

## 7. API 查询途径

| 目标 | 用什么 | 注意 |
|---|---|---|
| 1.7 原版 API | 与安装源一致的本地程序集 | DecompilerServer 可用时核对上下文与目标程序集，缺失时按 `rimworld-implementation` 的 API 参考中的替代流程验证。 |
| 1.6 行为对照 | **rimsage**（MCP） | 其源码是 1.6 时代（`AssemblyVersion("1.6.9655.19392")`），查到的 API **必须标注"这是 1.6"**，不能直接当 1.7 事实 |
| 可用工具 | 按当前会话暴露的能力选择。程序集、项目语义与 Def 查询的证据范围见 `.dsh/skills/rimworld-implementation/references/api.md`。 |

### 游戏内开发测试工具

- 2026-12-22 已通过 Steam 工坊订阅、下载并检查 1.7 程序集：Pickle（`rimworks.pickle`，工坊 `3791648678`，v7.3.0）与 RimLogging（`RimWorks.RimLogging`，工坊 `3733484696`，v1.0.0），目录均为 `<SteamLibrary>\steamapps\workshop\content\294100\<工坊ID>\`。
- 仅用于独立开发测试环境。Pickle 依赖 RimLogging，支持 Harmony 或 Concord；本项目沿用已安装的 Harmony，不额外引入 Concord。两者尚未启用，未进行游戏内测试，不加入正式 Mod 的 `About.xml` 依赖。
- Pickle 内置 `Pickle\` 示例 `.feature` 文件，编写测试时先核对已安装版本的示例和实际步骤定义；测试结果按 `trait-audit` 证据规范归档。

### 参考 DLL 与游戏版本必须对齐

`参考文档\gamedll_1.7\` 是编译引用源。它一旦落后于游戏本体，会冒出三类幽灵问题：反编译看不到某个方法、报错栈的 IL 偏移/token 对不上、新版本才有的 Obsolete 警告看不到。2026-12 就踩过：参考文档停在 2026-10-13 那份，导致 `RimWorld.Trait.TipString` 的 token 差 0x29，白查了半天。

**同步步骤**：先把旧文件整体备份到 `参考文档\_gamedll_1.7_backup_<旧日期>\`，再覆盖；然后 `unload` 旧的 DecompilerServer 上下文、重新 `load_assembly` 记下新 MVID / 类型数；最后 `dotnet build -t:Rebuild` 全量重建（增量编译会漏掉新 DLL 引入的 Obsolete 警告，如 rc.7 的 CS0618）；拿报错栈里的 token 与新上下文对账，能对上就说明参考与运行时一致。

| 文件 | 来源 | 2026-12-18 基线 |
|---|---|---|
| `Assembly-CSharp.dll` | 游戏根目录 | 15,657,984 B，v1.7.9846.31964 |
| `UnityStubs.dll` | 游戏根目录 | 1,040,896 B |
| `RimWorld.dll` | 游戏根目录 | 309,760 B，v1.7.5041.1065 |
| `Waylith.dll` | 游戏根目录 | 1,896,960 B |
| `Waylith.UnityCompat.dll` | 游戏根目录 | 62,976 B（工程未引用） |
| `0Harmony.dll` | **`brrainz.harmony` mod**：`<Steam>\steamapps\workshop\content\294100\2009463077\1.7\Assemblies\` | 2,050,560 B，产品版本 3.0.0.0-rc.11 |

注意 `0Harmony.dll` **不在游戏根目录**，也不是随便哪个汉化 mod 里附带的那份（历史上误用过 `3810048899` 附带的 rc.2）。

## 8. 常用命令

引擎专项见 [验证与命令](.dsh/skills/waylith-development/references/validation.md)。例如 `python -B -X utf8 tools/TraitAudit/waylith.py --profile effects shader --plan` 可预览组合，去掉 `--plan` 执行严格定向回归。完整模式已包含 Waylith 探针，游戏实验另行运行。

```powershell
# 一键回归（默认 Full，检查时不更新审计快照，不部署）
powershell -NoProfile -File .\tools\Run-Regression.ps1
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Quick
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Targeted -Probe Repairs,Performance
# 可加 -Strict 或 -GameDataPath。退出码 0 无阻断，1 检查失败，2 环境或执行错误，3 严格模式有警告。
# 最新报告 tools\TraitAudit\.regression\latest\summary.md，机器数据同目录 results.json。

# 编译
dotnet build .\source\QING_Traits.csproj -c Release

# 架构审计与内存试拆（先完成上面的编译，--edges 列出跨层引用示例）
dotnet run --project tools/ArchitectureAudit -c Release -- --edges

# 完整部署（六步：查游戏进程 → 编译 → XML 编码归一 → 拷 DLL 到 1.7\Assemblies → 镜像 Mod → 纠正 Keyed 大小写）
powershell -NoProfile -File .\deploy.ps1
powershell -NoProfile -File .\deploy.ps1 -SkipBuild        # 只同步，不重编译
# 开关：-ModPath / -SkipBuild / -SkipXmlNormalize / -Force

# 翻译：先铺键，再回填。两个脚本默认维护 1.7
powershell -NoProfile -File .\tools\Export-DefInjections.ps1 -DefsRoot .\MoreTraits\1.7\Defs -WhatIf
$injections = (Resolve-Path -LiteralPath '.\MoreTraits\1.7\Languages\English\DefInjected').Path
powershell -NoProfile -File .\tools\Apply-Translations.ps1 -TranslationFile .\tools\Translations\XXX.tsv -DefInjectedDir $injections -WhatIf

# 特性登记体检（只读，默认只警告不阻断）：稀有度定档 / 分类标签 / 心情线 / 稀有度表头计数
powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1
powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1 -Detail   # 完整列出「无心情线」的特性
powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1 -Fail     # 有未定档 / 未打标时退出码 1
```

翻译导出和回填默认使用 1.7。维护其他版本时同时指定对应的输入与输出目录。

## 9. 开发纪律

- 工作流沿用 RIPER-5（RESEARCH → INNOVATE → PLAN → EXECUTE → REVIEW），每次回复开头标 `[MODE: ...]`；默认从 RESEARCH 开始，**未经批准不动代码**。
  （原 Trae 规则文件已于 2026-12 随其退役删除，规则内化到本节；AI 协作只走 `AGENTS.md` + `.dsh\skills\`。）
- 本项目的标准做法：**先给方案（动哪些文件 + 具体怎么改）→ 停下来等审阅 → 得到明确的"执行"再动手**。
- 改动原版行为前先做调用面体检（调用者、重写与相关引用，工具名以会话为准），把波及面写进方案。
- 同一个验证连续失败两次就停下报告，不要继续换参数试。
- 除非主人明确要求，不要改 `MoreTraits\1.6\`、不要顺手重构、不要清理无关警告。

- 一轮模组更新完成后，在 REVIEW 的交付总结里询问「这轮改动已完成，需要我把它们补进版本更新公告吗？」同一轮只问一次。纯调研、内部规则维护和重复验证无需询问。用户已要求更新公告或明确跳过时，直接按其指示处理。公告是独立的收尾事项，原任务的验证与交付照常完成。具体写法见 `build-and-review` 的交付清单。

### Codex 派活给 DeepSeek

- 代码审查、日志分析或方案复核有独立判断价值时，主代理可主动调用本项目 `.codex/config.toml` 注册的 `deepseek_delegate` MCP 工具，并在同一会话中收回结果。
- 用 `task` 说明具体问题，用 `material` 提供完成任务所需的最少片段和对应文件位置。工具会把这两个字段发送到 DeepSeek API。省略密钥、个人数据及无关仓库内容。
- 主代理根据本地源码或日志核对返回的结论，再决定是否采用。工具不可用时继续本地分析。

## 10. 相关技能

`.dsh\skills\` 下（按任务选读，有些客户端需要主动打开文件）：

| 技能 | 何时看 |
|---|---|
| `rimworld-mod-101` | 开工前、不确定东西放哪 |
| `waylith-development` | 引擎选型、成熟度、性能、制作范例和专项验证 |
| `trait-development` | 新增或修改特性。新增必读定档、标签和心情判定，平衡调整查组合强度 |
| `trait-writing` | **新增或修改特性必读**。仅改数值、关联机制或中英文案也必须逐条核对实际实现、原提示、自动生成项与中英补充说明，交付前复查。 |
| `trait-audit` | 特性机制、羁绊组合、问题追踪与回归，见 `特性机制审计/README.md` |
| `rimworld-implementation` | 按需选择原版 API 核实、Def 与 XML 补丁、Harmony 装配和兼容性 |
| `rimworld-engineering` | C# 设计与注释、共享框架、缓存性能、存档迁移与生命周期 |
| `translation-pipeline` | 中英翻译、DefInjected、BOM |
| `build-and-review` | 交付自检、编译诊断、授权部署与版本公告 |

专项资料由各入口按需指向 `references/`。通用 [.NET 参考资料](.dsh/references/dotnet/DOTNET-SKILLS.md) 保留上游原文和许可，不作为独立项目技能。项目规则、实际游戏程序集与运行时证据优先，外部工具不得自行安装、执行或改造正式 Mod。

## 11. 文档分工（防重复、防失同步）

| 文档 | 定位 | 主要读者 |
|---|---|---|
| `AGENTS.md`（本文件） | **唯一事实源**：路径、版本号、命令、目录约定、制作铁律 | AI 协作者（每次任务自动加载） |
| `README.md` | 仓库门面：这是什么、怎么装、去哪查细节。**不重复事实细节** | 第一次打开仓库的人 |
| `1.7Waylith 新引擎特性指南.md` | 引擎能力、项目用例、证据与验证方法 | 选型和性能测试时查 |

三条硬规矩：

- **游戏版本号、运行时版本、程序集版本只在本文件 §2 写一次。** 其他文档一律写「见 `AGENTS.md` §2」，不要复制数字——复制就会过期（2026-10 就踩过：改完这里忘了改指南）。
- 新增的**通用**模组知识写进 `.dsh\skills\<name>\SKILL.md`；本文件只留「这台机器 / 这个模组」的事实。
- 改动结论同步进文档时，**先改本文件，再让其他文档指向它**，不要反向。

## 12. 项目根的大目录（递归遍历要过滤）

项目根下这几个目录体积大或数量多，**递归列目录务必加过滤条件**：

| 目录 | 内容 |
|---|---|
| `参考文档\` | `gamedll_1.7`（当前编译引用）。旧程序集在 `已归档\02_历史工程与程序集\参考文档\` |
| `可学习mod\` | 第三方模组完整源码，仅供学习 |
| `已归档\` | 本地分类备份，索引见目录内的 `README.md` |
| `策划案\` | 需求与设计文档，可能过时，**主人当场说的优先级最高** |
| `tools\` | 翻译导出 / 套用脚本（`Export-DefInjections.ps1`、`Apply-Translations.ps1`）、特性登记体检（`Check-TraitRegistry.ps1`，开关 `-Detail` / `-Fail` / `-ModRoot`） |

`参考文档\` 与 `可学习mod\` 不进版本库（`.gitignore` 已忽略），`source\bin`、`source\obj` 同样忽略。

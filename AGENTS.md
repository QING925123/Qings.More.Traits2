# 项目说明（给 AI 协作者）

本文件是这个仓库的「实例事实层」：只写**跟这一台机器、这一个模组绑定**的内容——具体路径、版本号、目录约定、命令。
通用的环世界模组开发知识不写在这里，写进项目技能：`.dsh\skills\<name>\SKILL.md`（开工前先看 `rimworld-mod-101`）。

## 1. 身份

| 项 | 值 |
|---|---|
| Mod 名 | 青的更多特性2【Qing's.More.Traits 2】 |
| packageId | `Qing.More.Traits2` |
| 工坊 PublishedFileId | `3660313939` |
| 内容版本 | 2.5 |
| 作者 | 青茗 |
| 项目根 | `C:\Users\22594\Documents\trae_projects\青的更多特性【More Traits】`（含 `.git`） |
| Mod 本体目录 | `<项目根>\MoreTraits` |
| 部署目标 | `D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits` |

注意三个名字不一样：Mod 显示名带「2」、packageId 是 `Qing.More.Traits2`、程序集/工程是 `QING_Traits`。

## 2. 运行环境（实测）

- RimWorld **1.7.4977 rev1248**（`D:\SteamLibrary\steamapps\common\RimWorld\Version.txt`），程序集版本 1.7.9782.27799。
- `RimWorld.runtimeconfig.json`：`tfm = net10.0`，`includedFrameworks = Microsoft.NETCore.App 10.0.10-waylithclr.dev` —— 1.7 用自研 **WaylithCLR**（基于 CoreCLR）取代 Mono。
- 因此：旧的 `RimWorldWin64_Data\Managed` 目录**不存在**；原版程序集平铺在游戏根目录；`Assembly-CSharp.dll` 约 15.5 MB。
- 官方 DLC：Core / Royalty / Ideology / Biotech / Anomaly / **Odyssey**（已装但 `About.xml` 的 `loadAfter` 里没列）。
- 本机 .NET SDK：`9.0.102` 与 `10.0.102`。
- 本机 **只有 Windows PowerShell 5.1，没有 pwsh 7** —— 命令写 `powershell -NoProfile -File`，不要写 `pwsh -File`。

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

## 5. 编码规则（违反会被部署脚本或游戏打回）

- `MoreTraits\Languages\**` 下的语言文件：**恰好 1 个 UTF-8 BOM**。
- 其余所有 XML / C#：**UTF-8，无 BOM**。
- `Keyed` 目录大小写敏感：首字母大写。`deploy.ps1` 最后一步会纠正，但代码里引用时别写小写。
- `deploy.ps1` 自身必须以 **UTF-8 BOM** 保存（否则 PowerShell 5.1 会按 ANSI/GBK 读，中文注释直接语法错乱）。

## 6. C# 工程

- 工程文件 `source\QING_Traits.csproj`：SDK 风格，`TargetFramework=net10.0`，`LangVersion=12.0`，`AssemblyName/RootNamespace=QING_Traits`，`GenerateAssemblyInfo=false`，`AppendTargetFrameworkToOutputPath=false`（→ 产物固定在 `source\bin\Release\QING_Traits.dll`），`DebugType=none` / `DebugSymbols=false`。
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

# 青的更多特性2【Qing's.More.Traits 2】

RimWorld 1.6 特性合集类模组的正式开发工程。底层相对一代完全重写，本体已发布工坊，此仓库是它的开发目录。

## 项目信息

| 项目 | 内容 |
| ---- | ---- |
| Mod 名称 | 青的更多特性2【Qing's.More.Traits 2】 |
| packageId | `Qing.More.Traits2` |
| 作者 | 青茗 |
| 支持版本 | RimWorld 1.6 |
| 必需依赖 | Harmony（`brrainz.harmony`） |
| DLC | 皇权、生物科技必须加载；文化、异象必须加载但可以不使用其内容；奥德赛可不加载，仅少一部分特性与机制 |

## 目录结构

```
青的更多特性【More Traits】/
├── MoreTraits/            # Mod 本体（可直接放进游戏 Mods 目录的那一份）
├── source/                # C# 源码与工程文件（QING_Traits.csproj / .sln）
├── 参考文档/              # gamedll（编译用游戏 DLL）、gameSource（原版反编译源码）
├── 可学习mod/             # 第三方模组源码，仅供学习参考
├── 策划案/                # 需求与设计文档、问题反馈
├── 已归档/                # 已废弃的旧实现，留作历史参考
├── TraeSkill/             # Trae 技能与使用指南
├── .trae/rules/           # 本项目的 AI 协作规则
├── .vscode/               # 编辑器配置与 MCP 配置
└── deploy.ps1             # 一键编译 + 部署脚本
```

编译产物（`source/bin`、`source/obj`）、IDE 配置与日志均已在 `.gitignore` 中忽略；`参考文档/` 与 `可学习mod/` 同样不进版本库，它们只是本机的参考资料。

## Mod 本体（MoreTraits/）

```
MoreTraits/
├── About/                 # 名称、描述、图标、工坊 ID、作者说明
├── BookContents/          # 游戏内说明书的 Markdown 章节（ch1 ~ ch7）
├── Textures/              # 建筑、物品、UI 贴图
└── 1.6/
    ├── Assemblies/        # 编译产物 QING_Traits.dll
    ├── Defs/              # 各类内容定义（特性、健康状态、建筑、技能、仪式……）
    ├── Patches/           # XML 补丁
    ├── Languages/         # 翻译文件
    └── Textures/          # 版本专属贴图
```

版本加载依靠目录约定：游戏只加载与当前版本号同名的子目录（即 `1.6/`）。**本工程没有 `LoadFolders.xml`**，如果以后要同时支持多个游戏版本，才需要新增它来声明条件加载。

## 源码结构（source/）

源码按「编号 + 中文层名」分层，编号本身即建议的阅读顺序，从底层框架一路读到启动：

```
0 Framework 框架     兼容性、事件总线、事件触发、基建、补丁系统、注册中心
1 Utils 工具         通用、检测、日志、数值、地形视觉、文本
2 GameComponents     游戏组件、状态效果（Hediffs / HediffComps）、视觉
3 TraitSystem        特性系统：实现、状态、工作器、缓存、条件检测、奖励、Def 扩展……
4 ContentDefs        内容定义：技能、建筑、物品、JobDriver、精神状态、仪式、贸易……
5 UI 界面            对话框、窗口、信件、通用控件
6 Bootstrap 启动     模组设置（ModSettings）的各个页面与数据类
```

工程文件是**传统格式**，每个 `.cs` 都靠一条 `<Compile Include="...">` 显式登记。新增源文件后必须同步写入 `source/QING_Traits.csproj`，否则文件不会参与编译（这一步很容易漏，漏了通常只表现为「类找不到」）。

## 编译与部署

```powershell
pwsh -File .\deploy.ps1
```

脚本依次完成六件事：

1. 检测 RimWorld 是否正在运行（游戏运行时 DLL 被锁定，复制必然失败）
2. `dotnet build source\QING_Traits.csproj -c Release`
3. 规范化 XML 编码：语言文件补 UTF-8 BOM，其余 XML 去掉 BOM
4. 把 `QING_Traits.dll` 复制进 `MoreTraits/1.6/Assemblies/`
5. 用 robocopy 把 `MoreTraits/` 镜像到游戏 Mods 目录
6. 把镜像后的语言目录里的小写 `keyed` 规范成 `Keyed`（跨平台兼容）

可用开关：

| 开关 | 作用 |
| ---- | ---- |
| `-SkipBuild` | 只同步，不编译 |
| `-SkipXmlNormalize` | 不改动源目录 XML 的编码 |
| `-Force` | 游戏运行中也强制部署 |
| `-ModPath <路径>` | 覆盖默认的 Steam Mods 目录 |

默认目标是 `D:\SteamLibrary\steamapps\common\RimWorld\Mods\MoreTraits`，Steam 库路径变了就用 `-ModPath` 指定。

注意：`deploy.ps1` 本身必须以 **UTF-8 BOM** 保存，否则中文注释在 PowerShell 5.1 下会乱码。

## 开发规范

- **DefName 前缀统一 `QING_`**；XML 中明确标注 `ParentName` 或 `Abstract`；`label`、`description` 等必要标签齐全。
- **翻译 key 前缀统一 `QING_`**，格式 `QING_<Feature>_<Element>`；中文与英文各一份，分别放在 `MoreTraits/1.6/Languages/ChineseSimplified (简体中文)/Keyed/` 与 `.../English/Keyed/` 下。
- **C# 目标框架 v4.7.2，语言版本 C# 12.0**，游戏程序集引用自 `参考文档/gamedll/`（`Assembly-CSharp.dll`、`0Harmony.dll`、各 `UnityEngine.*.dll`）。
- **Harmony 补丁**用 `HarmonyPatch` 特性明确标注目标，并在注释中写清逻辑；改动前先确认目标方法上是否已有补丁，能合并就合并，不要重复挂钩。
- **注释、交互与 git 提交信息使用简体中文**；代码风格向原版靠拢，做好空值检查，避免不必要的 GC 分配。
- 文件命名沿用「英文名_中文说明」：例如 `TraitWorkerBase_工作器基类.cs`、`HediffComp_Shield_护盾系统.cs`。

## 文档与规则

- [.trae/rules/rule.md](.trae/rules/rule.md) —— RIPER-5 工作流：研究 → 创新 → 规划 → 执行 → 审查，未获批准不得动手改代码。
- [.trae/rules/项目初始化阅读指南.md](.trae/rules/项目初始化阅读指南.md) —— 接手项目时的阅读顺序（git 日志 → 策划案 → 目录 → 脚本 → 代码）。
- [.trae/rules/git-commit-message.md](.trae/rules/git-commit-message.md) —— 提交信息的书写约定。
- [策划案/](策划案/) —— 需求与设计；注意策划案可能过时，主人当场提出的需求优先级最高。
- [参考文档/gameSource/](参考文档/) —— 原版反编译源码，查 API 与 Def 字段的第一手依据。
- [可学习mod/](可学习mod/) —— 第三方模组的完整实现，遇到「别人是怎么做的」这类问题时从这里找。

**给协作者的一句话约定**：动手改代码或 XML 之前，先结合具体代码给出执行计划并停下来等审阅；主人明确表示可以执行之后再动手，不要擅自扩大改动范围。

祝模组开发顺利！

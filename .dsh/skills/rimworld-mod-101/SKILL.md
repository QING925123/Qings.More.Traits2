---
name: rimworld-mod-101
description: 在「青的更多特性2」项目里开工前先读这个。讲清 1.6/1.7 双版本目录、根目录与版本目录各放什么、源文件分层（source\0~6）、要改一个功能时该去哪些目录找、以及本项目的硬约定（Biotech 唯一硬依赖、语言文件 BOM、csproj 要显式登记）。当任务是「加/改一个特性、想法、Def、补丁」，或你不确定项目结构时使用。
---

# 这个项目的全貌（1.7 主线 + 1.6 冻结）

## 一句话结构

```
<项目根>\  ← 含 .git，DSH 的项目根就是它
├─ MoreTraits\                 Mod 本体（发布内容）
│  ├─ About\About.xml          packageId / 版本 / 依赖
│  ├─ LoadFolders.xml          1.6 与 1.7 各加载哪些目录
│  ├─ Languages\               语言文件（共享，不放在版本目录里）
│  ├─ Textures\ BookContents\  共享资源
│  ├─ 1.7\                     ★ 唯一维护的版本目录
│  │  ├─ Assemblies\QING_Traits.dll   ← deploy 的产物落到这里
│  │  ├─ Defs\                 全新 Def
│  │  └─ Patches\              对原版/DLC 的 PatchOperation
│  └─ 1.6\                     ✗ 冻结，只保存档兼容，不要再改
├─ source\                     C# 工程（net10.0 / C# 12）
│  ├─ QING_Traits.csproj       每个 .cs 必须显式 <Compile Include>
│  ├─ 0 Framework 框架\        基础设施
│  ├─ 1 Utils 工具\
│  ├─ 2 GameComponents 游戏组件\
│  ├─ 3 TraitSystem 特性系统\  ← 特性相关逻辑主要在这里
│  ├─ 4 ContentDefs 内容定义\  Def 对应的 C# 类（CompProperties / DefModExtension）
│  ├─ 5 UI 界面\
│  └─ 6 Bootstrap 启动\
├─ tools\                      导出/回填翻译的 PowerShell 脚本 + Translations\*.tsv
├─ 参考文档\gamedll_1.7\       ★ 1.7 的 5 个参考程序集（见 build-and-deploy）
├─ 参考文档\gamedll\           1.6 时代的老程序集，只在查 1.6 行为时用
├─ 策划案\                     设计文档（科技树.md / 问题反馈.md）
├─ deploy.ps1                  六步部署脚本
└─ README.md                   面向协作者的项目说明
```

## 1.6 与 1.7 的关系（最容易搞错的一点）

- `LoadFolders.xml` 里 `<v1.6>` 加载 `[/]、[1.6]`，`<v1.7>` 加载 `[/]、[1.7]`。**根目录的东西两个版本都吃**——所以共享资源（Languages / Textures / BookContents / About）放根，版本资源（Defs / Patches / Assemblies）放版本目录。
- 1.6 目录是**冻结快照**：文件清单与 1.7 当前完全一致（Defs 各 105 个 XML，Patches 同名同数），但内容已经开始分叉——实测 `1.7\Assemblies\QING_Traits.dll` = 1,202,176 B 而 `1.6\...\QING_Traits.dll` = 1,184,840 B；`Defs\TraitDefs\Qing_Traits_B.xml` 两边大小差 1 字节。1.6 停在迁移那一刻，之后的改动不会再同步回去。
- **新功能一律只写 1.7**。除非主人明确要求兼容 1.6，否则不要动 `MoreTraits\1.6\`，也不要为了"两边一致"把 1.7 的改动复制过去。

## 要改一个东西，去哪儿找

| 想做的事 | 去哪 |
|---|---|
| 新增一个特性（Trait） | `MoreTraits\1.7\Defs\TraitDefs\` + 可能 `source\3 TraitSystem\` |
| 给原版/DLC 的 Def 打补丁 | `MoreTraits\1.7\Patches\`（按 DLC 分文件，见 def-xml） |
| 新增自己的 Def 类型 | `source\4 ContentDefs\` 建类 + `MoreTraits\1.7\Defs\` 写 XML |
| 改游戏运行时行为 | `source\` 加 Harmony 补丁（见 harmony-patch） |
| 界面上加东西 | `source\5 UI 界面\` |
| 加配置项 / 新游戏组件 | `source\2 GameComponents\`、`source\6 Bootstrap 启动\` |
| 中英翻译 | `MoreTraits\Languages\`，工具在 `tools\`（见 translation-pipeline） |
| 设计意图、数值定案 | `策划案\`，先读再改 |

## 项目硬约定（违反会被部署脚本或游戏当场打回）

1. **Biotech 是唯一硬性 DLC 依赖**。皇权 / 文化 / 异象 / 奥德赛都可以不加载，所以任何引用它们的代码与 XML 都必须做条件化：XML 用 `<li Class="PatchOperationFindMod">` 或把文件放进 `Patches\*_Royalty.xml` 这类单独文件，C# 用 `ModsConfig.RoyaltyActive` 之类的判断。`About.xml` 的 `<loadAfter>` 是**排序**不是依赖，别用它当依赖声明。
2. **语言文件必须恰好 1 个 UTF-8 BOM**。其余 XML 一个 BOM 都不要。`deploy.ps1` 的 `Set-XmlEncoding` 会强制这一步并修复 `EF BB BF EF BB BF` 双 BOM；`Keyed` 目录首字母要大写（脚本最后一步会纠正，但你写代码时别引用成小写）。
3. **`EnableDefaultCompileItems=false`**：新增 `.cs` 必须同时写进 `source\QING_Traits.csproj` 的 `<Compile Include>`，否则编译时静默不参与（不报错，只是你改的代码没生效）。
4. **不能用 `pwsh`**。本机只有 Windows PowerShell 5.1，命令要写 `powershell -NoProfile -File .\deploy.ps1`。`pwsh` 在本机不存在，写了直接 CommandNotFoundException。
5. **先方案后执行**。改代码前先给"要动哪些文件 + 具体怎么改"，停下来等主人说"执行"。

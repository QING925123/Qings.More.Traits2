---
name: rimworld-mod-101
description: 本项目开工入口。定位实际工作树、加载范围与工程约束，按任务选择技能。
---

# 开工先定位

涉及技能表现、护盾、界面、声音、资源、批量计算或引擎升级时，从 [Waylith 开发流程](../waylith-development/SKILL.md) 选对应章节。

从当前工作树根目录读 `AGENTS.md`，核对相关未提交改动。路径取当前仓库，版本与命令查 §2、§6、§8。工程使用 **C# 14**，以后以 `source/QING_Traits.csproj` 的 `LangVersion` 为准。需要规模、版本差异或产物信息时现场查询。

## 从需求找到入口

- 先看 `MoreTraits/LoadFolders.xml`。维护 `MoreTraits/1.7/`，冻结的 `1.6/` 只读。各版本独立维护语言 XML，根目录 Languages 只保留旧版英文作者说明。Textures、BookContents、About 为共享资源。
- 新增和替换游戏贴图统一使用 `MoreTraits/Textures/`，包括新版独有贴图。换图沿用公共路径，不另存旧版外观。详见 AGENTS.md §3。
- 新内容先查同类 Def、父模板、扩展和工作器。沿 `defName` 搜索登记表、补丁、翻译和代码，跟到实际运行入口。文件名和目录只帮助定位，不能控制加载。不要为普通功能新增 DLC 依赖。
- 编码、命名和依赖见 §4–5。默认编译项已关闭，新增或移动 .cs 必须核对工程中的相对路径。对照 §9 先给方案获批再改，按 §12 过滤大目录。

## 按任务选读

按任务从下表选入口，跟随相关链接读取所需章节。普通数值修改无需加载 Harmony 或性能诊断资料。

| 任务 | 入口 |
|---|---|
| 新增或修改特性 | [新增与修改流程](../trait-development/references/trait-def.md)，同步按 [特性文案](../trait-writing/SKILL.md) 核对最终机制 |
| 机制、羁绊或回归 | [特性审计](../trait-audit/SKILL.md) |
| 原版 API、Def、XML 或 Harmony | [机制实现](../rimworld-implementation/SKILL.md) |
| C# 设计、注释、热点或存档 | [工程维护](../rimworld-engineering/SKILL.md) |
| 中英文与语言文件 | [翻译流程](../translation-pipeline/SKILL.md) |
| 交付、编译、部署或更新公告 | [构建与交付](../build-and-review/SKILL.md) |

[通用 .NET 资料](../../references/dotnet/DOTNET-SKILLS.md) 仅在专项问题需要时查阅，以项目约定与实测为准。

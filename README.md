# 青的更多特性2【Qing's.More.Traits 2】

RimWorld 特性合集类模组的正式开发工程。底层相对一代完全重写，本体已发布工坊，此仓库是它的开发目录。

**当前主开发版本是 RimWorld 1.7。**这是一次彻底的引擎换代，不是 Unity 升版本：Unity 被 Ludeon 自研的 **Waylith Engine**（底层取自 RocketWerkz 的 **Brutal** 框架）整个替换，运行时由 **WaylithCLR**（基于 CoreCLR）取代 Mono，工程已迁移到 **.NET 10**。画面与玩法不变，官方实测性能提升 2–4 倍。1.6 分支已冻结，只保留兼容，不再更新内容，也**不再重编**。

引擎换代究竟改了什么（图形栈、音频栈、资源格式、兼容开关），以及本机的确切版本号，见 [AGENTS.md](AGENTS.md) 的 §2。**本文档不重复那些数字。**

## 项目信息

| 项目 | 内容 |
| ---- | ---- |
| Mod 名称 | 青的更多特性2【Qing's.More.Traits 2】 |
| packageId | `Qing.More.Traits2` |
| 作者 | 青茗 |
| 支持版本 | RimWorld 1.6、1.7（1.7 为当前开发目标） |
| 工坊 ID | 3660313939 |
| 当前内容版本 | 2.7.3（正文见 `MoreTraits/About/About.xml`） |
| 必需依赖 | Harmony（`brrainz.harmony`） |
| DLC | 生物科技（Biotech）是唯一的硬性依赖；皇权、文化、异象、奥德赛均可不加载，只是会失去相应的联动特性与机制 |

`About.xml` 的 `loadAfter` 另列了 RimWorld、Royalty、Ideology、Biotech、Anomaly（其中没有 Odyssey）；`loadAfter` 只影响加载顺序，不等于依赖。

## 仓库结构

```
青的更多特性【More Traits】/
├── MoreTraits/            # Mod 本体（可直接放进游戏 Mods 目录的那一份）
│   ├── About/ Languages/ BookContents/   # 全版本共享
│   ├── Textures/          # 所有游戏贴图统一存放，换图时各版本共用新外观
│   ├── 1.7/               # 当前开发分支，含专属译文
│   ├── 1.6/               # 冻结的旧版本分支，含旧版专属译文，只读
│   └── LoadFolders.xml    # 版本目录加载声明
├── source/                # 按功能组织的 C# 源码与 QING_Traits.csproj
├── tools/                 # 翻译导出与套用脚本
├── 参考文档/              # gamedll（1.6 时代）、gamedll_1.7（当前编译引用）
├── 可学习mod/             # 第三方模组源码，仅供学习
├── 策划案/                # 需求与设计文档、问题反馈
├── 已归档/                # 本地分类备份，留作历史参考
├── .dsh/skills/           # 项目技能与专题说明
├── .dsh/references/       # 按需查阅的外部参考资料
└── deploy.ps1             # 一键编译 + 部署脚本
```

目录内部的层级（`MoreTraits/` 怎么分版本、`source/` 怎么分层）见 AGENTS.md 的 §3 与 §6。编译产物（`source/bin`、`source/obj`）、`参考文档/`、`可学习mod/` 均不进版本库。

## 开始开发

```powershell
# 编译并部署：查游戏进程 → 编译 → XML 编码归一 → 拷 DLL → 镜像 Mod → 纠正 Keyed 大小写
powershell -NoProfile -File .\deploy.ps1
```

本机**只有 Windows PowerShell 5.1、没有 pwsh 7**，所以是 `powershell` 而不是 `pwsh`。四个开关、翻译脚本的用法、以及 `tools\*.ps1` 默认路径仍写着 1.6 这个坑，见 AGENTS.md §8。

三条最常踩的线（完整清单见 AGENTS.md §5 与 §9）：

- 新增 `.cs` **必须**登记进 `source/QING_Traits.csproj` —— 工程设了 `EnableDefaultCompileItems=false`，漏登记不报错，只是那段代码根本没参与编译。
- 新内容**只写 `MoreTraits/1.7/`**，`1.6/` 已冻结。
- 语言文件带 **1 个** UTF-8 BOM，其余 XML **不带**；`deploy.ps1` 会自动归一，但手写时别指望它兜底。

## 去哪查

| 想知道 | 去哪个文档 |
| ---- | ---- |
| 从玩法问题定位源码、配置和存档入口 | [源码架构地图](source/ARCHITECTURE.md) |
| 目录约定、LoadFolders、源码分层 | [AGENTS.md](AGENTS.md) §3、§6 |
| 新内容该用哪档技术（纯 Def / UnityStubs / Waylith） | [AGENTS.md](AGENTS.md) §2.6 |
| 怎样分析性能、选择并行计算与渲染方案 | [AGENTS.md](AGENTS.md) §2.5、[1.7Waylith 新引擎特性指南.md](1.7Waylith%20新引擎特性指南.md) |
| 编码、命名、BOM、Harmony 规范 | [AGENTS.md](AGENTS.md) §5 |
| 查 1.7 原版 API 的正确姿势 | [AGENTS.md](AGENTS.md) §7 |
| 加特性 / 写补丁 / 写 Def 的具体流程 | [新增特性全流程](.dsh/skills/trait-development/references/trait-def.md)、[双栏写法](.dsh/skills/trait-writing/SKILL.md)、[机制实现](.dsh/skills/rimworld-implementation/SKILL.md) |
| 交付前自检清单 | [构建与交付](.dsh/skills/build-and-review/SKILL.md) |

## 文档与规则

- [AGENTS.md](AGENTS.md) —— **唯一事实源**：路径、版本号、命令、制作铁律。改完任何东西先同步这里。
- [1.7Waylith 新引擎特性指南.md](1.7Waylith%20新引擎特性指南.md) —— Waylith 性能分析、并行任务、着色器与角色动画的项目用例和验证方法。
- [.dsh/skills/](.dsh/skills/) —— 项目技能：加特性、写补丁、写 Def、翻译、部署、自检。工作流沿用 RIPER-5（研究 → 创新 → 规划 → 执行 → 审查），未获批准不得动手改代码。
- [策划案/](策划案/) —— 需求与设计；注意策划案可能过时，主人当场提出的需求优先级最高。
- [可学习mod/](可学习mod/) —— 第三方模组的完整实现，遇到「别人是怎么做的」这类问题时从这里找。

**给协作者的一句话约定**：动手改代码或 XML 之前，先结合具体代码给出执行计划并停下来等审阅；主人明确表示可以执行之后再动手，不要擅自扩大改动范围。

祝模组开发顺利！

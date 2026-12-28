---
name: translation-pipeline
description: 「青的更多特性2」的中英翻译流水线：中文内联在 Def XML、英文靠 Languages\English\DefInjected 注入的反向模式；键路径推导规则、Export-DefInjections.ps1 与 Apply-Translations.ps1 的真实参数与安全约束、TSV 三列格式（含文件限定列）、语言文件必须 1 个 UTF-8 BOM、以及 1.7 下脚本默认路径仍是 1.6 的注意事项。当任务是「翻译」「加英文」「DefInjected 报错」「Duplicate def-injected translation key」「BOM」时使用。
---

# 翻译流水线（中文为源，英文注入）

## 0. 心智模型

- **中文**直接内联写在 Def XML 里（`<label>` / `<description>` 的真实内容）。
- **英文**放在加载目录的 `Languages\English\DefInjected\<Def类型目录>\*.xml`，用键路径覆盖 Def 字段。
- 共享译文放根目录，版本独有的定义、字段路径或译文放对应版本目录，详见 AGENTS.md §3、§5。导出和回填前核对目标目录，检查共享目录与当前版本合并后是否有重复键。旧版目录仍冻结。
- 目录实况：`Languages\ChineseSimplified (简体中文)\Keyed`、`Languages\English\{About, DefInjected, Keyed}`。注意中文目录名带 ` (简体中文)` 后缀，这是既有约定，别改成 `ChineseSimplified`。
- **语言文件必须恰好 1 个 UTF-8 BOM**，其余 XML 一个都不要。`deploy.ps1` 的 `Set-XmlEncoding` 会强制并修双 BOM。

## 1. 键路径规则（与 `DefInjectionPackage.SetDefFieldAtPath` 对应）

```
<label>刚愎自用</label>                                  → QING_GBZY.label
<degreeDatas><li><label>刚愎自用</label></li></degreeDatas> → QING_GBZY.degreeDatas.0.label
<stages><li><description>……</description></li></stages>    → QING_XXX.stages.0.description
```

列表 `<li>` 用「父字段名 + 从 0 开始的序号」。优先按当前 Def 用脚本生成，再核对列表顺序和人工补充键。键名写错的后果：游戏不会崩，但控制台刷红字、该条翻译静默失效。

## 2. 两个脚本的分工

```
tools\Export-DefInjections.ps1   把键铺好（生成骨架，值先用中文原文占位）
tools\Apply-Translations.ps1     把值换掉（按 TSV 把英文写进去）
```

### Export-DefInjections.ps1

| 参数 | 默认 |
|---|---|
| `-DefsRoot` | `<Mod根>\MoreTraits\1.6\Defs` ← **注意：默认仍是 1.6，1.7 维护时要显式传** |
| `-OutDir` | `<Mod根>\MoreTraits\Languages\English\DefInjected` |
| `-ReportPath` | 留空则不生成待翻译清单 JSON |
| `-WhatIf` | 只统计打印，不落盘 |

安全设计（都已实现，别绕过）：抽象基类（没有 `<defName>` 的模板）不产键；只导出值含汉字的叶子；目标目录名优先复用已有目录（原版对目录名有"去掉末字符再试一次"的回退，所以 `TraitDefs` 目录同样指向 `TraitDef`）；已有英文译文绝不被中文占位覆盖。

两个必须知道的坑：

1. **单 `<li>` 列表**：PowerShell 会把单元素数组解包成标量，`.Count` 变 `$null`，导致只挂一个 `<li>` 的列表被整段漏掉。脚本里已用 `@( ... )` 包住命令调用修复——**你自己写类似遍历时也要这么包**。
2. **人工补充键**：有些键源 XML 里根本没节点，但注入有效（最典型 `ThoughtDef` 顶层 `.label`）。脚本会把这类"孤儿键"原样搬到输出里，别手动删。

输出末尾的报表要看两个红/黄段：**必须删除/归档的旧文件**（同目录撞键 → 游戏报 `Duplicate def-injected translation key`）和**未匹配的旧键**（Def 可能已改名/删除）。

### Apply-Translations.ps1

| 参数 | 说明 |
|---|---|
| `-TranslationFile` | 必填，TSV 路径（相对路径按项目根解析） |
| `-DefInjectedDir` | 默认 `<项目根>\MoreTraits\1.6\Languages\English\DefInjected` ← **同为 1.6 默认** |
| `-BackupDir` | 默认 `<项目根>\已归档\04_翻译与语言备份\Languages_翻译重构\回填前备份` |
| `-WhatIf` | 只报告不写盘不备份 |

TSV 格式（UTF-8、制表符、`#` 开头为注释）：

```
翻译键 <TAB> 英文译文 <TAB> 可选的文件限定
QING_BXBF.degreeDatas.0.label	Slovenly
```

- **只替换当前值含汉字的键**：已是纯英文的不动 → 同一份 TSV 重复跑是幂等的。
- 第 3 列（文件限定）是必需的逃生门：同一个 defName 可能同时是两种 Def 类型（例如 `QING_CrystalShield` 既是 AbilityDef 又是 HediffDef），label 相同但 description 完全不同，不限定就会改错另一个。
- 每个被改文件先备份到 `-BackupDir`（保持相对结构）；写入用带 BOM 的 UTF-8，`PreserveWhitespace` 保住缩进与 `EN:` 注释。
- 报表会列出"TSV 里写了但找不到的键"（拼写护栏）和改动文件清单。

## 3. 标准流程

从项目根用 Windows PowerShell 执行。两个脚本的默认路径仍涉及旧分支，分别显式指定维护中的 Def 和共享翻译目录。回填脚本用路径长度计算文件限定和备份相对路径，传入无尾分隔符的绝对目录。

```powershell
powershell -NoProfile -File .\tools\Export-DefInjections.ps1 -DefsRoot .\MoreTraits\1.7\Defs -WhatIf
```

核对新增键、旧键和文件归属，获批后去掉 `-WhatIf` 铺键。按主题准备 TSV，替换下例批次名后预演。

```powershell
$injections = (Resolve-Path -LiteralPath '.\MoreTraits\Languages\English\DefInjected').Path
powershell -NoProfile -File .\tools\Apply-Translations.ps1 -TranslationFile .\tools\Translations\XXX.tsv -DefInjectedDir $injections -WhatIf
```

确认限定路径、命中键和备份位置后再正式回填，一次一个批次。源文改变但旧译文仍是英文时，脚本会跳过，需逐项核对并更新。检查实际差异、中英占位符、标签、重复键、XML 解析和单 BOM。不要为了改编码运行部署。

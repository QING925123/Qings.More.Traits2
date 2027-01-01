# 1.7 中英翻译审计

从项目根运行。使用 Windows PowerShell 5.1 和 Python 3.10 以上的标准库。默认只读，命令不写模组文件，不部署，不调用外部服务。

```powershell
powershell -NoProfile -File .\tools\Check-Translations.ps1
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Query QING_BX
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Query 永耀星辉
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Query "AbilityDef:QING_CrystalShield.label"
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Report
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Strict
```

## 查位置

英文 Keyed 与同一加载目录的中文文件同名、同序。DefInjected 保留注入类型目录，目录内沿用中文 Def 的子目录、文件名和字段顺序。名称、正文与面板扩展放在同一份译文中。一个 XML 包含多种 Def 类型时，按类型分别查找。

例如 [SR 中文定义](../../MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_SR.xml) 对应 [1.7 英文](../../MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Qing_Traits_SR.xml)。文件头记录中文来源，已有 EN 注释可能是旧文，校对以源定义和机制为准。维护时按功能源文件归入现有译文，避免按修改批次新建文件。`test_source_layout_and_order` 会检查归属和顺序。

查询实时扫描工作树。给出 defName 或完整中英文 label 可查看该定义的各字段及最多两层 XML 引用的技能、状态和心情。完整字段键仅返回该字段。同名键用 Def 类型限定，Keyed 可用完整键。没有精确结果时按键名子串查找。查询仍会显示全库检查总数。

[位置索引](TranslationMap.json) 的 entries 用“类型:键”区分不同类型的同名字段，zh 和 en 是相对仓库根的路径和起始行号。source 和 translation 是去除首尾空白后文本的 SHA-256 前 20 位，用于检测改动。related 记录 XML 中匹配目标 defName 的引用，可能包含同名候选。不会推断 C# 动态引用、实际触发条件或 DLC 启用情况。

## 改动后检查

1. 先运行 `-Report`，打开[审计报告](TranslationReport.md)。优先看“中文变更”、缺失和重复。中文更新、英文指纹未变会触发警告。中英同时改动或仅行号变化会得到索引提示。首次建库仅记录当时内容，不代表历史译文均已审校。
2. 对照原文与机制复核，只修改维护版目录。数字、富文本和术语检查只提供线索，无法判断全部语义。旧注释检查只比较含汉字的 EN 注释，忽略空白及导出转义。数字比较保留重复次数，不要求顺序一致。PAWN 代词允许按语法调整。
3. 审阅全部差异后再显式刷新。此操作会将整个工作树作为新基线，未处理的“中文变更”提醒也会被重置。更新前先保留需要跟进的记录。重新生成报告以便查看新基线下仍存在的问题。

```powershell
powershell -NoProfile -File .\tools\Check-Translations.ps1 -UpdateIndex
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Report
python -B -X utf8 tools/Translations/test_audit.py -v
```

测试包含实时索引一致性检查，源文或位置有变时应先检查差异。退出码 0 表示无阻断，1 表示结构或数字参数等错误，2 表示执行异常，3 表示严格模式存在警告，4 表示查询无匹配。错误和严格模式未通过时不会刷新索引。Python 入口为 `python -B -X utf8 tools/Translations/audit.py`，支持 `--query`、`--report`、`--strict`、`--update-index`。

## 维护规则

- [术语表](Glossary.tsv) 采用制表符分列。中文与 label 完全相同会核对推荐名称，第四列可选的正则匹配需复核的英文表达。局部地图、叠层和百分点需要结合上下文判断。
- [例外配置](TranslationExceptions.json) 仅用于已知路径。羁绊按 QING_BondDef.PostLoad 对应旧字段。人工补充的 ThoughtDef 名称定位到定义起始行。指定物品的 useLabel 使用继承偏移假设，索引以 route 标明，仍需实机确认。出现未知注入时先查父模板和运行期构造，勿自动删除。
- 只读取 1.7 的语言 XML 和具名 Def，根目录出现语言 XML 将报错。未展开所有原版父模板、补丁、抽象 Def 或源代码文本。现有 TSV 批次不参与审计，审计不会回填译文。

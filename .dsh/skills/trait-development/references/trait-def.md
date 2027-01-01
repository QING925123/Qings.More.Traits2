# 新增或修改特性的工作流程

新增或修改特性前必读 [trait-writing](../../trait-writing/SKILL.md)。只改数值、关联 Def、C# 行为或文案也要查受影响的特性，按最终实现核对中英介绍。

## 0. 先确认三件事

1. **要不要新 defName？** 项目里 defName 一律 `QING_` 前缀（`QING_GBZY`、`QING_JPLJ`、`QING_MQRC`…）。新特性用中文名的拼音首字母大写作为缩写（如「傲娇」用 `QING_AJ`）。先查 1.7 的现有特性 ID。缩写冲突时保留先占用的 ID，给新特性追加 `_<区分后缀>`，优先用能体现差异的拼音缩写，并检查完整 ID 唯一。
2. **实际行为由谁控制？** 从 Def 追到扩展、工作器和消费位置。新行为先看已有配置能否表达，再按 [工程维护](../../rimworld-engineering/SKILL.md) 选择入口。
3. **是不是模板（Abstract）？** 如果你写的是被其他 Def `ParentName` 继承的模板，**不要**给它 `<defName>`（有 defName 的子节点才会被当独立 Def，模板用 `Name="..." Abstract="True"`），否则会被当成真特性加载。

## 1. 落点

- `MoreTraits\1.7\Defs\TraitDefs\` 下沿用同类主题文件。子目录只组织文件，涉及可选目标时按 [Def 与 XML](../../rimworld-implementation/references/xml.md) 核对引用。
- **绝不要写进 `MoreTraits\1.6\`**，那是冻结分支。
- 文件编码 UTF-8 **不带 BOM**（BOM 只给 `Languages\` 下的语言文件，见 [部署说明](../../build-and-review/references/deploy.md)）。

## 2. 先实现玩法，确定文字的来源

按每个程度列出「触发条件 → 对谁生效 → 结果 → 代价或失效条件」。先做 Def 和实际执行逻辑，最后才补说明。改共享技能、状态、奖励或代码时，反查引用者，列出哪些特性的行为或显示会随之改变。

1. 在 `degreeDatas/li` 写 `label` 和人物 `description`。用 `{PAWN_nameDef}` 等原版占位符，按[正文风格](../../trait-writing/references/正文写作风格.md)写人物经历。常驻加算填 `statOffsets`，乘算填 `statFactors`，技能等级填 `skillGains`。检查工作要求、实际获取入口和双向 `conflictingTraits`。
2. 能力、健康状态、事件计数、奖励、羁绊优先复用已有配置。确认引用能解析、触发代码已注册，可选 DLC 缺失时仍能加载。确需新行为时按 [AGENTS.md `6](../../../../AGENTS.md) 选源码目录，在 `source/QING_Traits.csproj` 显式登记新文件。Def 由目录扫描。
3. 按[平衡与登记](balance.md)定档、打标、判断心情线。稀有度表和 `TraitRarityExtension` 二选一。至少一个分类，建议一到三个，单独判断工业和阅历。有情绪指向再配 `ThoughtDef.requiredTraits` 并核对心情预算。登记文件见 [AGENTS.md `5](../../../../AGENTS.md)。

## 3. 从玩家能看到的内容找缺口

先不挂面板扩展。按下表逐项检查，同一特性可以走多行。只有最后仍缺信息才补字段。

| 已实现的效果 | 先看哪里 | 需要作者做什么 |
|---|---|---|
| 人物故事、属性、技能等级、其他动态提示 | 左侧原提示 | 已完整就结束，允许没有右栏 |
| 通用主动技能 | 右栏的技能名和说明 | 先修正 AbilityDef 源文。只有一个技能且详情过长才用 `skillDescription` 摘要 |
| 计数任务、羁绊、平均患病间隔 | 右栏的目标、档位或间隔 | 核对过滤条件、奖励、重置时机和例外，缺什么补什么 |
| 指定免疫、崩溃限制、单阶段常驻效果 | 先看原提示，再查扩展可选开关 | 能准确表达才开启，检查是否与左侧重复 |
| 自定义按钮、隐藏被动、条件分支 | 实际按钮、触发与清理代码 | 用 `skills`、`statusDescription` 或 `sections` 补充，能绑定的数字用数值槽 |

按[字段与实例](../../trait-writing/references/机制面板撰写规范.md)在已有 `modExtensions` 中修改同一个面板扩展，首次添加尽量放末尾。面板只说明已有玩法。迁移旧条目时先逐条确定旧说明的新去处，再同步去掉中英正文的旧颜色段，保留人物正文和原有动态提示。

## 4. 同步英文

按[翻译流程](../../translation-pipeline/SKILL.md)检查本版 DefInjected。原版字段、能力和状态各译在来源 Def，手写面板译在特性下。只改数值也检查中英备用值和已有摘要。调整列表、继承或补丁后重新核对实际索引。不要顺带刷新冻结版。

## 5. 验收与交付

在项目根按改动范围运行。前两项检查登记和翻译，涉及行为、扩展或多项联动时再做快速回归和对应的[专项验证](../../trait-audit/SKILL.md)。

~~~powershell
powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1 -Fail
powershell -NoProfile -File .\tools\Check-Translations.ps1 -Strict
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Quick
~~~

如果 PowerShell 在启动翻译检查时提示 `AuthorizationManager check failed`，可在项目根直接运行同一检查器 `python -B -X utf8 tools/Translations/audit.py --strict`。严格检查通过后仍要查看与本次修改有关的数字提示。

- 按[双向核对清单](../../trait-writing/references/正反案例与自检清单.md)记录每项效果由哪一栏、哪个字段负责。区分静态通过、已进游戏验证和待测。历史特殊项分开报告。
- 有状态的机制覆盖获得、抑制、恢复、移除和读档。改 C# 或工程时按[交付清单](../../build-and-review/references/review.md)编译。正式部署单独授权。

# 青的更多特性 · 机制审计

先读 [审计进度](Reports/审计进度报告.md)，按 [问题追踪](问题追踪.md) 进入案例。查单个特性用 [审计总表](审计总表.md)。全量规则结果见 [静态扫描](Reports/静态扫描报告.md)，证据边界见 [审计标准](审计标准.md)。

[2.7.3 机制复审](Reports/2.7.3-机制复审.md) 保留 30 案的原结论、旧基线与本次复核依据。

## 一键回归

从项目根运行。常用命令见 [AGENTS.md §8](../AGENTS.md)。需要 Python 3.10+，其余环境见 AGENTS.md §2。检查只更新构建产物、临时文件和本地运行报告，不会写入审计快照、历史结论或正式模组。

~~~powershell
powershell -NoProfile -File .\tools\Run-Regression.ps1
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Quick
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Targeted -Probe Repairs,Performance
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Targeted -Probe TraitSave
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Quick -Strict
~~~

|模式|Release 构建|正式报告与临时生成结果对比|隔离探针|
|---|---|---|---|
|Quick|增量|跳过|跳过|
|Full（默认）|全量|比较|全部|
|Targeted|增量|跳过|仅所选项|

存档专项可选 `HistorySave`（探索与羁绊履历）、`AbilityBinding`（施法器绑定）和 `TraitSave`（五项特性），均使用游戏目录的程序集。完整回归自动执行这些检查。

心情面板专项选择 SocialPanel。独立进程使用游戏程序集和当前模组 DLL 验证社交双方、组合、同伴与关系阈值的关联，另测限定程度免疫、空首档和三栏宽度边界。实际翻译、最终补丁及交互通过隔离游戏复查。

`TraitSave` 使用临时 XML、原版 Scribe 和编译后的模组组件，检查冒险者的读档顺序与手记、触类旁通的经验与加点、影武者的残影与力场、两名嗜读者的独立记录。万象归墟分别从真身和变身状态载入新旧格式，检查容器归属、身体编号、强化、冷却与换槽。正常样本均连续保存和重载两轮。角色与尸体使用精简测试对象，地图扫描被隔离，实际变身、复活、死亡回归和界面仍需游戏验证。

星录异常样本将变身中的 `active` 置空。检查化身仍在时按编号重绑、编号冲突时保留仓库、无家园等待期间重载，以及旧档无备用编号时真身交接失败回仓、重试成功和重复调用。恢复后再存读两轮，核对真身仅保存一次、其他四个身体及强化不变、沉寂期不重置。任一断言不符均会失败。接收方使用独立容器，实际家园落点仍需进游戏验证。

各模式均检查环境、编译登记、特性登记、静态规则、索引快照和复审状态，并执行全部单元测试。探针名为 Bond、Hediff、Messages、Repairs、Performance、AbilityFx、Settings、Slots、Armor、AttackRandom、Fatal、Ideology。Armor 检查负重和近战穿透，AttackRandom 检查共同与独立判定，Fatal 检查致命规避。三者用游戏对象替身执行生产方法，不能代替游戏内补丁时序与读档验证。多项用英文逗号分隔。Ideology 需要本机游戏 Data 下的 Core 和全部官方 DLC 定义，可用 -GameDataPath 指定目录。所有模式均不启动游戏。

### 如何看结果

- 控制台末尾给出该次归档路径。打开本地文件 tools/TraitAudit/.regression/latest/summary.md，点击检查编号看日志。results.json 提供各项状态、耗时和子进程退出码。history 保留最近 10 次已完成的运行，日志含本机路径，默认不进版本库。
- 退出码 0 表示所选检查无阻断，仍需看 WARN。1 表示检查失败，2 表示环境、参数或执行异常，3 表示仅因 -Strict 把警告提升为阻断。SKIP 标明模式排除或前置失败。环境错误优先于检查失败。
- 编译警告按错误处理。静态规则 CS001、DEF001、TXT001、BND001 阻断，其余启发式线索和待复审案例提示人工复核。登记检查沿用 -Fail。外部构建、登记、测试套件及每个探针各限 180 秒。
- 快照或报告不一致时，先看 AUDIT002 和 AUDIT003 日志，再核实工作树差异。确认变化符合预期后才单独执行下方更新命令。不要为消除警告直接重置历史基线。
- 新增探针时在 tools/TraitAudit/regression_checks.py 的 PROBES 登记唯一名称和脚本，补充对应的依赖检查及验证场景。

## 单项检查与手动更新

从仓库根目录用 Python 标准库、Windows PowerShell 和项目的 .NET SDK 运行下列命令。最后一条使用本机游戏数据目录，路径见 [AGENTS.md](../AGENTS.md)。这些测试不会启动游戏。

~~~powershell
powershell -NoProfile -File .\tools\Check-TraitRegistry.ps1 -Detail -Fail
python -B -X utf8 tools/TraitAudit/Check-TraitMechanics.py --strict-registry
python -B -X utf8 tools/TraitAudit/Export-AuditReport.py
python -B -X utf8 -m unittest discover -s tools/TraitAudit/tests -v
python -B -X utf8 tools/TraitAudit/tests/probe_hediff_lifecycle.py
python -B -X utf8 tools/TraitAudit/tests/probe_bond.py
python -B -X utf8 tools/TraitAudit/tests/probe_trait_messages.py
python -B -X utf8 tools/TraitAudit/tests/probe_trait_repairs.py
python -B -X utf8 tools/TraitAudit/tests/probe_runtime_performance.py
python -B -X utf8 tools/TraitAudit/tests/probe_settings.py
python -B -X utf8 tools/TraitAudit/tests/probe_trait_slots.py
dotnet run --file tools/TraitAudit/tests/probe_ideology.cs -- "D:\SteamLibrary\steamapps\common\RimWorld\Data"
~~~

单独重建索引用 `python -B -X utf8 tools/TraitAudit/Build-TraitIndex.py`。严格扫描会重建索引并传递登记工具的退出码。先检查索引差异，再核对导出的报告。静态线索和历史案例的复审标记需要人工判断。

## 内部特性

[登记豁免表](../tools/TraitAudit/RegistryExemptions.json) 按完整 defName 供索引和登记检查共用。`QING_CSTX` 免定档和打标。六个空白项只免打标，仍检查各自的档位与禁用稀有度权重覆盖的设置。七项都必须显式设置零刷新率并保持无常规标签。其他零权重或同名前缀项照常检查。

无暇射手累计击杀 30 个非动物目标后，定向获得 QING_KB_SR，再移除 QING_WXSS。这是唯一的内部特性发放例外。保留内部定义以解析旧档和支持开发工具。常规发放、候选和转移入口用 `TraitAvailability.IsInternal` 过滤。测试会核对运行时名单和豁免表，检查当前版本的 XML 引用，并用临时样例验证错误仍能阻断严格检查。常规审计范围不代表每个条目都可自然获取。

## 源码和译文定位

索引与 Python 探针通过 [source_paths.py](../tools/TraitAudit/source_paths.py) 读取工程显式登记的 Compile 项。新增探针用 read_source 或 find_source 按文件名唯一匹配。遇到重名请收窄模式。索引另查未登记的源码，跳过 bin 和 obj。拆分文件后需核实探针截取的方法仍位于目标文件中。

英文 TraitDefs 合并共享目录和 1.7 专属目录。遇到重复键时检查报错中的两份译文。加载范围调整后同步核对 LoadFolders.xml 和测试样例。

源码迁移后先对照迁移清单和实际实现，更新受影响的 files 与 locations。即使案例需复审，证据行也须可定位。仅迁移路径时保留 baseline 和原审计结论。

## 如何维护

- [TraitIndex.json](Data/TraitIndex.json) 是可再生索引。按 defName 读取 traits。related 保存引用定义类型、位置、加载条件，code 保存字面量及扩展类型位置。
- [AuditStatus.json](Data/AuditStatus.json) 和 [Findings.json](Data/Findings.json) 是人工审阅记录。修改它们再导出。生成的案例、总表、追踪和进度页会覆盖，勿直接在其中记录结论。
- 新建案例复制同类记录，分别填写对象 keys、依赖特性 members、文件位置 locations、核对维度、实测和预期。files 记录相对仓库路径，包含人工补充的公共实现。基线为 audit.fingerprint(files)。新增或变更发现时同步 findings 编号和证据等级。
- 复审用完整文件内容检测。一个 XML 改动会标记同文件的多个案例。自动关联发现新文件也会提示。重新逐项审阅后再更新 files、行号和 baseline，导出不自动消除提示。旧报告结论只适用于原快照。规则、原版程序集和未被索引的动态依赖改变时需手动发起复审。
- 框架、组合和羁绊不计入单特性完成数。游戏验证字段须有实际存档、环境、步骤和观察结果才可置真。后续可按共享实现扩展至其余特性。每批 5 至 15 项，优先存档、战斗和死亡机制。

## 首轮回归

同一组三名成员在原实现中得到 2 或 3 个有效身份。修复后的隔离探针测试 12 种排列，并检查缺失成员、恢复成员和同分时的定义顺序优先级。[首轮结案记录](Reports/首轮结案记录.md)

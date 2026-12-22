# 青的更多特性 · 机制审计

先读 [审计进度](Reports/审计进度报告.md)，按 [问题追踪](问题追踪.md) 进入案例。查单个特性用 [审计总表](审计总表.md)。全量规则结果见 [静态扫描](Reports/静态扫描报告.md)，证据边界见 [审计标准](审计标准.md)。

## 从项目根运行

使用本机 Python 3.12 标准库和 Windows PowerShell。前两条分别重建索引并扫描、生成阅读版。第三条运行审计工具测试。第四条需要项目的 .NET SDK，在临时目录编译实际分配方法和模拟类型，不加载游戏。

~~~powershell
python -B -X utf8 tools/TraitAudit/Check-TraitMechanics.py
python -B -X utf8 tools/TraitAudit/Export-AuditReport.py
python -B -X utf8 tools/TraitAudit/tests/test_audit.py
python -B -X utf8 tools/TraitAudit/tests/probe_bond.py
~~~

只需要索引时运行 `python -B -X utf8 tools/TraitAudit/Build-TraitIndex.py`。扫描附带原登记工具默认结果。加 `--strict-registry` 会传入 `-Fail`。首轮严格检查退出 1，缺档的是 QING_CSTX，缺标签的是它与六个 QING_KB 空白项。保持原登记规则，单列这些特殊项。常规范围按名称排除空白和测试，未据此推定每个条目均可自然获取。

## 如何维护

- [TraitIndex.json](Data/TraitIndex.json) 是可再生索引。按 defName 读取 traits。related 保存引用定义类型、位置、加载条件，code 保存字面量及扩展类型位置。
- [AuditStatus.json](Data/AuditStatus.json) 和 [Findings.json](Data/Findings.json) 是人工审阅记录。修改它们再导出。生成的案例、总表、追踪和进度页会覆盖，勿直接在其中记录结论。
- 新建案例复制同类记录，分别填写对象 keys、依赖特性 members、文件位置 locations、核对维度、实测和预期。files 记录相对仓库路径，包含人工补充的公共实现。基线为 audit.fingerprint(files)。新增或变更发现时同步 findings 编号和证据等级。
- 复审用完整文件内容检测。一个 XML 改动会标记同文件的多个案例。自动关联发现新文件也会提示。重新逐项审阅后再更新 files、行号和 baseline，导出不自动消除提示。旧报告结论只适用于原快照。规则、原版程序集和未被索引的动态依赖改变时需手动发起复审。
- 框架、组合和羁绊不计入单特性完成数。游戏验证字段须有实际存档、环境、步骤和观察结果才可置真。后续可按共享实现扩展至其余特性。每批 5 至 15 项，优先存档、战斗和死亡机制。

## 首轮回归

同一组三名成员在原实现中得到 2 或 3 个有效身份。修复后的隔离探针测试 12 种排列，并检查缺失成员、恢复成员和同分时的定义顺序优先级。[首轮结案记录](Reports/首轮结案记录.md)

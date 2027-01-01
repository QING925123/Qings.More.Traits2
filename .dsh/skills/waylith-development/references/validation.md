# 验证与命令

从项目根运行。PowerShell 入口与退出码见 AGENTS.md §8。Quick 包含编译、审计和单元测试，包含资源契约，不执行运行探针。Full 包含全部探针及审计报告比对。两者都不启动游戏。

~~~powershell
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Quick -Strict
python -B -X utf8 tools/TraitAudit/waylith.py --resources
python -B -X utf8 tools/TraitAudit/waylith.py --profile effects shader --plan
python -B -X utf8 tools/TraitAudit/waylith.py --profile effects shader
powershell -NoProfile -File .\tools\Run-Regression.ps1 -Mode Full -Strict
~~~

按实际改动选择一项或多项，脚本合并去重，调用 Targeted 严格模式并返回原退出码。--plan 只打印命令。指定其他游戏数据目录用 --data 指向 Data。默认路径由原脚本提供。

| 参数 | 检查重点 | 必要的补测 |
|---|---|---|
| effects | AbilityFx 的热态分配、四档预算、模板、归属和释放，Waylith 与 Performance | 实际提交、网格上传、离屏、切图 |
| ability | AbilityBinding、AbilityFx、Waylith | 取消、装备与姿态遮挡、音画同步 |
| shader | Waylith、AbilityFx、Settings | [隔离实验](../examples/shield.md)，正常与故障均须检查 |
| interface | Waylith、Results、Settings | 缩放、换语言、交互冲突、首次排版 |
| radius | Waylith、Hediff、Conditions、Performance | 实际任务调度、密集地图、顺序与总耗时 |

[Waylith 探针](../../../../tools/TraitAudit/tests/probe_waylith.cs) 比对四个引擎程序集、检查护盾投影分级和普通网格边界，调用可见块查找与距离内核。反射定位失败先核对重命名及编译产物。它不检查 Harmony 版本、字体测量、显卡输出和 Waylith 调度器。查 [离线工具](../../../../tools/TraitAudit/waylith.py) 和 [反例测试](../../../../tools/TraitAudit/tests/test_waylith.py)。

结果查 tools/TraitAudit/.regression/history 下该轮目录。并行工作时保留独立路径。检查失败时先核对环境、基线和最近改动，禁止自动刷新快照消除警告。

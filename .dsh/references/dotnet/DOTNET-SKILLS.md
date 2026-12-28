# 外部 .NET Agent Skills

- 上游：https://github.com/dotnet/skills
- 固定快照：33c0c744b09ba5c8c0f73b0ec12cbedbc8806412
- 许可证：MIT，见 DOTNET-SKILLS-LICENSE.txt。
- 2026-12-22 导入：六套技能及全部随附引用文件。文件原样保留，使用 Git blob SHA 校验，不执行上游命令或修改上游技能。

| 技能 | 上游插件 |
|---|---|
| analyzing-dotnet-performance | dotnet-diag |
| microbenchmarking | dotnet-diag |
| binlog-generation | dotnet-msbuild |
| binlog-failure-analysis | dotnet-msbuild |
| dotnet-testability | dotnet-test |
| test-evidence | dotnet-test |

## 使用边界

- AGENTS.md 与本项目专属 Skill 优先。
- WaylithCLR 的诊断接口与标准 CoreCLR 不保证等价，诊断工具先验实际可用性。
- 性能微基准仅验证可隔离计算；游戏内行为用真实场景、存档、日志证据验证。
- 不改变 Nullable、项目引用、Harmony 装配或 1.6 冻结策略。
- 依赖安装、外部写入和运行时测试按项目审批流程进行。

更新时固定新上游提交，比较变更并保留许可证，不静默覆盖。
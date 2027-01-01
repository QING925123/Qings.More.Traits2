---
name: build-and-review
description: 交付前按改动选择静态检查、编译、回归与更新公告。处理 MSBuild 故障、部署授权、镜像和加载验证。
---

# 构建与交付

引擎相关交付按 [专项验证](../waylith-development/references/validation.md) 检查改动，使用 [验证记录](../waylith-development/templates/evidence.md) 区分静态、离线和游戏证据。

1. 收尾读 [交付清单](references/review.md)，按实际差异选检查项。规则文档检查入口、链接和命令。XML 核对结构、引用与编码。C#、工程和编译引用变更执行构建。
2. 普通编译错误先看第一条有效诊断、工程编译项与引用。遇到难以定位的 MSBuild 目标或属性问题时，按需查 [采集构建日志](../../references/dotnet/binlog-generation/SKILL.md) 与 [分析失败](../../references/dotnet/binlog-failure-analysis/SKILL.md)。已有日志可直接分析，注意日志中的本机路径和环境信息。
3. 仅在明确要求部署或游戏验证时读 [部署说明](references/deploy.md)。先核对目标目录、DLL 来源及镜像影响，再检查游戏实际加载结果。
4. 交付说明变更、验证结果和遗留风险。版本公告按 AGENTS.md §9 和交付清单处理，内部规则维护无需询问公告。撰写工坊公告时可查 [Steam 文本格式](references/Steam文本格式.md)。

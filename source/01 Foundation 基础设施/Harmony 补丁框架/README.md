# 补丁发现与装配

[返回架构地图](../../ARCHITECTURE.md)

**排查场景**　原版方法没进补丁，或同一目标重复执行。

## 阅读顺序

| 文件 | 从哪里查 |
|---|---|
| [PatchRegistry_补丁注册中心.cs](PatchRegistry_补丁注册中心.cs) | 先看 DiscoverAndRegisterModules 如何筛选 IPatchModule，再看 RegisterModule 调用模块的 Patch。模块按名称排序，实际执行条件还要读模块实现。 |
| [PatchManager_Trait_特性管理.cs](../../00%20Bootstrap%20启动入口/PatchModules%20补丁模块装配/PatchManager_Trait_特性管理.cs) | 用特性管理模块作例子，从 GainTrait_Post 和 RemoveTrait_Post 反查注册目标、前置状态和 NotifyChange。 |
| [PatchAssembler_补丁装配器.cs](PatchAssembler_补丁装配器.cs) | 类级补丁走 Assemble。查 GetRecords 和 BuildDetailReport 区分装配失败、跳过与成功。 |
| [PatchOwnershipAuditor_补丁归属审计器.cs](PatchOwnershipAuditor_补丁归属审计器.cs) | 查补丁类型的归属，再结合注册中心的 GetPatchOwnershipReport 看实际拥有者。 |

## 状态归属

装配记录属于本次进程。XML 中的特性能加载，不能证明补丁已装配。

## 修改与回归

新增钩子前全局查目标方法、动态目标和模块手工注册。分别验证模块启用和禁用，避免同一补丁同时走两条路径。

**关联导航**　[语义事件与特性增减](../Events%20事件总线/README.md) · [特性健康状态运行时](../../03%20Traits%20特性核心/Runtime%20运行时状态/README.md)

---
name: harmony-patch
description: 在「青的更多特性2」里写 Harmony 补丁的标准流程（RimWorld 1.7 / net10.0）：放哪个目录、必须登记进 csproj、Harmony 引用从哪来、三种补丁（Prefix/Postfix/Transpiler）怎么选、1.7 相对 1.6 的环境变化、以及改原版方法前必须先做的调用面体检。当任务涉及「修改原版行为」「给 Verse/RimWorld 类打补丁」「__instance/__result 怎么用」「补丁没生效」时使用。
---

# 写 Harmony 补丁

## 0. 环境前提（1.7 与 1.6 最大的差别）

- 游戏已升到 **1.7（WaylithCLR / .NET 10）**，原版程序集 `Assembly-CSharp.dll` 是 **net10.0**，工程也是 net10.0 + C# 12。1.6 是 net472 + Mono，**1.6 的 API 记忆不能直接套 1.7**。
- **Harmony 不再随游戏分发**。本项目通过 `About.xml` 的 `modDependencies` 依赖 `brrainz.harmony`，编译期引用来自 `参考文档\gamedll_1.7\0Harmony.dll`（不是老的 `gamedll\`）。
- UnityEngine 在 1.7 被并进 `UnityStubs.dll`；`Assembly-CSharp-firstpass.dll` 已不存在。这些都由 csproj 的 5 个 `<Reference>` 处理好了，写代码时不用管。

## 1. 落点与登记

- 代码放 `source\` 的对应层：改特性逻辑 → `source\3 TraitSystem\`；通用原版行为 → 按现有分层放，或与目标 Def 类同层。
- **新增 `.cs` 必须同时写进 `source\QING_Traits.csproj`**——工程开了 `EnableDefaultCompileItems=false`，不登记就是没编译，且**不报错**。（这是本项目最容易踩的静默失败。）
- 补丁类照现有文件的命名与注册习惯：找现有的 `[HarmonyPatch]` 类，跟它们保持一致的静态构造/`PatchAll` 入口风格，不要另起一套。

## 2. 先做调用面体检（改原版方法的强制前置）

**动手前**用 DecompilerServer 查清楚你打算改的方法被谁调用、有没有被 override：

1. `load_assembly` 指向 `C:\Users\22594\Documents\trae_projects\青的更多特性【More Traits】\参考文档\gamedll_1.7\Assembly-CSharp.dll`（自带 `contextAlias`，例如 `qing17`，`makeCurrent: true`）。服务启动时**不含任何上下文**，必须每次先加载。
2. `resolve_member_id` / `search_symbols` 定位目标方法。
3. `find_callers`、`find_overrides`、`find_usages` 看波及面。
4. 把结论写进方案：**改哪个方法、调用点有多少、会不会影响其他模组**。

原因：改到被高频调用的原版方法（`Pawn.Tick`、`Thing.SpawnSetup` 一类）比改自己的代码危险一个数量级，而且 1.6 时代的符号/签名可能已经变了。**不要凭记忆写 API**——1.7 的权威源是 DecompilerServer 反编译的 `Assembly-CSharp`。

## 3. 三种补丁怎么选

| 类型 | 用途 | 常用参数 |
|---|---|---|
| Prefix | 改参数 / 拦截不执行原方法 | `__instance`、`ref` 参数、返回 `false` 跳过原方法 |
| Postfix | 在原方法之后补动作 / 改结果 | `__result`、`__instance` |
| Transpiler | 改 IL（只有在前后缀都做不到时才用） | 需要 `CodeInstruction` 序列操作，维护成本高 |

原则：**Postfix 优先**，其次 Prefix；Transpiler 是最后手段，写之前先想清楚能不能用 Def / `DefModExtension` / 游戏自带的扩展点解决——能改数据就不要改代码。

## 4. 自检清单

- 新 `.cs` 已写进 csproj（`grep` 文件名确认）。
- 没用 `pwsh`；构建验证见 `preflight-check`。
- 补丁目标方法**已在本机 1.7 程序集里核实存在**，且签名一致（重点核对 `ref` / 返回值 / 参数个数）。
- 引用了 Royalty/Ideology/Anomaly/Odyssey 的类型？→ 必须运行时判断 DLC 是否加载（Biotech 之外都不是硬依赖），不要让它成为加载条件。
- 影响原版行为的改动，要在方案里向主人说明"会波及哪些存档行为"。
- 连续两次验证失败就停下来报告，不要继续换参数试。

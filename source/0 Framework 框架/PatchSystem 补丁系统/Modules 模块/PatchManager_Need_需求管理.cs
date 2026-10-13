using HarmonyLib;
using RimWorld;
using System;
using System.Reflection;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits.PatchSystem.Need
{
    /// <summary>
    /// 需求支持模块（NeedSupport）—— 本 mod 全部「用特性挂载需求」能力的唯一入口。
    ///
    /// 【需求支持链路总览】（2026-10-13 由 Need + Compatibility 两模块归并而来）
    ///
    ///   ① 声明端：原版 TraitDegreeData.enablesNeeds / disablesNeeds（纯 XML，无需代码）
    ///      · MoreTraits\1.6\Defs\TraitDefs\Biotech\R.xml            → QING_SS   嗜杀      → KillThirst
    ///      · MoreTraits\1.6\Defs\TraitDefs\Biotech\UR.xml           → QING_WJYS 万机一枢  → MechEnergy
    ///      · MoreTraits\1.6\Defs\TraitDefs\Other\Qing_Traits_Other.xml → QING_CSTX（测试）→ MechEnergy
    ///
    ///   ② 放行端：补丁一 Pawn_NeedsTracker_ShouldHaveNeed_Patch
    ///      原版对部分需求做了硬编码门控（例如 MechEnergy 带 playerMechsOnly = true，
    ///      要求目标必须是"玩家派系的机械体且存在机械师"），使"用特性给人类挂载该需求"的路径被提前
    ///      拦死，需求条永远不会出现。本补丁只在**特性明确声明启用该需求**时放行，
    ///      不改变任何原生种族 / 原生机械体的原有判定结果。
    ///
    ///   ③ 初始化端：补丁五 Pawn_NeedsTracker_AddNeed_Patch
    ///      原版「需求实例被创建」的唯一路径，由特性挂载的需求会被直接填满
    ///      （KillThirst 的 baseLevel = 0，不填满则刚获得特性就吃最严重的心情惩罚）。
    ///
    ///   ④ 同步端：TraitNeedSync_特性需求同步 + 补丁六 / 补丁七
    ///      角色编辑器（Character Editor）增删特性时直接读写 allTraits，绕过原版
    ///      TraitSet.GainTrait / RemoveTrait，漏做 RecacheTraits() 与
    ///      AddOrRemoveNeedsAsAppropriate()，导致需求不立刻出现、要读档才自愈。
    ///      补丁六精准挂角色编辑器，补丁七挂原版 RecacheTraits 作为通用兜底。
    ///
    ///   ⑤ 充能端（MechEnergy 专属）：补丁二 / 补丁三 / 补丁四
    ///      充电站物种放行、非机械体自充电阈值、非机械体进入充电状态；
    ///      阈值见 PatchManager_Need_需求管理.AutoRechargeThresholdPercent。
    ///
    /// 【2026-10-13 严重缺陷修复记录（务必不要改回去）】
    ///     上一版把「先调 TraitSet.RecacheTraits()、再调 AddOrRemoveNeedsAsAppropriate()」的
    ///     同步方法同时挂在原版 RecacheTraits 的后置补丁上，形成无限递归：
    ///         RecacheTraits → Postfix → Sync → RecacheTraits → Postfix → Sync → …… 直至栈溢出
    ///     StackOverflowException 在 Mono 里无法被 catch，进程被直接杀死，
    ///     因此 PlayLog 里看不到任何异常堆栈 —— 表现为「用角色编辑器加特性时游戏直接闪退」。
    ///
    ///     现在的三重防护（缺一不可）：
    ///       1. Sync 的 rebuildNeedCache 参数分流：
    ///          补丁六（角色编辑器）传 true —— 它确实没调过 RecacheTraits；
    ///          补丁七（RecacheTraits 后置）必须传 false —— 缓存刚由原方法重建，
    ///          再调一次就是递归的根源。这一条是修复的核心。
    ///       2. Sync 内置 [ThreadStatic] 重入守卫 syncing，任何形式的递归都被静默挡回。
    ///       3. 所有补丁体统一 try/catch，异常只记日志、绝不抛回游戏主流程。
    ///          —— 补丁永远不应该把游戏搞崩，这是本模块的底线。
    /// </summary>
    public class PatchManager_Need_需求管理 : IPatchModule
    {
        /// <summary>模块名（PatchRegistry 按此名做序数排序，决定装配顺序）</summary>
        public string ModuleName => "NeedSupport";

        /// <summary>
        /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
        /// </summary>
        public string ModuleDescription => GetType().Name;

        /// <summary>
        /// 非机械体的自充电启动阈值（占 MaxLevel 的比例）。
        /// 原版机械体由机械师控制组的充能区间决定该阈值；
        /// 非机械体没有控制组，原版会退化为 MaxLevel（即"电量不满就想去充电"），
        /// 会导致挂载能量需求的角色频繁抛下工作跑充电站，故统一按此比例启动自充电。
        /// </summary>
        public const float AutoRechargeThresholdPercent = 0.3f;

        /// <summary>角色编辑器负责特性增删的工具类全名（仅用于反射定位，未安装时静默跳过）</summary>
        public const string CharacterEditorTraitToolTypeName = "CharacterEditor.TraitTool";

        /// <summary>
        /// 原版私有方法 TraitSet.RecacheTraits 的反射句柄。
        /// 作为跨补丁共享缓存：Patch() 解析一次，TraitNeedSync_特性需求同步 直接复用，
        /// 避免每次同步都重新反射（热重载或解析失败时 Sync 内部还有一次兜底重试）。
        /// </summary>
        internal static MethodInfo RecacheTraitsMethod;

        /// <summary>
        /// 应用补丁
        /// </summary>
        /// <param name="harmony">Harmony实例</param>
        public void Patch(Harmony harmony)
        {
            // ===== 补丁一：需求放行 =====
            // 目标方法是私有方法，无法用 nameof，只能通过字符串名称获取
            var shouldHaveNeed = AccessTools.Method(typeof(Pawn_NeedsTracker), "ShouldHaveNeed");
            if (shouldHaveNeed == null)
            {
                LogUtil.Error("[QING Patch:NeedSupport] 未找到 Pawn_NeedsTracker.ShouldHaveNeed，需求放行补丁未生效");
            }
            else
            {
                harmony.Patch(
                    shouldHaveNeed,
                    postfix: new HarmonyMethod(
                        typeof(Pawn_NeedsTracker_ShouldHaveNeed_Patch),
                        nameof(Pawn_NeedsTracker_ShouldHaveNeed_Patch.Postfix))
                );
            }

            // ===== 补丁二：充电站物种放行 =====
            // 该类中共有两个 IsCompatibleWithCharger 重载，必须显式指定参数类型取静态那个：
            //   IsCompatibleWithCharger(ThingDef chargerDef, ThingDef mechRace)
            // 另一个重载 (ThingDef, PawnKindDef) 内部会转调此方法，因此打在这里可覆盖全部调用路径。
            var isCompatibleWithCharger = AccessTools.Method(
                typeof(Building_MechCharger),
                "IsCompatibleWithCharger",
                new[] { typeof(ThingDef), typeof(ThingDef) });

            if (isCompatibleWithCharger == null)
            {
                LogUtil.Error("[QING Patch:NeedSupport] 未找到 Building_MechCharger.IsCompatibleWithCharger(ThingDef, ThingDef)，充电站兼容补丁未生效");
            }
            else
            {
                harmony.Patch(
                    isCompatibleWithCharger,
                    postfix: new HarmonyMethod(
                        typeof(Building_MechCharger_IsCompatibleWithCharger_Patch),
                        nameof(Building_MechCharger_IsCompatibleWithCharger_Patch.Postfix))
                );
            }

            // ===== 补丁三：非机械体自充电阈值 =====
            var getMinAutorechargeThreshold = AccessTools.Method(
                typeof(JobGiver_GetEnergy),
                "GetMinAutorechargeThreshold",
                new[] { typeof(Pawn) });

            if (getMinAutorechargeThreshold == null)
            {
                LogUtil.Error("[QING Patch:NeedSupport] 未找到 JobGiver_GetEnergy.GetMinAutorechargeThreshold(Pawn)，自充电阈值补丁未生效");
            }
            else
            {
                harmony.Patch(
                    getMinAutorechargeThreshold,
                    postfix: new HarmonyMethod(
                        typeof(JobGiver_GetEnergy_GetMinAutorechargeThreshold_Patch),
                        nameof(JobGiver_GetEnergy_GetMinAutorechargeThreshold_Patch.Postfix))
                );
            }

            // ===== 补丁四：充电站对非机械体放行"进入充电状态" =====
            // 原版 StartCharging 内部对 !mech.IsColonyMech 直接 EndCurrentJob(Incompletable)，
            // 而 Pawn.IsColonyMech 要求 RaceProps.IsMechanoid，人类恒为 false，
            // 导致"到站即被踢出作业 → think tree 立刻重新派发"的同一 tick 死循环。
            var startCharging = AccessTools.Method(
                typeof(Building_MechCharger),
                nameof(Building_MechCharger.StartCharging),
                new[] { typeof(Pawn) });

            if (startCharging == null)
            {
                LogUtil.Error("[QING Patch:NeedSupport] 未找到 Building_MechCharger.StartCharging(Pawn)，非机械体充电接管补丁未生效");
            }
            else
            {
                harmony.Patch(
                    startCharging,
                    prefix: new HarmonyMethod(
                        typeof(Building_MechCharger_StartCharging_Patch),
                        nameof(Building_MechCharger_StartCharging_Patch.Prefix))
                );
            }

            // ===== 补丁五：特性挂载需求的初始值 =====
            // 目标方法同样是私有方法，只能用字符串名称获取。
            // 之所以必须打在这里：原版「需求实例被创建」的唯一路径就是 Pawn_NeedsTracker.AddNeed(NeedDef)，
            // 它被 AddOrRemoveNeedsAsAppropriate() 内部调用；而 AddOrRemoveNeedsAsAppropriate 自身
            // 在原版有 17 处调用点（Hediff 增删、基因变化、TraitSet.GainTrait/RemoveTrait 等），
            // 若直接挂它，需求的当前值会被反复重置，需求条将永远掉不下去。
            var addNeed = AccessTools.Method(
                typeof(Pawn_NeedsTracker),
                "AddNeed",
                new[] { typeof(NeedDef) });

            if (addNeed == null)
            {
                LogUtil.Error("[QING Patch:NeedSupport] 未找到 Pawn_NeedsTracker.AddNeed(NeedDef)，需求初始值补丁未生效");
            }
            else
            {
                harmony.Patch(
                    addNeed,
                    postfix: new HarmonyMethod(
                        typeof(Pawn_NeedsTracker_AddNeed_Patch),
                        nameof(Pawn_NeedsTracker_AddNeed_Patch.Postfix))
                );
            }

            // ===== 补丁六：角色编辑器精准兼容（第三方绕过原版 API 的副作用缺口） =====
            Type traitToolType = AccessTools.TypeByName(CharacterEditorTraitToolTypeName);
            if (traitToolType != null)
            {
                // 签名：internal static void AddTrait(this Pawn pawn, TraitDef traitDef,
                //        TraitDegreeData degreeData, bool random = false,
                //        bool doChangeSkillValue = false, Trait oldTraitToReplace = null)
                // 已确认该类中 AddTrait / RemoveTrait 各只有一个定义，不存在重载歧义。
                MethodInfo addTraitMethod = AccessTools.Method(traitToolType, "AddTrait");
                if (addTraitMethod != null)
                {
                    harmony.Patch(
                        addTraitMethod,
                        postfix: new HarmonyMethod(
                            typeof(CharacterEditor_TraitTool_Patch),
                            nameof(CharacterEditor_TraitTool_Patch.AddTrait_Postfix)));
                }
                else
                {
                    LogUtil.Error("[QING Patch:NeedSupport] 未找到 CharacterEditor.TraitTool.AddTrait，角色编辑器兼容补丁（添加）未生效");
                }

                // 签名：internal static void RemoveTrait(this Pawn pawn, Trait t)
                MethodInfo removeTraitMethod = AccessTools.Method(traitToolType, "RemoveTrait");
                if (removeTraitMethod != null)
                {
                    harmony.Patch(
                        removeTraitMethod,
                        postfix: new HarmonyMethod(
                            typeof(CharacterEditor_TraitTool_Patch),
                            nameof(CharacterEditor_TraitTool_Patch.RemoveTrait_Postfix)));
                }
                else
                {
                    LogUtil.Error("[QING Patch:NeedSupport] 未找到 CharacterEditor.TraitTool.RemoveTrait，角色编辑器兼容补丁（移除）未生效");
                }

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogUtil.Message("[QING Patch:NeedSupport] 已挂载角色编辑器特性增删兼容补丁");
                }
            }
            else if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                // 未安装角色编辑器属于正常情况，不打印错误
                LogUtil.Message("[QING Patch:NeedSupport] 未检测到角色编辑器，跳过精准兼容补丁");
            }

            // ===== 补丁七：TraitSet.RecacheTraits 通用兜底 =====
            // 覆盖范围：任何「调了 RecacheTraits 却没刷新需求列表」的第三方 mod；
            // 原版自身走 GainTrait 时本来也会刷新需求，这里重复一次属于无害的幂等操作。
            RecacheTraitsMethod = AccessTools.Method(typeof(TraitSet), "RecacheTraits", Type.EmptyTypes);
            if (RecacheTraitsMethod != null)
            {
                harmony.Patch(
                    RecacheTraitsMethod,
                    postfix: new HarmonyMethod(
                        typeof(TraitSet_RecacheTraits_Patch),
                        nameof(TraitSet_RecacheTraits_Patch.Postfix)));
            }
            else
            {
                LogUtil.Error("[QING Patch:NeedSupport] 未找到 TraitSet.RecacheTraits()，需求刷新兜底补丁未生效");
            }
        }

        /// <summary>
        /// 移除补丁
        /// </summary>
        /// <param name="harmony">Harmony实例</param>
        public void Unpatch(Harmony harmony)
        {
            var shouldHaveNeed = AccessTools.Method(typeof(Pawn_NeedsTracker), "ShouldHaveNeed");
            if (shouldHaveNeed != null)
            {
                harmony.Unpatch(shouldHaveNeed, HarmonyPatchType.Postfix, harmony.Id);
            }

            var isCompatibleWithCharger = AccessTools.Method(
                typeof(Building_MechCharger),
                "IsCompatibleWithCharger",
                new[] { typeof(ThingDef), typeof(ThingDef) });

            if (isCompatibleWithCharger != null)
            {
                harmony.Unpatch(isCompatibleWithCharger, HarmonyPatchType.Postfix, harmony.Id);
            }

            var getMinAutorechargeThreshold = AccessTools.Method(
                typeof(JobGiver_GetEnergy),
                "GetMinAutorechargeThreshold",
                new[] { typeof(Pawn) });

            if (getMinAutorechargeThreshold != null)
            {
                harmony.Unpatch(getMinAutorechargeThreshold, HarmonyPatchType.Postfix, harmony.Id);
            }

            var startCharging = AccessTools.Method(
                typeof(Building_MechCharger),
                nameof(Building_MechCharger.StartCharging),
                new[] { typeof(Pawn) });

            if (startCharging != null)
            {
                harmony.Unpatch(startCharging, HarmonyPatchType.Prefix, harmony.Id);
            }

            var addNeed = AccessTools.Method(
                typeof(Pawn_NeedsTracker),
                "AddNeed",
                new[] { typeof(NeedDef) });

            if (addNeed != null)
            {
                harmony.Unpatch(addNeed, HarmonyPatchType.Postfix, harmony.Id);
            }

            // 与 Patch 对称卸载补丁六；角色编辑器未安装时对应方法为 null，跳过即可
            Type traitToolType = AccessTools.TypeByName(CharacterEditorTraitToolTypeName);
            if (traitToolType != null)
            {
                MethodInfo addTraitMethod = AccessTools.Method(traitToolType, "AddTrait");
                if (addTraitMethod != null)
                {
                    harmony.Unpatch(addTraitMethod, HarmonyPatchType.Postfix, harmony.Id);
                }

                MethodInfo removeTraitMethod = AccessTools.Method(traitToolType, "RemoveTrait");
                if (removeTraitMethod != null)
                {
                    harmony.Unpatch(removeTraitMethod, HarmonyPatchType.Postfix, harmony.Id);
                }
            }

            // 与 Patch 对称卸载补丁七
            if (RecacheTraitsMethod != null)
            {
                harmony.Unpatch(RecacheTraitsMethod, HarmonyPatchType.Postfix, harmony.Id);
            }
        }
    }

    /// <summary>
    /// Pawn_NeedsTracker.ShouldHaveNeed 的后置补丁
    ///
    /// 作用：当原版判定"该 Pawn 不该拥有此需求"时，
    ///       若该 Pawn 的特性集合明确启用了此需求，则强制放行。
    ///
    /// 放行之后，需求的增删依旧由原版 AddOrRemoveNeedsAsAppropriate() 统一管理，
    /// 需求本体的运行逻辑（数值流失 / 归零惩罚 / 回充）也完全沿用原版实现，
    /// 本补丁不参与任何需求数值运算。
    /// </summary>
    public static class Pawn_NeedsTracker_ShouldHaveNeed_Patch
    {
        /// <param name="nd">当前正在判定的需求定义</param>
        /// <param name="___pawn">Pawn_NeedsTracker 的私有字段 pawn（Harmony 私有字段注入）</param>
        /// <param name="__result">原版方法的判定结果</param>
        public static void Postfix(NeedDef nd, Pawn ___pawn, ref bool __result)
        {
            // 原版已判定"应该有"，或关键对象缺失 → 不干预
            if (__result || nd == null || ___pawn == null)
            {
                return;
            }

            // 取特性集合；没有 story 组件的种族（如动物、大部分机械体）直接跳过
            var traits = ___pawn.story?.traits;
            if (traits == null)
            {
                return;
            }

            // 特性明确禁用该需求 → 尊重原版判定结果
            if (traits.DisablesNeed(nd))
            {
                return;
            }

            // 特性明确启用该需求 → 放行
            // 注：EnablesNeed 的数据来源是原版 TraitDegreeData.enablesNeeds，
            //     即"原版方式挂载需求"的声明入口。
            if (!traits.EnablesNeed(nd))
            {
                return;
            }

            __result = true;

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING Patch:NeedSupport] 放行需求 {nd.defName} → {___pawn.LabelShortCap}（特性启用）");
            }
        }
    }

    /// <summary>
    /// Building_MechCharger.IsCompatibleWithCharger(ThingDef, ThingDef) 的后置补丁
    ///
    /// 作用：原版只允许"机械体 + 带 OverseerSubject + 有 mechWeightClass"的种族使用充电站，
    ///       非机械体一律返回 false，导致人类等种族选择"带到充电站"时提示没有可用充电站。
    ///       本补丁在充电站 ThingDef 显式声明了 ModExtension_QING_MechCharger 时放行非机械体种族。
    ///
    /// 边界：
    ///   ① 只做 false → true 的单向翻转，原版已放行的结果不受影响；
    ///   ② 机械体直接跳过，完全不干预原版机械体的充电站匹配逻辑；
    ///   ③ 仅解除"物种白名单"判定，供电（PowerNet）、废料已满（IsFullOfWaste）、
    ///      已被占用等判定仍由原版 CanPawnChargeCurrently / Tick 负责。
    /// </summary>
    public static class Building_MechCharger_IsCompatibleWithCharger_Patch
    {
        /// <param name="chargerDef">充电站的 ThingDef（原版方法的第一个参数）</param>
        /// <param name="mechRace">待判定种族的 ThingDef（即 pawn.def）</param>
        /// <param name="__result">原版方法的判定结果</param>
        public static void Postfix(ThingDef chargerDef, ThingDef mechRace, ref bool __result)
        {
            // 原版已判定合格，或关键对象缺失 → 不干预
            if (__result || chargerDef == null || mechRace?.race == null)
            {
                return;
            }

            // 机械体走原版逻辑，绝不干预
            if (mechRace.race.IsMechanoid)
            {
                return;
            }

            // 读取充电站上声明的兼容扩展；未声明的充电站保持原版行为
            var ext = chargerDef.GetModExtension<ModExtension_QING_MechCharger>();
            if (ext == null || !ext.AllowsRace(mechRace))
            {
                return;
            }

            __result = true;

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING Patch:NeedSupport] 充电站 {chargerDef.defName} 对非机械体种族 {mechRace.defName} 放行");
            }
        }
    }

    /// <summary>
    /// JobGiver_GetEnergy.GetMinAutorechargeThreshold(Pawn) 的后置补丁
    ///
    /// 原版实现：
    ///   int num = pawn.RaceProps.maxMechEnergy;
    ///   var group = pawn.GetMechControlGroup();
    ///   if (group 存在且工作模式未忽略充能区间) num = RoundToInt(num * group.mechRechargeThresholds.min);
    ///   return num;
    ///
    /// 即：机械体由机械师控制组的充能区间决定"掉到多少才去充电"；
    ///     没有控制组的角色（例如挂载了能量需求的非机械体）会退化成 MaxLevel，
    ///     导致电量只要不是满值就想抛下工作去充电站，严重影响正常工作。
    ///
    /// 本补丁在「非机械体 且 无机械师控制组」时，改用固定比例阈值（默认 30%）。
    /// 原版机械体一律不受影响。
    /// </summary>
    public static class JobGiver_GetEnergy_GetMinAutorechargeThreshold_Patch
    {
        /// <param name="pawn">正在判定自充电阈值的角色</param>
        /// <param name="__result">原版计算出的阈值</param>
        public static void Postfix(Pawn pawn, ref int __result)
        {
            if (pawn?.RaceProps == null)
            {
                return;
            }

            // 机械体走原版逻辑，绝不干预
            if (pawn.RaceProps.IsMechanoid)
            {
                return;
            }

            // 有机械师控制组的角色同样交给原版处理
            if (pawn.GetMechControlGroup() != null)
            {
                return;
            }

            // 非机械体且无控制组：按固定比例启动自充电（至少 1，避免阈值为 0 时永远不充电）
            __result = Mathf.Max(1, Mathf.RoundToInt(pawn.RaceProps.maxMechEnergy * PatchManager_Need_需求管理.AutoRechargeThresholdPercent));
        }
    }

    /// <summary>
    /// Building_MechCharger.StartCharging(Pawn) 的前置补丁
    ///
    /// 原版实现（生物科技 DLC）：
    ///   if (ModLister.CheckBiotech("Mech charging"))
    ///   {
    ///       if (currentlyChargingMech != null) { Log.Error(...); return; }
    ///       if (!mech.IsColonyMech)
    ///       {
    ///           mech.jobs.EndCurrentJob(JobCondition.Incompletable);  // ← 非机械体必走这里
    ///           return;
    ///       }
    ///       currentlyChargingMech = mech;
    ///       mech.needs.energy.currentCharger = this;
    ///       wireExtensionTicks = 0;
    ///       SoundDefOf.MechChargerStart.PlayOneShot(this);
    ///   }
    ///
    /// 问题：Pawn.IsColonyMech 内部要求 RaceProps.IsMechanoid，人类恒为 false。
    ///       于是人类刚站上充电桩就被 EndCurrentJob 踢出作业，think tree 随即重新派发
    ///       MechCharge；此时人已在充电格上，Goto 瞬间完成，再次进入 StartCharging……
    ///       同一 tick 内死循环，最终由 Pawn_JobTracker 的"一 tick 最多启动 10 个作业"
    ///       保护兜底并报 "started 10 jobs in one tick"。
    ///
    /// 处理：仅对「声明放行该种族的充电站 + 非机械体 + 确有能量需求」接管，
    ///       手工复刻原版成功分支的全部副作用，跳过 !IsColonyMech 的强制结束作业分支。
    ///       机械体、未声明放行的充电站、无能量需求者一律返回 true，交回原版处理。
    /// </summary>
    public static class Building_MechCharger_StartCharging_Patch
    {
        /// <param name="__instance">被调用的充电站实例</param>
        /// <param name="mech">准备开始充电的角色</param>
        /// <param name="___currentlyChargingMech">原版私有字段：当前正在充电的角色</param>
        /// <param name="___wireExtensionTicks">原版私有字段：电缆伸出动画计时</param>
        public static bool Prefix(Building_MechCharger __instance, Pawn mech,
            ref Pawn ___currentlyChargingMech, ref int ___wireExtensionTicks)
        {
            // 机械体 → 完全交给原版逻辑，绝不干预
            if (mech?.RaceProps == null || mech.RaceProps.IsMechanoid)
            {
                return true;
            }

            // 未启用生物科技 DLC → 交回原版（原版自身会记录 DLC 缺失）
            if (!ModsConfig.BiotechActive)
            {
                return true;
            }

            // 该充电站必须显式声明放行该种族，否则保持原版行为
            var ext = __instance?.def?.GetModExtension<ModExtension_QING_MechCharger>();
            if (ext == null || !ext.AllowsRace(mech.def))
            {
                return true;
            }

            // 该 Pawn 必须真的拥有能量需求，否则交回原版
            if (mech.needs?.energy == null)
            {
                return true;
            }

            // ── 以下复刻原版 StartCharging 的成功分支 ──
            // 与原版的唯一差别：去掉了 !mech.IsColonyMech → EndCurrentJob 的强制结束作业分支
            if (___currentlyChargingMech != null)
            {
                Log.Error("Tried charging on already charging mech charger!");
                return false;
            }

            ___currentlyChargingMech = mech;
            mech.needs.energy.currentCharger = __instance;
            ___wireExtensionTicks = 0;
            SoundDefOf.MechChargerStart.PlayOneShot(__instance);

            // 跳过原版方法体
            return false;
        }
    }

    /// <summary>
    /// Pawn_NeedsTracker.AddNeed(NeedDef) 的后置补丁
    ///
    /// 作用：当某个需求是「由特性启用」而被挂载上来时，把它的当前值直接填满。
    ///
    /// 背景：
    ///   原版 AddNeed 创建完 Need 实例后只调用 SetInitialLevel()，
    ///   而 SetInitialLevel() 取的是 NeedDef.baseLevel（默认 0.5f）。
    ///   对「杀戮欲」（KillThirst）而言 baseLevel = 0，
    ///   角色刚获得特性就会立刻处于"需求归零"的最严重心情惩罚状态，体验很差。
    ///
    /// 边界（三重防御，确保不误伤原版与其他模组的需求）：
    ///   ① 只处理带 onlyIfCausedByGene / onlyIfCausedByHediff 门控的需求，
    ///      Food / Rest / Joy / MechEnergy 等常规需求一律不碰；
    ///   ② 必须有特性明确启用该需求（Traits.EnablesNeed），否则不碰；
    ///   ③ 若基因或 Hediff 已经提供了该需求，说明原版流程会给出正确初始值，不碰。
    /// </summary>
    public static class Pawn_NeedsTracker_AddNeed_Patch
    {
        /// <param name="nd">刚刚被创建出需求实例的需求定义</param>
        /// <param name="___pawn">Pawn_NeedsTracker 的私有字段 pawn（Harmony 私有字段注入）</param>
        public static void Postfix(NeedDef nd, Pawn ___pawn)
        {
            // 关键对象缺失 → 不干预
            if (nd == null || ___pawn?.needs == null)
            {
                return;
            }

            // 边界①：只处理"默认不给、必须由基因 / Hediff 提供"的需求
            if (!nd.onlyIfCausedByGene && !nd.onlyIfCausedByHediff)
            {
                return;
            }

            // 边界②：必须是特性明确启用的需求，否则交回原版
            if (___pawn.story?.traits?.EnablesNeed(nd) != true)
            {
                return;
            }

            // 边界③：原来源（基因 / Hediff）已提供该需求 → 原版流程已给出正确初始值
            if (___pawn.genes?.EnablesNeed(nd) == true
                || ___pawn.health?.hediffSet?.EnablesNeed(nd) == true)
            {
                return;
            }

            // 取出刚创建出来的那个需求实例。
            // 注意：Need 类型位于 RimWorld 命名空间，而本文件所在命名空间的尾段恰好也叫 Need，
            //       直接写 Need 会被解析成命名空间（CS0118），故用 global:: 显式指向全局命名空间。
            if (!___pawn.needs.TryGetNeed(nd, out global::RimWorld.Need need) || need == null)
            {
                return;
            }

            // 填满当前值（不触碰 MaxLevel，保持需求定义自身的量程）
            need.CurLevel = need.MaxLevel;

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING Patch:NeedSupport] 初始化需求 {nd.defName} → {___pawn.LabelShortCap} 满值 {need.CurLevel:0.##}/{need.MaxLevel:0.##}");
            }
        }
    }

    /// <summary>
    /// 「特性 → 需求」同步工具：把「重建需求缓存」和「重算需求列表」两件事打包，供多个补丁复用。
    ///
    /// 【安全性设计】
    ///   · 重入守卫：syncing 为 [ThreadStatic]，处于同步过程中再次被调用会立刻返回，
    ///     从机制上杜绝递归（这是上一版闪退事故的根因防护）。
    ///   · 全程 try/catch：任何异常只写日志，不向游戏主流程抛出。
    ///   · 幂等：重复调用只会多做一次全量比对，不会产生重复需求。
    /// </summary>
    internal static class TraitNeedSync_特性需求同步
    {
        /// <summary>
        /// 重入守卫。用 [ThreadStatic] 而非普通静态字段：
        /// 即使将来有后台线程触发同步，也不会与主线程互相误判。
        /// </summary>
        [ThreadStatic]
        private static bool syncing;

        /// <summary>
        /// 让指定小人的「特性声明」与「实际需求列表」保持一致。
        /// </summary>
        /// <param name="pawn">目标小人；null 或没有 story/traits 时直接返回（动物、机械体等）</param>
        /// <param name="source">调用来源，仅用于调试日志</param>
        /// <param name="rebuildNeedCache">
        /// 是否需要先重建 TraitSet 的 enablesNeeds / disablesNeeds 缓存。
        /// 【重要】从 TraitSet.RecacheTraits 的后置补丁调用时必须传 false ——
        /// 它刚刚由原方法重建完毕，再调一次就会造成无限递归（闪退事故的根因）。
        /// </param>
        public static void Sync(Pawn pawn, string source, bool rebuildNeedCache)
        {
            // ---------- 重入守卫：任何形式的递归都在这里被挡回 ----------
            if (syncing)
            {
                return;
            }

            syncing = true;
            try
            {
                SyncInternal(pawn, source, rebuildNeedCache);
            }
            catch (Exception ex)
            {
                // 补丁永远不应该把游戏搞崩：异常只记日志
                LogUtil.Error($"[QING Patch:NeedSupport] 同步特性→需求失败（来源：{source}）：{ex}");
            }
            finally
            {
                syncing = false;
            }
        }

        /// <summary>实际同步逻辑（已在 Sync 的守卫与异常保护内执行）</summary>
        private static void SyncInternal(Pawn pawn, string source, bool rebuildNeedCache)
        {
            // ---------- 防御：动物 / 机械体 / 尚未初始化的 Pawn 可能没有 story 或 traits ----------
            if (pawn?.story?.traits == null)
            {
                return;
            }

            // ---------- ①（可选）重建 TraitSet 的 enablesNeeds / disablesNeeds 缓存 ----------
            if (rebuildNeedCache)
            {
                InvokeRecacheTraits(pawn.story.traits);
            }

            // ---------- ② 重算需求列表 ----------
            // AddOrRemoveNeedsAsAppropriate() 内部对每个 NeedDef 调 ShouldHaveNeed：
            //   · 该有却没有 → AddNeed → 触发本 mod「补丁五」把新需求直接填满（CurLevel = MaxLevel）
            //   · 不该有却有 → RemoveNeed
            // 该方法本身只读取 traits 的缓存字典，不会回调 RecacheTraits，因此不存在递归风险。
            pawn.needs?.AddOrRemoveNeedsAsAppropriate();

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING Patch:NeedSupport] 已同步特性→需求（来源：{source}）→ {pawn.LabelShortCap}");
            }
        }

        /// <summary>
        /// 反射调用原版私有方法 TraitSet.RecacheTraits()。
        /// 注意：本方法只允许在「原方法没被调用过」的场景（补丁六）使用。
        /// </summary>
        private static void InvokeRecacheTraits(TraitSet traitSet)
        {
            if (traitSet == null)
            {
                return;
            }

            MethodInfo recache = PatchManager_Need_需求管理.RecacheTraitsMethod;
            if (recache == null)
            {
                // 兜底解析：模块 Patch() 若未成功取到（例如热重载），这里再试一次
                recache = AccessTools.Method(typeof(TraitSet), "RecacheTraits", Type.EmptyTypes);
                PatchManager_Need_需求管理.RecacheTraitsMethod = recache;
            }

            if (recache == null)
            {
                return;
            }

            try
            {
                // RecacheTraits() 是 private 无参实例方法，用 null 传参不产生额外分配
                recache.Invoke(traitSet, null);
            }
            catch (Exception ex)
            {
                // 缓存重建失败不应中断游戏流程，仅记录错误
                LogUtil.Error($"[QING Patch:NeedSupport] 调用 TraitSet.RecacheTraits 失败：{ex}");
            }
        }
    }

    /// <summary>
    /// 补丁六：角色编辑器 TraitTool.AddTrait / RemoveTrait 的后置修复。
    /// 角色编辑器直接改 allTraits 列表，绕过原版 GainTrait / RemoveTrait，
    /// 这里把原版会做、而它漏做的「需求缓存重建 + 需求列表重算」补上。
    /// </summary>
    public static class CharacterEditor_TraitTool_Patch
    {
        /// <summary>
        /// 后置补丁：添加特性之后。
        /// 这是扩展方法，第一个参数 this Pawn pawn 在 Harmony 中按参数名 "pawn" 注入。
        /// rebuildNeedCache 传 true：角色编辑器没调过 RecacheTraits，缓存需要重建。
        /// </summary>
        public static void AddTrait_Postfix(Pawn pawn)
        {
            TraitNeedSync_特性需求同步.Sync(pawn, "CharacterEditor.AddTrait", rebuildNeedCache: true);
        }

        /// <summary>
        /// 后置补丁：移除特性之后（例如把「嗜杀」移除，杀戮欲需求应随之消失）。
        /// </summary>
        public static void RemoveTrait_Postfix(Pawn pawn)
        {
            TraitNeedSync_特性需求同步.Sync(pawn, "CharacterEditor.RemoveTrait", rebuildNeedCache: true);
        }
    }

    /// <summary>
    /// 补丁七：原版 TraitSet.RecacheTraits 的通用兜底后置补丁。
    /// 覆盖范围：任何「调了 RecacheTraits 却没刷新需求列表」的第三方 mod；
    /// 原版自身走 GainTrait 时本来也会刷新需求，这里重复一次属于无害的幂等操作。
    /// </summary>
    public static class TraitSet_RecacheTraits_Patch
    {
        /// <summary>TraitSet.pawn 是 protected 字段，用字段引用委托读取（一次创建，后续零反射开销）</summary>
        private static AccessTools.FieldRef<TraitSet, Pawn> pawnRef;

        /// <summary>RecacheTraits() 无参数，实例通过 __instance 注入。</summary>
        public static void Postfix(TraitSet __instance)
        {
            // 补丁体统一异常保护：任何意外都只记日志，绝不把游戏搞崩
            try
            {
                if (__instance == null)
                {
                    return;
                }

                // 关键防护：读档过程中 TraitSet.ExposeData 的 PostLoadInit 分支会调用 RecacheTraits，
                // 此时 Pawn_NeedsTracker 可能尚未反序列化完成；若此刻重算需求，会把存档里的需求数值冲掉。
                // 因此只在游戏正常运行阶段（Scribe 空闲）才做同步。
                if (Scribe.mode != LoadSaveMode.Inactive)
                {
                    return;
                }

                if (pawnRef == null)
                {
                    pawnRef = AccessTools.FieldRefAccess<TraitSet, Pawn>("pawn");
                    if (pawnRef == null)
                    {
                        return;
                    }
                }

                // 【关键】rebuildNeedCache 必须传 false：
                // RecacheTraits 刚刚执行完，缓存已是新的；若这里再调用一次 RecacheTraits，
                // 就会形成 RecacheTraits → Postfix → Sync → RecacheTraits 的无限递归并导致栈溢出闪退。
                TraitNeedSync_特性需求同步.Sync(pawnRef(__instance), "TraitSet.RecacheTraits", rebuildNeedCache: false);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING Patch:NeedSupport] RecacheTraits 后置补丁异常：{ex}");
            }
        }
    }
}

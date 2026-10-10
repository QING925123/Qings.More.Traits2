using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits.PatchSystem.Need
{
    /// <summary>
    /// 需求管理模块 —— 处理"通过特性挂载需求"相关的补丁。
    ///
    /// 背景：
    /// 原版 Pawn_NeedsTracker.ShouldHaveNeed(NeedDef) 内部对部分需求做了硬编码门控，
    /// 例如 MechEnergy 需求带有 playerMechsOnly = true，
    /// 要求目标必须是"玩家派系的机械体且存在机械师"，否则直接判定为"不该拥有"。
    /// 这使得"用特性给人类挂载该需求"的路径被提前拦死，需求条永远不会出现。
    ///
    /// 本模块只在**特性明确声明启用该需求**时放行，
    /// 不会改变任何原生种族 / 原生机械体的原有判定结果。
    /// </summary>
    public class PatchManager_Need_需求管理 : IPatchModule
    {
        public string ModuleName => "Need";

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
                LogUtil.Error("[QING Patch:Need] 未找到 Pawn_NeedsTracker.ShouldHaveNeed，需求放行补丁未生效");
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
                LogUtil.Error("[QING Patch:Need] 未找到 Building_MechCharger.IsCompatibleWithCharger(ThingDef, ThingDef)，充电站兼容补丁未生效");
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
                LogUtil.Error("[QING Patch:Need] 未找到 JobGiver_GetEnergy.GetMinAutorechargeThreshold(Pawn)，自充电阈值补丁未生效");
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
                LogUtil.Error("[QING Patch:Need] 未找到 Building_MechCharger.StartCharging(Pawn)，非机械体充电接管补丁未生效");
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
                LogUtil.Message($"[QING Patch:Need] 放行需求 {nd.defName} → {___pawn.LabelShortCap}（特性启用）");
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
                LogUtil.Message($"[QING Patch:Need] 充电站 {chargerDef.defName} 对非机械体种族 {mechRace.defName} 放行");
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
}

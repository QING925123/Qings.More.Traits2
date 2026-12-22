using System;
using HarmonyLib;
using QING_Traits.EventSystem;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// SR 特性「应急扩容」的护盾击破补充逻辑。
    ///
    /// 护盾容量 ×0.7 由 TraitDef 的 statFactors（QING_ShieldEnergyMaxFactor）驱动既有链路；
    /// 本文件只负责击破瞬间的补充：把护盾补满、按 Pawn 记 2 小时冷却，
    /// 补满时赋予 5 小时 QING_Accelerate。同时覆盖原版 CompShield 与本模组 Hediff_Shield。
    /// </summary>
    internal static class EmergencyExpansionUtility
    {
        /// <summary>补充效果冷却：2 游戏小时（1 小时 = 2500 tick）</summary>
        internal const int CooldownTicks = 5000;

        /// <summary>QING_Accelerate 持续时间：5 游戏小时</summary>
        internal const int AccelerateTicks = 12500;

        private const string CooldownKey = "QING_YJKR_ShieldRefill";
        private const string AccelerateHediffDefName = "QING_Accelerate";
        private const string EffecterDefName = "QING_Effecter_EmergencyExpansion";
        private const int EffecterLifetimeTicks = 150;

        // WarningOnce 的去重 key：本 Mod 内任意常量均可，只需不要与其它 Once 冲突。
        private const int EffecterMissingWarningKey = 0x5A18;

        private static readonly AccessTools.FieldRef<CompShield, float> ShieldEnergyRef =
            AccessTools.FieldRefAccess<CompShield, float>("energy");

        private static readonly AccessTools.FieldRef<CompShield, int> ShieldTicksToResetRef =
            AccessTools.FieldRefAccess<CompShield, int>("ticksToReset");

        internal static bool HasTrait(Pawn pawn)
        {
            if (pawn?.story?.traits == null) return false;
            TraitDef traitDef = QING_TraitsDefOf.QING_YJKR;
            return traitDef != null && pawn.story.traits.HasTrait(traitDef);
        }

        /// <summary>
        /// 本模组 Hediff_Shield 击破分支的入口（由 Hediff_Shield.TryAbsorbDamage 调用）。
        /// </summary>
        internal static void OnModShieldBroken(Hediff_Shield shield)
        {
            Pawn pawn = shield?.pawn;
            if (pawn == null || !HasTrait(pawn)) return;
            if (!EventTriggerStateUtility.CanTrigger(CooldownKey, pawn)) return;

            try
            {
                float max = shield.EnergyMax;
                if (max <= 0f) return;

                bool filled = shield.ApplyEmergencyRefill(max);
                EventTriggerStateUtility.SetCooldown(CooldownKey, pawn, CooldownTicks);
                PlayTriggerEffect(pawn);

                if (filled)
                {
                    GrantAccelerate(pawn);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_YJKR] 特性护盾应急补充异常: {ex}");
            }
        }

        /// <summary>
        /// 原版 CompShield 击破瞬间的入口（由 CompShield.PostPreApplyDamage 补丁调用）。
        /// </summary>
        internal static void OnVanillaShieldBroken(CompShield shield)
        {
            Pawn pawn = GetPawnOwner(shield);
            if (pawn == null || !HasTrait(pawn)) return;
            if (!EventTriggerStateUtility.CanTrigger(CooldownKey, pawn)) return;

            try
            {
                float max = shield.parent.GetStatValue(StatDefOf.EnergyShieldEnergyMax);
                if (max <= 0f) return;

                float newEnergy = Math.Min(max, ShieldEnergyRef(shield) + max);
                ShieldEnergyRef(shield) = newEnergy;
                ShieldTicksToResetRef(shield) = -1;

                EventTriggerStateUtility.SetCooldown(CooldownKey, pawn, CooldownTicks);
                PlayTriggerEffect(pawn);

                if (newEnergy >= max - 1e-4f)
                {
                    GrantAccelerate(pawn);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_YJKR] 原版护盾应急补充异常: {ex}");
            }
        }

        private static Pawn GetPawnOwner(CompShield shield)
        {
            if (shield == null) return null;
            if (shield.parent is Apparel apparel) return apparel.Wearer;
            if (shield.parent is Pawn pawn) return pawn;
            return null;
        }

        /// <summary>
        /// 触发应急扩容时在持有者位置播放一次可见特效。
        /// </summary>
        private static void PlayTriggerEffect(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned) return;

            Map map = pawn.Map;
            if (map == null) return;

            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamedSilentFail(EffecterDefName);
            if (effecterDef == null)
            {
                LogUtil.WarningOnce($"应急扩容特效定义缺失: {EffecterDefName}", EffecterMissingWarningKey);
                return;
            }

            Effecter effecter = effecterDef.Spawn();
            TargetInfo target = new TargetInfo(pawn.Position, map);
            effecter.Trigger(target, target);
            map.effecterMaintainer.AddEffecterToMaintain(effecter, pawn.Position, EffecterLifetimeTicks);
        }

        /// <summary>
        /// 赋予或刷新 QING_Accelerate，持续时间至少 5 小时。
        /// 持续时间必须在 AddHediff 之后写入，避免被 HediffComp_Disappears.CompPostMake 覆盖。
        /// </summary>
        private static void GrantAccelerate(Pawn pawn)
        {
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(AccelerateHediffDefName);
            if (hediffDef == null || pawn?.health?.hediffSet == null) return;

            Hediff existing = null;
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff?.def == hediffDef)
                {
                    existing = hediff;
                    break;
                }
            }

            if (existing != null)
            {
                HediffComp_Disappears disappears =
                    (existing as HediffWithComps)?.TryGetComp<HediffComp_Disappears>();
                if (disappears != null && disappears.ticksToDisappear < AccelerateTicks)
                {
                    disappears.ticksToDisappear = AccelerateTicks;
                }
                return;
            }

            Hediff newHediff = HediffMaker.MakeHediff(hediffDef, pawn);
            pawn.health.AddHediff(newHediff);

            HediffComp_Disappears newDisappears =
                (newHediff as HediffWithComps)?.TryGetComp<HediffComp_Disappears>();
            if (newDisappears != null)
            {
                newDisappears.ticksToDisappear = AccelerateTicks;
            }
        }
    }

    /// <summary>
    /// 原版 CompShield 击破检测：PostPreApplyDamage 前后由 Active 变为 Resetting 即视为击破。
    /// </summary>
    [HarmonyPatch(typeof(CompShield), nameof(CompShield.PostPreApplyDamage))]
    [QingPatchOwner("Shield")]
    internal static class Patch_CompShield_PostPreApplyDamage_EmergencyExpansion
    {
        [HarmonyPrefix]
        public static void Prefix(CompShield __instance, out bool __state)
        {
            __state = __instance != null && __instance.ShieldState == ShieldState.Active;
        }

        [HarmonyPostfix]
        public static void Postfix(CompShield __instance, bool __state)
        {
            if (!__state || __instance == null) return;

            try
            {
                if (__instance.ShieldState != ShieldState.Resetting) return;
                EmergencyExpansionUtility.OnVanillaShieldBroken(__instance);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_YJKR] 原版护盾击破检测异常: {ex}");
            }
        }
    }
}

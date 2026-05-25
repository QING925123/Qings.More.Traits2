using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits.PatchSystem.Combat;

/// <summary>
/// 战斗管理模块 - 统一处理所有与战斗相关的补丁
/// 包括：近战击晕、远程暴击、子弹闪避、攻击效果等
/// </summary>
public class PatchManager_Combat_战斗管理 : IPatchModule
{
    public string ModuleName => "Combat";
    public string ModuleDescription => "处理战斗相关事件，包括近战击晕、远程暴击、子弹闪避、攻击效果等";

    public void Patch(Harmony harmony)
    {
        // 注册近战击晕补丁
        RegisterMeleeStunPatch(harmony);

        // 注册远程暴击和子弹闪避补丁
        RegisterRangedCombatPatch(harmony);

        // 注册近战攻击效果补丁
        RegisterMeleeAttackEffectPatch(harmony);

        // 注册远程攻击效果补丁
        RegisterRangedAttackEffectPatch(harmony);

        // 注册近战冷却倍率补丁
        RegisterMeleeCooldownFactorPatch(harmony);
    }

    public void Unpatch(Harmony harmony)
    {
        // 移除近战击晕补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Verb), "TryStartCastOn",
            [
                typeof(LocalTargetInfo),
                typeof(LocalTargetInfo),
                typeof(bool),
                typeof(bool),
                typeof(bool),
                typeof(bool)
            ]),
            HarmonyPatchType.Postfix,
            harmony.Id
        );

        // 移除远程暴击和子弹闪避补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)),
            HarmonyPatchType.Prefix,
            harmony.Id
        );

        // 移除近战攻击效果补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Verb_MeleeAttackDamage), "ApplyMeleeDamageToTarget"),
            HarmonyPatchType.Postfix,
            harmony.Id
        );

        // 移除远程攻击效果补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)),
            HarmonyPatchType.Postfix,
            harmony.Id
        );

        // 移除近战冷却倍率补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(VerbProperties), "AdjustedCooldownTicks",
            [
                typeof(Verb),
                typeof(Pawn)
            ]),
            HarmonyPatchType.Postfix,
            harmony.Id
        );
    }

    /// <summary>
    /// 注册近战击晕补丁
    /// </summary>
    private static void RegisterMeleeStunPatch(Harmony harmony)
    {
        harmony.Patch(
            AccessTools.Method(typeof(Verb), "TryStartCastOn",
            [
                typeof(LocalTargetInfo),
                typeof(LocalTargetInfo),
                typeof(bool),
                typeof(bool),
                typeof(bool),
                typeof(bool)
            ]),
            postfix: new HarmonyMethod(typeof(TryStartCastOn_Patch), nameof(TryStartCastOn_Patch.Postfix))
        );
    }

    /// <summary>
    /// 注册远程暴击和子弹闪避补丁
    /// </summary>
    private static void RegisterRangedCombatPatch(Harmony harmony)
    {
        harmony.Patch(
            AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)),
            prefix: new HarmonyMethod(typeof(DamageResult_Patch), nameof(DamageResult_Patch.Prefix))
        );
    }

    /// <summary>
        /// 注册近战攻击效果补丁
        /// </summary>
        private static void RegisterMeleeAttackEffectPatch(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(Verb_MeleeAttackDamage), "ApplyMeleeDamageToTarget"),
                postfix: new HarmonyMethod(typeof(MeleeAttackDamage_Patch), nameof(MeleeAttackDamage_Patch.Postfix))
            );
        }

        /// <summary>
        /// 注册远程攻击效果补丁
        /// </summary>
        private static void RegisterRangedAttackEffectPatch(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)),
                postfix: new HarmonyMethod(typeof(Thing_TakeDamage_Patch), nameof(Thing_TakeDamage_Patch.Postfix))
            );
        }

        /// <summary>
        /// 补丁：近战击晕功能
        /// </summary>
        public static class TryStartCastOn_Patch
        {
            public static void Postfix(ref bool __result, ref Verb __instance, LocalTargetInfo castTarg, LocalTargetInfo destTarg, bool surpriseAttack, bool canHitNonTargetPawns, bool preventFriendlyFire, bool nonInterruptingSelfCast)
            {
                _ = __result;
                _ = destTarg;
                _ = surpriseAttack;
                _ = canHitNonTargetPawns;
                _ = preventFriendlyFire;
                _ = nonInterruptingSelfCast;
                if (__instance.CasterIsPawn && __instance.CasterPawn.story != null)
                {
                    float stunChance = __instance.CasterPawn.GetStatValue(QING_TraitsDefOf.QING_MeleeStunChance);
                    // 使用联机兼容的确定性随机数，确保联机同步
                    if (__instance.IsMeleeAttack && castTarg.Pawn != null && stunChance > MPSafeRandom.Value(__instance.CasterPawn, "MeleeStun"))
                    {
                        castTarg.Pawn.stances.stunner.StunFor(100, null, false, true);
                    }
                }
            }
        }

        /// <summary>
        /// 补丁：远程暴击和子弹闪避功能
        /// </summary>
        public static class DamageResult_Patch
        {
            public static void Prefix(ref Thing __instance, ref DamageInfo dinfo)
            {
                // 远程暴击处理
                if (dinfo.Instigator is Pawn caster && caster.story != null)
                {
                    float criticalChance = caster.GetStatValue(QING_TraitsDefOf.QING_RangeCriticalChance);
                    // 使用联机兼容的确定性随机数，确保联机同步
                    if (dinfo.Weapon != null && dinfo.Weapon.IsRangedWeapon && criticalChance > MPSafeRandom.Value(caster, "RangeCritical"))
                    {
                        dinfo.SetAmount(dinfo.Amount * 1.5f);
                    }
                }

                // 子弹闪避处理
                if (__instance is Pawn target && target.story != null)
                {
                    float rangeDodgeChance = target.GetStatValue(QING_TraitsDefOf.QING_RangeDodgeChance);
                    // 使用联机兼容的确定性随机数，确保联机同步
                    if (dinfo.Weapon != null && dinfo.Weapon.IsRangedWeapon && rangeDodgeChance > MPSafeRandom.Value(target, "RangeDodge"))
                    {
                        dinfo.SetAmount(0);
                    }
                }
            }
        }

        /// <summary>
        /// 补丁：近战攻击效果（实际造成伤害时触发）
        /// 修复：只有当攻击实际造成伤害时才施加状态，护盾拦截/闪避时不触发
        /// </summary>
        public static class MeleeAttackDamage_Patch
        {
            [HarmonyPostfix]
            public static void Postfix(LocalTargetInfo target, Verb_MeleeAttackDamage __instance, DamageWorker.DamageResult __result)
            {
                // 如果没有实际造成伤害，不触发攻击效果（护盾拦截、闪避等情况）
                if (__result == null || __result.totalDamageDealt <= 0f)
                {
                    return;
                }

                // 如果攻击成功且目标存在
                if (__instance.CasterPawn != null && target.Thing is Pawn targetPawn)
                {
                    // 尝试触发攻击效果
                    TryTriggerAttackEffect(__instance.CasterPawn, targetPawn, true);
                }
            }
        }

        /// <summary>
        /// 补丁：远程攻击效果（实际造成伤害时触发）
        /// 修复：只有当攻击实际造成伤害时才施加状态，护盾拦截时不触发
        /// </summary>
        public static class Thing_TakeDamage_Patch
        {
            [HarmonyPostfix]
            public static void Postfix(Thing __instance, DamageInfo dinfo, DamageWorker.DamageResult __result)
            {
                // 如果没有实际造成伤害，不触发攻击效果（护盾拦截、闪避等情况）
                if (__result == null || __result.totalDamageDealt <= 0f)
                {
                    return;
                }

                // 只处理远程武器造成的伤害
                if (dinfo.Weapon == null || !dinfo.Weapon.IsRangedWeapon)
                {
                    return;
                }

                // 检查目标和攻击者
                if (__instance is Pawn targetPawn && dinfo.Instigator is Pawn instigatorPawn)
                {
                    // 不处理自我伤害
                    if (targetPawn == instigatorPawn)
                    {
                        return;
                    }

                    // 尝试触发攻击效果
                    TryTriggerAttackEffect(instigatorPawn, targetPawn, false);
                }
            }
        }

        /// <summary>
        /// 尝试触发Pawn的攻击效果
        /// </summary>
        public static void TryTriggerAttackEffect(Pawn instigator, Pawn target, bool isMeleeAttack)
    {
        if (instigator == null || target == null)
        {
            return;
        }

        // 检查攻击者是否有特性
        if (instigator.story?.traits == null)
        {
            return;
        }

        // 遍历所有特性
        foreach (global::RimWorld.Trait trait in instigator.story.traits.allTraits)
        {
            if (trait == null)
            {
                continue;
            }

            // 获取特性的Def
            TraitDef traitDef = trait.def;
            if (traitDef == null)
            {
                continue;
            }

            // 检查特性是否有CompProperties_TraitAttackEffect扩展
            CompProperties_TraitAttackEffect compProps = traitDef.GetModExtension<CompProperties_TraitAttackEffect>();
            if (compProps == null)
            {
                continue;
            }

            // 创建临时组件实例来应用效果
            CompTraitAttackEffect tempComp = new(compProps);

            // 尝试应用效果
            tempComp.TryApplyEffects(target, instigator, isMeleeAttack);
        }
    }

    /// <summary>
    /// 注册近战冷却倍率补丁
    /// Hook原版VerbProperties.AdjustedCooldownTicks方法，在计算完冷却时间后乘以QING_MeleeCooldownFactor因子
    /// </summary>
    private static void RegisterMeleeCooldownFactorPatch(Harmony harmony)
    {
        harmony.Patch(
            AccessTools.Method(typeof(VerbProperties), "AdjustedCooldownTicks",
            [
                typeof(Verb),
                typeof(Pawn)
            ]),
            postfix: new HarmonyMethod(typeof(MeleeCooldownFactor_Patch), nameof(MeleeCooldownFactor_Patch.Postfix))
        );
    }

    /// <summary>
    /// 补丁：近战冷却倍率功能
    /// 通过Postfix修改近战攻击的冷却时间，使QING_MeleeCooldownFactor属性生效
    /// 值小于1时攻击更快（攻速提升），值大于1时攻击更慢（攻速降低）
    /// 最小冷却时间限制为6tick，防止攻击过快导致异常
    /// </summary>
    public static class MeleeCooldownFactor_Patch
    {
        public static void Postfix(VerbProperties __instance, Verb ownerVerb, Pawn attacker, ref int __result)
        {
            // 消除未使用参数警告（ownerVerb为原版方法参数，保留用于签名匹配）
            _ = ownerVerb;

            // 仅处理近战攻击
            if (!__instance.IsMeleeAttack)
            {
                return;
            }

            // 攻击者必须存在
            if (attacker == null)
            {
                return;
            }

            // 属性定义必须有效
            if (QING_TraitsDefOf.QING_MeleeCooldownFactor == null)
            {
                return;
            }

            // 获取近战冷却倍率属性值
            float cooldownFactor = attacker.GetStatValue(QING_TraitsDefOf.QING_MeleeCooldownFactor, true, -1);

            // 值为1时表示无影响，跳过处理
            if (cooldownFactor == 1f)
            {
                return;
            }

            // 计算修正后的冷却时间（tick）
            float adjustedTicks = (float)__result * cooldownFactor;

            // 最小冷却时间限制为6tick，防止攻击过快导致异常
            if (adjustedTicks < 6f)
            {
                adjustedTicks = 6f;
            }

            // 四舍五入取整后写回结果
            __result = Mathf.RoundToInt(adjustedTicks);
        }
    }
}

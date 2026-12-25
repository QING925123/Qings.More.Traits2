using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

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

        // 注册反射子弹补丁（射弹飞行拦截 + 落地兜底拦截）
        RegisterProjectileReflectionPatch(harmony);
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

        // 移除反射子弹补丁
        harmony.Unpatch(
            AccessTools.Method(typeof(Projectile), "ImpactSomething",
                [typeof(Thing)]),
            HarmonyPatchType.Prefix,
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
        /// 
        /// 修复说明：
        /// 原版代码在边缘情况下（如模组添加的特殊生物、非标准Pawn）可能触发NullReferenceException，
        /// 已增加完整的防御性空值检查链，确保在任何情况下都不会崩溃。
        /// </summary>
        public static class TryStartCastOn_Patch
        {
            public static void Postfix(ref bool __result, ref Verb __instance, LocalTargetInfo castTarg, LocalTargetInfo destTarg, bool surpriseAttack, bool canHitNonTargetPawns, bool preventFriendlyFire, bool nonInterruptingSelfCast)
            {
                // 整个方法体用try-catch包裹：补丁方法绝不能因为异常而中断游戏流程
                try
                {
                    // 消除未使用参数警告
                    _ = __result;
                    _ = destTarg;
                    _ = surpriseAttack;
                    _ = canHitNonTargetPawns;
                    _ = preventFriendlyFire;
                    _ = nonInterruptingSelfCast;

                    // ===== 防御性空值检查 =====

                    // 第一层：Verb实例本身不能为空
                    if (__instance == null)
                    {
                        return;
                    }

                    // 第二层：verbProps不能为空（部分模组特殊Verb可能未初始化verbProps，直接访问IsMeleeAttack会抛NRE）
                    if (__instance.verbProps == null)
                    {
                        return;
                    }

                    // 第三层：必须是Pawn作为施法者，且Pawn实例和story组件必须有效
                    if (!__instance.CasterIsPawn || __instance.CasterPawn == null || __instance.CasterPawn.story == null)
                    {
                        return;
                    }

                    // 第四层：近战击晕属性定义必须有效（防止statDef未加载导致GetStatValue崩溃）
                    if (QING_TraitsDefOf.QING_MeleeStunChance == null)
                    {
                        return;
                    }

                    // 第五层：获取击晕几率
                    float stunChance = __instance.CasterPawn.GetStatValue(QING_TraitsDefOf.QING_MeleeStunChance);

                    // 第六层：必须是近战攻击、目标必须是有效Pawn、且目标必须有stances组件（防止无stances的特殊生物崩溃）
                    if (!__instance.IsMeleeAttack || castTarg.Pawn == null || castTarg.Pawn.stances == null)
                    {
                        return;
                    }

                    // 第七层：stunner不能为空（理论上stances存在时stunner必存在，但防御性检查更安全）
                    if (castTarg.Pawn.stances.stunner == null)
                    {
                        return;
                    }

                    // 使用联机兼容的确定性随机数进行概率判定
                    // 用try-catch包裹：MPSafeRandom.Value内部可能因边缘Pawn（如模组生物）访问thingIDNumber/Map等属性时抛异常
                    try
                    {
                        if (stunChance > MPSafeRandom.Value(__instance.CasterPawn, "MeleeStun"))
                        {
                            castTarg.Pawn.stances.stunner.StunFor(100, null, false, true);
                        }
                    }
                    catch (Exception ex)
                    {
                        // 静默失败，不影响游戏继续运行
                        LogUtil.WarningOnce($"近战击晕随机判定异常: {ex}", 694201);
                    }
                }
                catch (Exception ex)
                {
                    // 最外层兜底：任何异常都静默失败，绝不能影响原版攻击流程
                    LogUtil.WarningOnce($"TryStartCastOn补丁异常: {ex}", 694200);
                }
            }
        }

    /// <summary>
    /// 暴击追踪器：DamageResult_Patch.Prefix 记录暴击，Thing_TakeDamage_Patch.Postfix 消费。
    ///
    /// 为什么需要它：暴击判定发生在 Thing.TakeDamage 的 Prefix 阶段，此时伤害还没有真正结算，
    /// 后续可能被护盾拦截或被子弹闪避打成 0。如果在 Prefix 直接弹浮字，就会出现
    /// 「跳了暴击却没有造成任何伤害」的假象，反而误导玩家。
    ///
    /// 为什么用栈（LIFO）：Thing.TakeDamage 可能因爆炸、连锁伤害而嵌套调用，
    /// 嵌套时 Postfix 是后进先出执行的，栈结构才能保证 Prefix / Postfix 正确配对。
    /// </summary>
    internal static class CriticalHitTracker
    {
        /// <summary>
        /// 单次暴击记录
        /// </summary>
        private struct CritMark
        {
            /// <summary>被暴击的目标，用于配对校验</summary>
            public Thing target;

            /// <summary>暴击发起者</summary>
            public Pawn caster;
        }

        /// <summary>
        /// 暴击标记栈（RimWorld 伤害结算在主线程，无需加锁）
        /// </summary>
        private static readonly List<CritMark> marks = [];

        /// <summary>
        /// 压入一次暴击记录（在 Thing.TakeDamage 的 Prefix 中调用）
        /// </summary>
        public static void Push(Thing target, Pawn caster)
        {
            marks.Add(new CritMark { target = target, caster = caster });
        }

        /// <summary>
        /// 弹出栈顶暴击记录，并校验目标是否匹配
        /// 目标不匹配说明上一次 TakeDamage 异常中断、其 Postfix 未执行到，此时清空整栈防止错位。
        /// </summary>
        public static bool TryPop(Thing target)
        {
            if (marks.Count == 0)
            {
                return false;
            }

            CritMark top = marks[marks.Count - 1];

            if (top.target != target)
            {
                marks.Clear();
                return false;
            }

            marks.RemoveAt(marks.Count - 1);
            return true;
        }
    }

        /// <summary>
        /// 补丁：远程暴击和子弹闪避功能
        ///
        /// 修复说明：
        /// 所有MPSafeRandom.Value调用均用try-catch包裹，防止边缘Pawn导致内部异常；
        /// StatDef有效性检查防止GetStatValue崩溃。
        /// </summary>
        public static class DamageResult_Patch
        {
            public static void Prefix(ref Thing __instance, ref DamageInfo dinfo)
            {
                // 性能优化：暴击与闪避都只对远程武器生效。
                // 先把「是否远程武器」提到 GetStatValue 之前短路，近战/咬击/爆炸伤害不再白算两次属性
                if (dinfo.Weapon == null || !dinfo.Weapon.IsRangedWeapon)
                {
                    return;
                }

                // ===== 远程暴击处理 =====
                if (dinfo.Instigator is Pawn caster && caster.story != null)
                {
                    // 检查属性定义是否有效
                    if (QING_TraitsDefOf.QING_RangeCriticalChance != null)
                    {
                        float criticalChance = caster.GetStatValue(QING_TraitsDefOf.QING_RangeCriticalChance);

                        // 用try-catch包裹：MPSafeRandom.Value内部可能因边缘情况抛异常
                        try
                        {
                            if (criticalChance > MPSafeRandom.Value(caster, "RangeCritical"))
                            {
                                dinfo.SetAmount(dinfo.Amount * 1.5f);

                                // 记录本次暴击：此刻伤害尚未结算，护盾拦截/子弹闪避都可能把它归零，
                                // 所以这里只压入标记，由 Thing_TakeDamage_Patch.Postfix 确认「确有伤害」后再弹提示
                                CriticalHitTracker.Push(__instance, caster);
                            }
                        }
                        catch (Exception ex)
                        {
                            LogUtil.WarningOnce($"远程暴击随机判定异常: {ex}", 694202);
                        }
                    }
                }

                // ===== 子弹闪避处理 =====
                if (__instance is Pawn target && target.story != null)
                {
                    // 检查属性定义是否有效
                    if (QING_TraitsDefOf.QING_RangeDodgeChance != null)
                    {
                        float rangeDodgeChance = target.GetStatValue(QING_TraitsDefOf.QING_RangeDodgeChance);

                        // 用try-catch包裹：MPSafeRandom.Value内部可能因边缘情况抛异常
                        try
                        {
                            if (rangeDodgeChance > MPSafeRandom.Value(target, "RangeDodge"))
                            {
                                dinfo.SetAmount(0);
                            }
                        }
                        catch (Exception ex)
                        {
                            LogUtil.WarningOnce($"子弹闪避随机判定异常: {ex}", 694203);
                        }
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
                    TryTriggerAttackEffect(__instance.CasterPawn, targetPawn, true, __result.totalDamageDealt);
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
                // 先消费暴击标记：必须放在所有 return 之前，否则标记会残留在栈里错位到下一次伤害
                bool isCritical = CriticalHitTracker.TryPop(__instance);

                // 如果没有实际造成伤害，不触发攻击效果（护盾拦截、闪避等情况）
                if (__result == null || __result.totalDamageDealt <= 0f)
                {
                    return;
                }

                // 暴击视觉反馈：只有伤害确实落在目标身上才跳字，避免「跳了暴击却没伤害」
                if (isCritical)
                {
                    ShowCriticalHitMote(__instance, __result.totalDamageDealt);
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
                    TryTriggerAttackEffect(instigatorPawn, targetPawn, false, __result.totalDamageDealt);
                }
            }

            /// <summary>
            /// 在目标头顶跳出暴击提示浮字（带本次实际伤害数值）
            /// 取整数值：四舍五入，并至少显示 1，避免出现「暴击！0」这种无意义提示。
            /// 颜色取橙红色，比普通浮字更醒目，与「暴击」的语义一致。
            /// </summary>
            private static void ShowCriticalHitMote(Thing target, float damageDealt)
            {
                // 防御性检查：战斗过程中目标可能已被销毁，或不在任何地图上
                if (target == null || target.Map == null)
                {
                    return;
                }

                try
                {
                    int shownDamage = Mathf.Max(1, Mathf.RoundToInt(damageDealt));

                    MoteMaker.ThrowText(
                        target.DrawPos,
                        target.Map,
                        "QING_Combat_CriticalHit".Translate(shownDamage),
                        new Color(1f, 0.35f, 0.1f));
                }
                catch (Exception ex)
                {
                    // 浮字只是表现层：绝不能因为特效异常而中断原版伤害流程
                    LogUtil.WarningOnce($"暴击提示浮字异常: {ex}", 694206);
                }
            }
        }

        /// <summary>
    /// 特性攻击效果表：TraitDef → 扩展配置（懒构建，Def 加载完成后运行期不变）
    /// 替代每次攻击对每个特性线性 GetModExtension
    /// </summary>
    private static Dictionary<TraitDef, CompProperties_TraitAttackEffect> attackEffectMap;

    private static Dictionary<TraitDef, CompProperties_TraitAttackEffect> GetAttackEffectMap()
    {
        var map = attackEffectMap;
        if (map != null)
        {
            return map;
        }

        map = new Dictionary<TraitDef, CompProperties_TraitAttackEffect>();
        foreach (TraitDef def in DefDatabase<TraitDef>.AllDefsListForReading)
        {
            if (def == null)
            {
                continue;
            }
            CompProperties_TraitAttackEffect ext = def.GetModExtension<CompProperties_TraitAttackEffect>();
            if (ext != null)
            {
                map[def] = ext;
            }
        }
        attackEffectMap = map;
        return map;
    }

    /// <summary>清空特性攻击效果表（新游戏 / 读档时重置）</summary>
    public static void ClearAttackEffectMap()
    {
        attackEffectMap = null;
    }

    /// <summary>
    /// 尝试触发Pawn的攻击效果
    ///
    /// 修复说明：
    /// 整个方法体用try-catch包裹，防止CompProperties_TraitAttackEffect或TryApplyEffects内部抛异常
    /// 导致整个伤害流程中断（此方法被近战/远程伤害补丁调用，异常会阻断原版伤害逻辑）。
    /// </summary>
    public static void TryTriggerAttackEffect(Pawn instigator, Pawn target, bool isMeleeAttack, float damageAmount = 0f)
    {
        // 用try-catch包裹整个方法体：防止内部任何组件的异常导致伤害流程中断
        try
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

            // 性能优化：启动期（首次调用时）把「带攻击效果扩展的 TraitDef → 扩展配置」建成字典，
            // 替代每次攻击对每个特性线性 GetModExtension（原实现每次攻击 N 次类型扫描）
            Dictionary<TraitDef, CompProperties_TraitAttackEffect> effectMap = GetAttackEffectMap();

            // 遍历所有特性
            foreach (global::RimWorld.Trait trait in instigator.story.traits.allTraits)
            {
                if (trait == null || trait.Suppressed)
                {
                    continue;
                }

                // 获取特性的Def
                TraitDef traitDef = trait.def;
                if (traitDef == null)
                {
                    continue;
                }

                // O(1) 查表：没有攻击效果扩展的特性直接跳过
                if (!effectMap.TryGetValue(traitDef, out CompProperties_TraitAttackEffect compProps))
                {
                    continue;
                }

                // 创建临时组件实例来应用效果
                CompTraitAttackEffect tempComp = CompTraitAttackEffect.GetFor(compProps);

                // 尝试应用效果（单个特性的效果失败不影响其他特性）
                try
                {
                    tempComp.TryApplyEffects(target, instigator, isMeleeAttack, damageAmount);
                }
                catch (Exception ex)
                {
                    LogUtil.WarningOnce($"攻击效果应用异常(特性:{traitDef.defName}): {ex}", 694204);
                }
            }
        }
        catch (Exception ex)
        {
            // 静默失败：攻击效果是附加功能，绝不能因为特效异常而阻断原版伤害流程
            LogUtil.WarningOnce($"攻击效果触发异常: {ex}", 694205);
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

    // ==================== 反射子弹补丁区域 ====================

    /// <summary>
    /// 注册反射子弹补丁（命中反弹模式）
    ///
    /// 设计说明：
    /// 本功能采用"命中反弹"机制，而非参考mod的"护盾范围拦截"机制。
    /// 区别如下：
    /// - 护盾模式：射弹进入护盾气泡范围即被弹开（需要几何线段-圆交点检测）
    /// - 命中模式：射弹实际命中Pawn身体时才触发反弹判定（更直观）
    ///
    /// 命中模式的优点：
    /// 1. 不需要护盾渲染/气泡显示
    /// 2. 反弹点在Pawn身上，视觉上更自然
    /// 3. 逻辑更简单，性能开销更低
    ///
    /// 补丁：ImpactSomething Prefix — 射弹命中目标时触发反射判定
    /// </summary>
    private static void RegisterProjectileReflectionPatch(Harmony harmony)
    {
        // 只在射弹命中目标的瞬间进行反射判定（命中反弹模式）
        harmony.Patch(
            AccessTools.Method(typeof(Projectile), "ImpactSomething"),
            prefix: new HarmonyMethod(
                typeof(ProjectileReflection_ImpactPatch),
                nameof(ProjectileReflection_ImpactPatch.Prefix))
        );
    }

    /// <summary>
    /// 反射子弹 - 命中拦截补丁
    ///
    /// 拦截时机：射弹命中某个Thing时（ImpactSomething执行前）
    /// 只有命中带有反射组件的Pawn时才触发反弹
    ///
    /// 工作流程：
    /// 1. 检查命中目标是否为带反射能力的Pawn
    /// 2. 进行概率判定（reflectionChance）
    /// 3. 成功则反弹射弹回攻击者并销毁原弹
    /// </summary>
    public static class ProjectileReflection_ImpactPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(Projectile __instance)
        {
            // 空值防御
            if (__instance == null || __instance.Map == null || !__instance.Spawned)
            {
                return true;
            }

            // 获取射弹的预定命中目标（IntendedTarget）
            // 防御性检查：LocalTargetInfo在目标已销毁/无效时，直接访问.Thing可能抛异常或返回null
            LocalTargetInfo intendedTargetInfo = __instance.intendedTarget;
            if (!intendedTargetInfo.IsValid)
            {
                return true; // 目标无效（已被销毁等），安全回退到原版逻辑
            }

            Thing intendedTarget = intendedTargetInfo.Thing;

            // 命中目标不是Pawn，不需要处理反射
            if (intendedTarget is not Pawn targetPawn)
            {
                return true;
            }

            // 目标已死亡或已销毁，不需要处理
            if (targetPawn.Dead || targetPawn.Destroyed)
            {
                return true;
            }

            // 尝试获取目标身上的反射子弹组件
            if (!HediffComp_ProjectileReflection.TryGetReflectionComp(targetPawn, out HediffComp_ProjectileReflection reflectionComp))
            {
                return true; // 该Pawn没有反射能力，继续原版逻辑
            }

            // 获取配置的反射几率
            float chance = ((HediffCompProperties_ProjectileReflection)reflectionComp.props).reflectionChance;

            // 使用联机兼容的确定性随机数进行概率判定
            // 用try-catch包裹：MPSafeRandom.Value内部可能因边缘Pawn抛异常
            try
            {
                if (chance <= MPSafeRandom.Value(targetPawn, "ProjectileReflectionImpact"))
                {
                    return true; // 概率未通过，继续原版逻辑
                }
            }
            catch (Exception ex)
            {
                LogUtil.WarningOnce($"反射子弹随机判定异常: {ex}", 694206);
                return true; // 随机判定失败，安全回退到原版逻辑（不反弹）
            }

            // 概率判定通过！执行反弹操作
            bool reflected = reflectionComp.TryReflectProjectile(__instance);

            if (reflected)
            {
                // 反弹成功：销毁原弹（参考幻想乡物流服务，Destroy在TryReflectProjectile之后执行）
                __instance.Destroy(DestroyMode.Vanish);

                // 阻止原版ImpactSomething执行（不会造成伤害）
                return false;
            }

            return true; // 反弹失败，继续原版逻辑
        }
    }
}

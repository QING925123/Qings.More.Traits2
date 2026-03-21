using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using QING_Traits.Storytellers;

namespace QING_Traits;

/// <summary>
/// 补丁管理中心 - 统一管理所有Harmony补丁
/// 负责拦截特性变更、死亡等底层事件并分发给逻辑处理器
/// </summary>
[HarmonyPatch]
[StaticConstructorOnStartup]
public static class Qing_PatchManager
{
    /// <summary>
    /// 静态构造函数 - 在程序集加载时自动执行补丁注册
    /// </summary>
    static Qing_PatchManager()
    {
        // 自动查找本项目中所有带有 [HarmonyPatch] 特性的类并应用补丁
        Harmony harmony = new("Q.M.Patch");
        harmony.PatchAll();

        // 手动注册匠师同盟制作品质提升补丁
        CraftsmanAlliance_CraftingQualityPatch.RegisterPatch(harmony);

        // 注册价格设置应用补丁 - 在 ModSettings 读取完成后应用
        harmony.Patch(
            AccessTools.Method(typeof(ModSettings), nameof(ModSettings.ExposeData)),
            postfix: new HarmonyMethod(typeof(ModSettings_ExposeData_Patch), nameof(ModSettings_ExposeData_Patch.Postfix))
        );
    }

    /// <summary>
    /// 补丁：在 ModSettings 读取完成后应用设置
    /// 注意：主要的设置应用逻辑已移至 Qing_Mod 构造函数中的 LongEventHandler.ExecuteWhenFinished()
    /// 此补丁作为备用，确保在存档加载时也能正确应用设置
    /// </summary>
    public static class ModSettings_ExposeData_Patch
    {
        public static void Postfix(ModSettings __instance)
        {
            // 确保是 Qing_ModSettings 类型
            if (__instance is not Qing_ModSettings qingSettings) return;

            // 在读取数据后应用设置
            // Scribe.mode 可能为 PostLoadInit 或 LoadingVars
            if (Scribe.mode == LoadSaveMode.PostLoadInit || Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 存档加载时重新应用设置
                qingSettings.ApplySettings();
                qingSettings.ApplyPriceSettings();

                if (qingSettings.ShowDebugLog)
                    Log.Message("[QING_Traits] 存档加载完成，已重新应用控制面板设置");
            }
        }
    }



    #region 特性变更相关补丁

    /// <summary>
    /// 补丁：拦截特性的获得（包括开局生成、角色编辑器添加等）
    /// </summary>
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.GainTrait))]
    public static class TraitSet_GainTrait_Patch
    {
        /// <summary>
        /// 后置补丁：当特性成功添加后立即触发逻辑初始化
        /// </summary>
        [HarmonyPostfix]
        public static void GainTrait_Post(Trait trait, Pawn ___pawn, List<Trait> ___allTraits)
        {
            _ = ___allTraits;
            if (___pawn == null) return;

            // 1. 处理基于特性的主动技能绑定
            TraitAbilityUtility.OnTraitAdded(___pawn, trait);

            // 2. 处理基于特性的健康状态绑定（新框架）
            TraitHediffUtility.OnTraitAdded(___pawn, trait);

            // 3. 处理基于特性的自定义消息
            Qing_MessagePatcher.OnTraitAdded(___pawn, trait);
        }
    }

    /// <summary>
    /// 补丁：拦截特性的移除
    /// </summary>
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.RemoveTrait))]
    public static class TraitSet_RemoveTrait_Patch
    {
        /// <summary>
        /// 后置补丁：当特性移除后，立即销毁对应的运行实例并清理产生的 Hediff
        /// </summary>
        [HarmonyPostfix]
        public static void RemoveTrait_Post(Trait trait, Pawn ___pawn)
        {
            if (___pawn == null) return;

            // 1. 处理基于特性的主动技能解绑
            TraitAbilityUtility.OnTraitRemoved(___pawn, trait);

            // 2. 处理基于特性的健康状态解绑（新框架）
            TraitHediffUtility.OnTraitRemoved(___pawn, trait);
        }
    }

    #endregion

    #region 角色生命周期相关补丁

    /// <summary>
    /// 补丁：拦截小人的死亡事件
    /// 用于处理那些标记为"死后消失"的特性效果，以及触发"击杀获得"效果
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Pawn_Kill_Patch
    {
        /// <summary>
        /// 前置补丁：在小人断气的一瞬间进行处理
        /// </summary>
        [HarmonyPrefix]
        public static void Kill_Pre(Pawn __instance, DamageInfo? dinfo)
        {
            if (__instance == null || Current.ProgramState != ProgramState.Playing) return;

            // 处理击杀事件通知（击杀者获得健康状态）
            if (dinfo.HasValue && dinfo.Value.Instigator is Pawn killer && killer != __instance)
            {
                GameComponent_HediffExtension.NotifyKill(killer, __instance);
            }

            // 处理被击杀者的死亡清理逻辑（死后消失效果）
            Qing_TraitManager.OnPawnDeath(__instance, dinfo);
        }
    }

    /// <summary>
    /// 补丁：拦截小人的复活事件
    /// 用于重新激活死后消失的特性效果
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.Notify_Resurrected))]
    public static class Pawn_Resurrected_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn_HealthTracker __instance, Pawn ___pawn)
        {
            _ = __instance;
            if (___pawn == null || Current.ProgramState != ProgramState.Playing) return;

            // 调用特性管理工具的处理逻辑
            Qing_TraitManager.OnPawnResurrected(___pawn);
        }
    }

    #endregion

    #region 战斗相关补丁

    /// <summary>
    /// 补丁：近战击晕功能
    /// </summary>
    [HarmonyPatch(typeof(Verb), "TryStartCastOn",
    [
        typeof(LocalTargetInfo),
        typeof(LocalTargetInfo),
        typeof(bool),
        typeof(bool),
        typeof(bool),
        typeof(bool)
    ])]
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
                if (__instance.IsMeleeAttack && castTarg.Pawn != null && stunChance > Rand.Value)
                {
                    castTarg.Pawn.stances.stunner.StunFor(100, null, false, true);
                }
            }
        }
    }

    /// <summary>
    /// 补丁：远程暴击和子弹闪避功能
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    public static class DamageResult_Patch
    {
        static void Prefix(ref Thing __instance, ref DamageInfo dinfo)
        {
            // 远程暴击处理
            if (dinfo.Instigator is Pawn caster && caster.story != null)
            {
                float criticalChance = caster.GetStatValue(QING_TraitsDefOf.QING_RangeCriticalChance);
                if (dinfo.Weapon != null && dinfo.Weapon.IsRangedWeapon && criticalChance > Rand.Value)
                {
                    dinfo.SetAmount(dinfo.Amount * 1.5f);
                }
            }

            // 子弹闪避处理
            if (__instance is Pawn target && target.story != null)
            {
                float rangeDodgeChance = target.GetStatValue(QING_TraitsDefOf.QING_RangeDodgeChance);
                if (dinfo.Weapon != null && dinfo.Weapon.IsRangedWeapon && rangeDodgeChance > Rand.Value)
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
    [HarmonyPatch(typeof(Verb_MeleeAttackDamage), "ApplyMeleeDamageToTarget")]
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
    /// 通过补丁 TakeDamage 方法，检查 totalDamageDealt 来判断是否实际造成伤害
    /// </summary>
    [HarmonyPatch(typeof(Thing), "TakeDamage")]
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
    private static void TryTriggerAttackEffect(Pawn instigator, Pawn target, bool isMeleeAttack)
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
        foreach (Trait trait in instigator.story.traits.allTraits)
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

    #endregion

    #region 消息系统补丁

    /// <summary>
    /// 补丁：角色生成时检查特性消息
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "SpawnSetup")]
    public static class Pawn_SpawnSetup_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, Map map, bool respawningAfterLoad)
        {
            _ = map;
            // 只处理非重生的情况（第一次出现）
            if (!respawningAfterLoad && __instance.Faction == Faction.OfPlayer)
            {
                Qing_MessagePatcher.CheckTraitMessages(__instance);
            }
        }
    }

    #endregion

    #region 模组设置补丁

    /// <summary>
    /// 补丁：特性添加拦截（根据模组设置）
    /// </summary>
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.GainTrait))]
    public static class TraitSet_GainTrait_Setting_Patch
    {
        public static bool Prefix(Trait trait, bool suppressConflicts, Pawn ___pawn)
        {
            // 仅在 Pawn 生成过程中拦截
            if (PawnGenerator.IsBeingGenerated(___pawn))
            {
                // 基因赋予通常 suppressConflicts 为 true，直接放行
                // 其他强制添加方式也会设置 suppressConflicts 为 true
                if (suppressConflicts) return true;

                if (Qing_Mod.Settings != null)
                {
                    TraitDegreeData data = trait.def.DataAtDegree(trait.Degree);

                    // 关键修复：检查特性的原始 commonality
                    // 如果原始值就是 0，说明该特性本来就是设计为强制添加的（如黑龙公主的特性）
                    // 这类特性不应该被拦截，因为它们通过 forcedTraitsChance 等机制强制添加
                    if (Qing_ModSettings.originalCommonalities.TryGetValue(data, out float originalVal))
                    {
                        if (originalVal <= 0f)
                        {
                            // 原始概率为 0，说明是强制添加特性，放行
                            return true;
                        }
                    }

                    // 获取当前设置的绝对值
                    float currentVal = Qing_Mod.Settings.GetCommonality(trait.def, data);

                    // 如果用户将几率设为 0 (禁用)，则拦截
                    if (currentVal <= 0f)
                    {
                        return false; // 拦截添加
                    }
                }
            }
            return true; // 继续执行原方法
        }
    }

    /// <summary>
    /// 补丁：特性标签颜色修改
    /// </summary>
    [HarmonyPatch(typeof(Trait), "Label", MethodType.Getter)]
    public static class Trait_Label_Patch
    {
        public static void Postfix(Trait __instance, ref string __result)
        {
            // 更新缓存
            TraitColorCache.UpdateCache();

            // 获取颜色
            Color color = TraitColorCache.GetTraitColor(__instance);

            // 检查是否需要颜色化（避免透明色的情况）
            if (color != Color.clear)
            {
                __result = __result.StripTags().Colorize(color);
            }
        }
    }

    /// <summary>
    /// 补丁：特性标签颜色修改（LabelCap）
    /// </summary>
    [HarmonyPatch(typeof(Trait), "LabelCap", MethodType.Getter)]
    public static class Trait_LabelCap_Patch
    {
        // 额外的UI缓存，用于减少UI刷新时的重复计算
        private static readonly Dictionary<string, string> labelCapCache = [];
        private static int lastUICacheClearTick = -1;

        public static void Postfix(Trait __instance, ref string __result)
        {
            // 每500刻（约8秒）清空一次UI缓存，避免内存占用过高
            if (GenTicks.TicksGame >= lastUICacheClearTick + 500)
            {
                labelCapCache.Clear();
                lastUICacheClearTick = GenTicks.TicksGame;
            }

            // 生成缓存键
            string cacheKey = $"{__instance.def.defName}_{__instance.Degree}_{__result}";

            // 尝试从缓存中获取结果
            if (labelCapCache.TryGetValue(cacheKey, out string cachedResult))
            {
                __result = cachedResult;
                return;
            }

            // 更新缓存
            TraitColorCache.UpdateCache();

            // 获取颜色
            Color color = TraitColorCache.GetTraitColor(__instance);

            // 检查是否需要颜色化（避免透明色的情况）
            if (color != Color.clear)
            {
                __result = __result.StripTags().Colorize(color);
                // 缓存结果
                labelCapCache[cacheKey] = __result;
            }
        }
    }

    #endregion

    #region 特性槽位修复补丁

    /// <summary>
    /// 补丁：特性槽位修复
    /// </summary>
    [HarmonyPatch(typeof(PawnGenerator), "GenerateTraits")]
    public static class TraitSlotFixer
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn pawn, PawnGenerationRequest request)
        {
            if (pawn?.story?.traits == null || Current.ProgramState != ProgramState.Playing && !request.AllowedDevelopmentalStages.Adult())
            {
                return;
            }

            // 排除幼儿，他们有自己的成长特性逻辑
            if (ModsConfig.BiotechActive && pawn.DevelopmentalStage.Juvenile())
            {
                return;
            }

            // 关键修复：只处理普通Pawn，任何特殊情况都跳过
            // 避免影响其他mod的特殊特性添加方式（如黑龙公主、Alien Races等）
            if (!IsNormalPawn(pawn))
            {
                return;
            }

            int currentTraits = pawn.story.traits.allTraits.Count;
            int targetTraits = Rand.RangeInclusive(Qing_Mod.Settings.minTraitSlots, Qing_Mod.Settings.maxTraitSlots);

            // 关键修复：在添加新特性之前，先清理可能被挤掉的特性对应的 hediff 和技能
            CleanupOrphanedHediffsAndAbilities(pawn);

            // 补足特性
            if (currentTraits < targetTraits)
            {
                int needed = targetTraits - currentTraits;
                List<Trait> newTraits = PawnGenerator.GenerateTraitsFor(pawn, needed, request);
                foreach (Trait trait in newTraits)
                {
                    pawn.story.traits.GainTrait(trait);
                }
            }
        }

        /// <summary>
        /// 检查是否为普通Pawn
        /// 只处理通过标准方式生成的Pawn，任何特殊情况都跳过
        /// </summary>
        private static bool IsNormalPawn(Pawn pawn)
        {
            if (pawn == null || pawn.story == null)
            {
                return false;
            }

            // 检查1：PawnKindDef是否有强制特性（原版机制）
            if (pawn.kindDef?.forcedTraits != null && pawn.kindDef.forcedTraits.Count > 0)
            {
                return false;
            }

            // 检查2：BackstoryDef是否有强制特性（原版机制）
            var childhoodBackstory = pawn.story.Childhood;
            if (childhoodBackstory != null && childhoodBackstory.forcedTraits != null && childhoodBackstory.forcedTraits.Count > 0)
            {
                return false;
            }

            var adulthoodBackstory = pawn.story.Adulthood;
            if (adulthoodBackstory != null && adulthoodBackstory.forcedTraits != null && adulthoodBackstory.forcedTraits.Count > 0)
            {
                return false;
            }

            // 检查3：XenotypeDef是否有强制特性（Biotech原版机制）
            if (ModsConfig.BiotechActive && pawn.genes != null)
            {
                foreach (var gene in pawn.genes.GenesListForReading)
                {
                    if (gene.Active && gene.def?.forcedTraits != null && gene.def.forcedTraits.Count > 0)
                    {
                        return false;
                    }
                }
            }

            // 检查4：如果特性数量已经很多（>3），可能是特殊角色，跳过
            if (pawn.story.traits.allTraits.Count > 3)
            {
                return false;
            }

            // 检查5：检查是否为特殊种族（非人类）
            if (pawn.def.defName != "Human")
            {
                return false;
            }

            // 检查6：检查是否为特殊PawnKind（如黑龙公主、特殊NPC等）
            // 通过检查PawnKindDef的defName是否包含特殊标识
            if (pawn.kindDef.defName.Contains("LBD_") || // 黑龙公主
                pawn.kindDef.defName.Contains("Miraboreasu") ||
                pawn.kindDef.defName.Contains("Special") ||
                pawn.kindDef.defName.Contains("Unique"))
            {
                return false;
            }

            // 检查7：检查Backstory是否为特殊背景
            if (childhoodBackstory != null && 
                (childhoodBackstory.defName.Contains("LBD_") || 
                 childhoodBackstory.defName.Contains("Miraboreasu")))
            {
                return false;
            }

            if (adulthoodBackstory != null && 
                (adulthoodBackstory.defName.Contains("LBD_") || 
                 adulthoodBackstory.defName.Contains("Miraboreasu")))
            {
                return false;
            }

            // 通过所有检查，确认为普通Pawn
            return true;
        }

        /// <summary>
        /// 清理孤儿 hediff 和技能：没有对应特性但由本mod添加的 hediff 和技能
        /// </summary>
        private static void CleanupOrphanedHediffsAndAbilities(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null || pawn.story?.traits == null) return;

            // 获取当前所有特性
            var currentTraitDefs = pawn.story.traits.allTraits.Select(t => t.def).ToHashSet();

            // 清理孤儿 hediff
            CleanupOrphanedHediffs(pawn, currentTraitDefs);

            // 清理孤儿技能
            CleanupOrphanedAbilities(pawn, currentTraitDefs);
        }

        /// <summary>
        /// 清理孤儿 hediff
        /// </summary>
        private static void CleanupOrphanedHediffs(Pawn pawn, HashSet<TraitDef> currentTraitDefs)
        {
            // 收集所有需要移除的 hediff
            var hediffsToRemove = new List<Hediff>();

            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                // 检查是否是本mod添加的 hediff
                var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp != null && sourceComp.sourcePawn != null && sourceComp.sourcePawn == pawn)
                {
                    // 检查这个 hediff 是否还有对应的特性
                    bool hasCorrespondingTrait = false;
                    
                    // 遍历当前所有特性，检查是否有特性会添加这个 hediff
                    // 新框架：检查是否有对应的特性扩展配置
                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        var hediffExtension = trait.def.GetModExtension<TraitHediffExtension>();
                        if (hediffExtension?.hediffApplications != null)
                        {
                            foreach (var app in hediffExtension.hediffApplications)
                            {
                                if (app.hediffDef == hediff.def)
                                {
                                    hasCorrespondingTrait = true;
                                    break;
                                }
                            }
                        }
                        if (hasCorrespondingTrait) break;
                    }

                    // 如果没有对应的特性，标记为需要移除
                    if (!hasCorrespondingTrait)
                    {
                        hediffsToRemove.Add(hediff);
                    }
                }
            }

            // 移除所有孤儿 hediff
            foreach (var hediff in hediffsToRemove)
            {
                pawn.health.RemoveHediff(hediff);
            }

            // 记录清理日志
            if (hediffsToRemove.Count > 0 && Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[特性槽位修复] 清理了 {pawn.LabelShort} 的 {hediffsToRemove.Count} 个孤儿 hediff");
            }
        }

        /// <summary>
        /// 清理孤儿技能
        /// </summary>
        private static void CleanupOrphanedAbilities(Pawn pawn, HashSet<TraitDef> currentTraitDefs)
        {
            if (pawn.abilities == null) return;

            // 获取所有由特性添加的技能
            var traitAbilityDefs = new HashSet<AbilityDef>();

            // 收集当前所有特性会添加的技能
            foreach (var trait in pawn.story.traits.allTraits)
            {
                var ext = trait.def.GetModExtension<TraitAbilityExtension>();
                if (ext?.abilities != null)
                {
                    foreach (var abilityDef in ext.abilities)
                    {
                        traitAbilityDefs.Add(abilityDef);
                    }
                }
            }

            // 检查并清理孤儿技能
            int removedCount = 0;
            var abilitiesToCheck = pawn.abilities.abilities.ToList();
            
            foreach (var ability in abilitiesToCheck)
            {
                // 检查这个技能是否由特性添加但现在没有对应特性了
                if (traitAbilityDefs.Contains(ability.def))
                {
                    // 这个技能还有对应的特性，保留
                    continue;
                }

                // 检查这个技能是否由本mod的特性添加
                // 这里需要更复杂的逻辑来追踪技能的来源
                // 暂时先记录日志
                if (Qing_Mod.Settings.ShowDebugLog)
                {
                    LogUtil.Message($"[特性槽位修复] 检测到可能的孤儿技能: {pawn.LabelShort} 的 {ability.def.defName}");
                }
            }

            if (removedCount > 0 && Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[特性槽位修复] 清理了 {pawn.LabelShort} 的 {removedCount} 个孤儿技能");
            }
        }
    }

    #endregion

    #region 共享的颜色缓存管理类

    internal static class TraitColorCache
    {
        // 缓存设置对象，避免每次都访问 Qing_Mod.Settings
        public static Qing_ModSettings cachedSettings;
        public static int lastSettingsCheckTick = -1;

        // 缓存颜色，避免重复查找
        public static Dictionary<string, Color> colorCache = [];

        // 检查并更新缓存
        public static void UpdateCache()
        {
            // 每1000刻（约16秒）更新一次缓存
            if (GenTicks.TicksGame >= lastSettingsCheckTick + 1000)
            {
                cachedSettings = Qing_Mod.Settings;
                lastSettingsCheckTick = GenTicks.TicksGame;
                // 当设置更新时，清空颜色缓存
                colorCache.Clear();
            }
        }

        // 获取特性颜色
        public static Color GetTraitColor(Trait trait)
        {
            // 快速检查设置是否有效
            if (cachedSettings == null || cachedSettings.CustomTraitColors == null || cachedSettings.CustomTraitColors.Count == 0)
            {
                return Color.clear;
            }

            // 生成颜色键
            string key = $"{trait.def.defName}_{trait.Degree}";

            // 尝试从缓存中获取颜色
            if (colorCache.TryGetValue(key, out Color color))
            {
                return color;
            }

            // 如果缓存中没有，从设置中查找
            if (!cachedSettings.CustomTraitColors.TryGetValue(key, out color))
            {
                // 如果设置中也没有，缓存为透明色（表示不需要颜色化）
                colorCache[key] = Color.clear;
                return Color.clear;
            }

            // 找到颜色，存入缓存
            colorCache[key] = color;
            return color;
        }
    }

    #endregion

    #region UI显示补丁

    /// <summary>
    /// 补丁：特性UI显示增强
    /// 为特性的鼠标悬停信息添加附加的热情、被禁用的技能和免疫的健康状态
    /// </summary>
    [HarmonyPatch(typeof(Trait), "TipString")]
    public static class Trait_TipString_Patch
    {
        /// <summary>
        /// 特性提示字符串的后置补丁
        /// </summary>
        /// <param name="__instance">特性实例</param>
        /// <param name="__result">原始提示字符串</param>
        [HarmonyPostfix]
        public static void Postfix(Trait __instance, ref string __result)
        {
            if (__instance == null)
                return;

            TraitDef traitDef = __instance.def;
            if (traitDef == null)
                return;

            // 检查设置是否启用显示
            if (Qing_Mod.Settings == null)
                return;

            // 防止重复添加：检查结果中是否已经包含我们的翻译键
            if (__result.Contains("QING_Trait_"))
                return;

            StringBuilder sb = new StringBuilder();
            sb.Append(__result);

            bool addedAnyContent = false;

            // 添加附加的热情信息
            if (Qing_Mod.Settings.ShowForcedPassions && !traitDef.forcedPassions.NullOrEmpty())
            {
                if (addedAnyContent)
                {
                    sb.AppendLine();
                }
                sb.AppendLine();
                sb.AppendLine("QING_Trait_ForcedPassions".Translate().AsTipTitle());
                
                foreach (SkillDef skillDef in traitDef.forcedPassions)
                {
                    if (skillDef != null)
                    {
                        sb.AppendLine("- " + skillDef.LabelCap);
                    }
                }
                addedAnyContent = true;
            }

            // 添加被禁用的技能信息
            if (Qing_Mod.Settings.ShowDisabledWorkTags && traitDef.disabledWorkTags != WorkTags.None)
            {
                if (addedAnyContent)
                {
                    sb.AppendLine();
                }
                sb.AppendLine();
                sb.AppendLine("QING_Trait_DisabledWorkTags".Translate().AsTipTitle());
                
                // 遍历所有可能的WorkTags值
                foreach (WorkTags workTag in Enum.GetValues(typeof(WorkTags)))
                {
                    if (workTag != WorkTags.None && traitDef.disabledWorkTags.HasFlag(workTag))
                    {
                        // 使用WorkTags的翻译键获取中文名称
                        string workTagLabel = ("WorkTag_" + workTag).Translate();
                        sb.AppendLine("- " + workTagLabel);
                    }
                }
                addedAnyContent = true;
            }

            // 添加免疫健康状态信息
            if (Qing_Mod.Settings.ShowImmuneHediffs)
            {
                var immunityExtension = traitDef.GetModExtension<TraitHediffImmunityExtension>();
                if (immunityExtension != null && immunityExtension.immuneHediffs != null && immunityExtension.immuneHediffs.Count > 0)
                {
                    if (addedAnyContent)
                    {
                        sb.AppendLine();
                    }
                    sb.AppendLine();
                    sb.AppendLine("QING_Trait_ImmuneHediffs".Translate().AsTipTitle());
                    
                    // 收集所有有效的健康状态标签
                    List<string> hediffLabels = new List<string>();
                    foreach (HediffDef hediffDef in immunityExtension.immuneHediffs)
                    {
                        if (hediffDef != null)
                        {
                            hediffLabels.Add(hediffDef.LabelCap);
                        }
                    }
                    
                    // 用顿号连接并单行显示
                    if (hediffLabels.Count > 0)
                    {
                        sb.AppendLine("- " + string.Join("、", hediffLabels));
                    }
                }
            }

            __result = sb.ToString();
        }
    }

    #endregion

    #region 调试工具快捷键处理

    /// <summary>
    /// 补丁：在游戏初始化完成后注册调试快捷键处理
    /// </summary>
    public static class DebugKeyHandler_Patch
    {
        public static void Postfix()
        {
            // 在游戏初始化完成后，添加调试快捷键处理
            Current.Game?.components.Add(new Storytellers.DebugKeyHandler(Current.Game));
        }
    }

    #endregion
}
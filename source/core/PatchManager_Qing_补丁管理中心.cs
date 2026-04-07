using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using Verse;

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

        // 注册事件计数器补丁
        HediffComp_QING_EventCounter.RegisterPatch(harmony);

        // 注册颜色相关补丁 - 只在强制染色开启时应用
        RegisterColorPatches(harmony);

        // 注册特性排序补丁
        TraitSortingPatch.Initialize(harmony);

        // 初始化苦难点事件监听器 - 现在由 GameComponent_QingMing 管理
        // 不再需要在这里初始化，因为 GameComponent_QingMing 会在游戏运行时初始化
    }

    /// <summary>
    /// 注册颜色相关补丁
    /// </summary>
    private static void RegisterColorPatches(Harmony harmony)
    {
        try
        {
            // 关键修复：在游戏初始化阶段，如果Settings为null，跳过颜色补丁注册
            // 防止UsefulMarks等mod在静态构造函数中访问时补丁已注册但Settings为null
            if (Qing_Mod.Settings == null)
            {
                Log.Message("[QING_Traits] Settings未初始化，跳过颜色补丁注册");
                return;
            }
            
            // 检查是否启用了强制染色
            if (!Qing_Mod.Settings.ForceColorOverride)
            {
                Log.Message("[QING_Traits] 强制染色未启用，跳过颜色补丁注册");
                return;
            }

            Log.Message("[QING_Traits] 强制染色已启用，注册颜色补丁");

            // 注册 Trait.Label 补丁
            harmony.Patch(
                AccessTools.Property(typeof(Trait), "Label").GetGetMethod(),
                postfix: new HarmonyMethod(typeof(Trait_Label_Patch), nameof(Trait_Label_Patch.Postfix))
            );

            // 注册 Trait.LabelCap 补丁
            harmony.Patch(
                AccessTools.Property(typeof(Trait), "LabelCap").GetGetMethod(),
                postfix: new HarmonyMethod(typeof(Trait_LabelCap_Patch), nameof(Trait_LabelCap_Patch.Postfix))
            );

            // 注册 TraitDegreeData.LabelCap 补丁
            harmony.Patch(
                AccessTools.Property(typeof(TraitDegreeData), "LabelCap").GetGetMethod(),
                postfix: new HarmonyMethod(typeof(TraitDegreeData_LabelCap_Patch), nameof(TraitDegreeData_LabelCap_Patch.Postfix))
            );
        }
        catch (Exception ex)
        {
            Log.Error($"[QING_Traits] 颜色补丁注册失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 运行时重新应用颜色补丁（用于设置变更时）
    /// </summary>
    public static void ReapplyColorPatches()
    {
        try
        {
            Harmony harmony = new("Q.M.Patch");

            // 先移除所有颜色补丁
            harmony.Unpatch(
                AccessTools.Property(typeof(Trait), "Label").GetGetMethod(),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Property(typeof(Trait), "LabelCap").GetGetMethod(),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Property(typeof(TraitDegreeData), "LabelCap").GetGetMethod(),
                HarmonyPatchType.Postfix,
                harmony.Id
            );

            // 重新注册颜色补丁
            RegisterColorPatches(harmony);

            Log.Message("[QING_Traits] 颜色补丁已重新应用");
        }
        catch (Exception ex)
        {
            Log.Error($"[QING_Traits] 重新应用颜色补丁失败: {ex.Message}");
        }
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
        /// 后置补丁：当特性成功添加后立即触发事件
        /// </summary>
        [HarmonyPostfix]
        public static void GainTrait_Post(Trait trait, Pawn ___pawn, List<Trait> ___allTraits)
        {
            _ = ___allTraits;
            if (___pawn == null) return;

            // 关键修复：在剧本编辑器等非游戏运行状态下，跳过事件触发
            // 避免在角色未完全初始化时访问健康状态、技能等系统导致空引用异常
            if (Current.ProgramState != ProgramState.Playing) return;

            // 触发特性添加事件
            if (Qing_EventManager.Instance != null)
            {
                Qing_EventManager.Instance.TriggerEvent(new TraitAddedEvent(___pawn, trait));
            }
        }
    }

    /// <summary>
    /// 补丁：拦截特性的移除
    /// </summary>
    [HarmonyPatch(typeof(TraitSet), nameof(TraitSet.RemoveTrait))]
    public static class TraitSet_RemoveTrait_Patch
    {
        /// <summary>
        /// 后置补丁：当特性移除后，触发事件
        /// </summary>
        [HarmonyPostfix]
        public static void RemoveTrait_Post(Trait trait, Pawn ___pawn)
        {
            if (___pawn == null) return;

            // 关键修复：在剧本编辑器等非游戏运行状态下，跳过事件触发
            if (Current.ProgramState != ProgramState.Playing) return;

            // 触发特性移除事件
            if (Qing_EventManager.Instance != null)
            {
                Qing_EventManager.Instance.TriggerEvent(new TraitRemovedEvent(___pawn, trait));
            }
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
        /// 前置补丁：在小人断气的一瞬间触发事件
        /// </summary>
        [HarmonyPrefix]
        public static void Kill_Pre(Pawn __instance, DamageInfo? dinfo)
        {
            if (__instance == null || Current.ProgramState != ProgramState.Playing) return;

            // 触发殖民者死亡事件
            Pawn killer = null;
            if (dinfo.HasValue && dinfo.Value.Instigator is Pawn instigator)
            {
                killer = instigator;
            }
            
            if (Qing_EventManager.Instance != null)
            {
                Qing_EventManager.Instance.TriggerEvent(new PawnKilledEvent(__instance, dinfo, killer));
            }
        }

        /// <summary>
        /// 后置补丁：在小人死亡完成后进行处理
        /// </summary>
        [HarmonyPostfix]
        public static void Kill_Post(Pawn __instance, DamageInfo? dinfo)
        {
            // 事件已在前置补丁中触发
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

            // 触发殖民者复活事件
            if (Qing_EventManager.Instance != null)
            {
                Qing_EventManager.Instance.TriggerEvent(new PawnResurrectedEvent(___pawn));
            }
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
            
            // 关键修复：只在游戏进入 Playing 状态后才处理健康状态
            // 避免在地图生成阶段（如派系领袖生成）时出现空引用异常
            if (__instance == null || __instance.Dead || __instance.Destroyed)
            {
                return;
            }
            
            // 只在游戏进入 Playing 状态后处理
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }
            
            // 确保角色有基本的初始化（health、story等）
            if (__instance.health == null || __instance.story == null)
            {
                return;
            }
            
            // 注册Pawn到健康状态管理器
            GameComponent_HediffExtension.RegisterPawn(__instance);
            
            // 触发即时检查，确保健康状态立即应用
            var manager = GameComponent_HediffExtension.GetManager();
            if (manager != null && manager.RuntimeInstances != null)
            {
                var instances = manager.RuntimeInstances.Where(ri => ri != null && ri.pawn == __instance).ToList();
                foreach (var instance in instances)
                {
                    instance?.Tick(true);
                }
            }
            
            // 清理孤儿技能
            TraitAbilityUtility.CleanupOrphanedAbilities(__instance);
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
    /// 注意：此补丁不使用 [HarmonyPatch] 特性，通过 RegisterColorPatches 手动注册
    /// </summary>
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
    /// 注意：此补丁不使用 [HarmonyPatch] 特性，通过 RegisterColorPatches 手动注册
    /// 
    /// 性能优化：
    /// 1. 基于对象哈希的永久缓存，避免重复 StripTags + Colorize
    /// 2. 设置状态缓存，减少每帧属性访问
    /// </summary>
    public static class Trait_LabelCap_Patch
    {
        // 最终结果缓存：对象哈希 -> 着色后的完整字符串
        private static readonly Dictionary<int, string> labelFinalCache = [];
        
        // 设置状态缓存
        private static bool cachedForceColor = false;
        private static int lastSettingsCheckTick = 0;

        public static void Postfix(Trait __instance, ref string __result)
        {
            // 关键修复：在游戏初始化阶段，如果Settings为null，直接返回
            // 防止UsefulMarks等mod在初始化阶段访问时抛出NullReferenceException
            if (Qing_Mod.Settings == null)
                return;
            
            // 每60tick更新一次设置缓存（安全访问TickManager，防止主菜单设置页面崩溃）
            if (Find.TickManager != null && Find.TickManager.TicksGame - lastSettingsCheckTick > 60)
            {
                cachedForceColor = Qing_Mod.Settings?.ForceColorOverride == true;
                lastSettingsCheckTick = Find.TickManager.TicksGame;
                if (!cachedForceColor) labelFinalCache.Clear();
            }

            if (!cachedForceColor) return;

            // 基于对象引用的快速查找键
            int objHash = RuntimeHelpers.GetHashCode(__instance);

            // 快速路径：从缓存获取最终结果
            if (labelFinalCache.TryGetValue(objHash, out string finalResult))
            {
                __result = finalResult;
                return;
            }

            // 获取颜色并应用
            Color color = TraitColorCache.GetTraitColor(__instance);
            
            if (color != Color.clear)
            {
                string colored = __result.StripTags().Colorize(color);
                labelFinalCache[objHash] = colored;
                __result = colored;
            }
        }
    }

    /// <summary>
    /// 补丁：TraitDegreeData.LabelCap 属性颜色修改
    /// 用于支持 Character Editor 等直接访问 TraitDegreeData.LabelCap 的模组
    /// 注意：此补丁不使用 [HarmonyPatch] 特性，通过 RegisterColorPatches 手动注册
    /// 
    /// 性能优化说明：
    /// 1. 使用静态字典缓存 degreeData -> TraitDef 映射，避免 O(n×m) 遍历
    /// 2. 缓存着色后的最终结果，避免重复的 StripTags + Colorize 操作
    /// 3. 快速路径：如果 __result 已包含颜色标签且匹配缓存，直接返回
    /// </summary>
    public static class TraitDegreeData_LabelCap_Patch
    {
        // 最终结果缓存：对象哈希 -> 着色后的完整字符串
        private static readonly Dictionary<int, string> degreeLabelFinalCache = [];
        
        // TraitDegreeData -> TraitDef 映射缓存（避免每次调用都遍历所有Def）
        private static readonly Dictionary<TraitDegreeData, TraitDef> degreeDataToTraitDefCache = [];
        private static bool degreeDataCacheInitialized = false;

        // 设置状态缓存（减少每帧属性访问）
        private static bool cachedForceColor = false;
        private static int lastSettingsCheckTick = 0;

        public static void Postfix(TraitDegreeData __instance, ref string __result)
        {
            // 关键修复：在游戏初始化阶段，如果Settings为null，直接返回
            // 防止UsefulMarks等mod在初始化阶段访问时抛出NullReferenceException
            if (Qing_Mod.Settings == null)
                return;
            
            // 关键修复：在剧本编辑器等非游戏运行状态下，直接返回
            // 避免在非游戏状态下访问可能为 null 的游戏对象
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }
            
            // 每60tick更新一次设置缓存（安全访问TickManager，防止主菜单设置页面崩溃）
            if (Find.TickManager != null && Find.TickManager.TicksGame - lastSettingsCheckTick > 60)
            {
                cachedForceColor = Qing_Mod.Settings?.ForceColorOverride == true;
                lastSettingsCheckTick = Find.TickManager.TicksGame;
                // 设置变更时清空缓存
                if (!cachedForceColor) degreeLabelFinalCache.Clear();
            }

            // 快速返回：如果强制染色关闭
            if (!cachedForceColor) return;

            // 生成快速查找键（基于对象引用，稳定唯一）
            int objHash = RuntimeHelpers.GetHashCode(__instance);

            // 快速路径1：从最终结果缓存获取（O(1)，完全跳过后续逻辑）
            if (degreeLabelFinalCache.TryGetValue(objHash, out string finalResult))
            {
                __result = finalResult;
                return;
            }

            // 初始化映射缓存（只执行一次）
            if (!degreeDataCacheInitialized) InitializeDegreeDataCache();
            
            if (!degreeDataToTraitDefCache.TryGetValue(__instance, out TraitDef traitDef)) return;

            // 获取目标颜色
            Color color = GetTargetColor(traitDef.defName, __instance.degree);

            // 应用颜色并缓存
            if (color != Color.clear)
            {
                string colored = __result.StripTags().Colorize(color);
                degreeLabelFinalCache[objHash] = colored;
                __result = colored;
            }
        }

        /// <summary>
        /// 获取特性的目标颜色（内联方法避免方法调用开销）
        /// </summary>
        private static Color GetTargetColor(string defName, int degree)
        {
            string colorKey = $"{defName}_{degree}";

            // 优先级1：用户自定义颜色（添加空值检查）
            // 修复UsefulMarks兼容性问题：在游戏初始化阶段Qing_Mod.Settings可能为null
            if (Qing_Mod.Settings != null)
            {
                var customColors = Qing_Mod.Settings.CustomTraitColors;
                if (customColors != null && customColors.TryGetValue(colorKey, out Color customColor))
                    return customColor;
            }

            // 优先级2：稀有度颜色
            TraitRaritySystem.RarityType rarity = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(
                DefDatabase<TraitDef>.GetNamedSilentFail(defName), degree);
            
            if (rarity != TraitRaritySystem.RarityType.Unset)
            {
                var rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity);
                return rarityDef?.GetColor() ?? Color.clear;
            }

            return Color.clear;
        }

        /// <summary>
        /// 初始化 TraitDegreeData -> TraitDef 映射缓存
        /// </summary>
        private static void InitializeDegreeDataCache()
        {
            degreeDataToTraitDefCache.Clear();
            
            // 防御性检查：确保Def数据库已加载
            // 防止在游戏初始化阶段DefDatabase<TraitDef>.AllDefs为空或未完全加载
            if (!DefDatabase<TraitDef>.AllDefs.Any())
            {
                degreeDataCacheInitialized = false; // 标记为未初始化，下次再尝试
                return;
            }
            
            foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefs)
            {
                if (traitDef?.degreeDatas == null) continue;
                
                foreach (TraitDegreeData data in traitDef.degreeDatas)
                {
                    if (data != null && !degreeDataToTraitDefCache.ContainsKey(data))
                        degreeDataToTraitDefCache[data] = traitDef;
                }
            }
            
            degreeDataCacheInitialized = true;
        }

        /// <summary>
        /// 清除特性标签颜色缓存
        /// 当颜色设置变更时调用
        /// </summary>
        public static void ClearColorCache()
        {
            degreeLabelFinalCache.Clear();
        }
    }

    #endregion

    #region 特性槽位修复补丁

    /// <summary>
    /// 补丁：特性槽位修复与增强
    /// 整合了年龄分段管理和概率系统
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

            // 关键修复：只处理普通Pawn，任何特殊情况都跳过
            // 避免影响其他mod的特殊特性添加方式（如黑龙公主、Alien Races等）
            if (!IsNormalPawn(pawn))
            {
                return;
            }

            // 获取Pawn的生物年龄（年）
            int age = pawn.ageTracker.AgeBiologicalYears;
            bool biotechActive = ModsConfig.BiotechActive;
            
            // 年龄分段处理
            bool isBaby = age < 1;
            bool isChild = age >= 1 && age < 13;
            bool isAdult = age >= 13;
            
            // 检查是否需要移除所有特性（针对婴儿和儿童）
            if (biotechActive)
            {
                if (isBaby && Qing_Mod.Settings.NoTraitsForBabies)
                {
                    pawn.story.traits.allTraits.Clear();
                    return;
                }
                if (isChild && Qing_Mod.Settings.NoTraitsForChildren)
                {
                    pawn.story.traits.allTraits.Clear();
                    return;
                }
            }

            // 分类特性：特殊特性（保留）和普通特性（可调整）
            List<Trait> specialTraits = new List<Trait>();
            List<Trait> regularTraits = new List<Trait>();
            
            foreach (Trait trait in pawn.story.traits.allTraits)
            {
                bool isSpecial = false;
                
                // 1. 基因来源特性
                if (trait.sourceGene != null)
                {
                    isSpecial = true;
                }
                
                // 2. 性取向特性
                if (!isSpecial && trait.def != null && SexualityTraitDefNames.Contains(trait.def.defName))
                {
                    isSpecial = true;
                }
                
                // 3. 背景强制特性
                if (!isSpecial)
                {
                    // 检查童年背景
                    if (pawn.story.Childhood != null && pawn.story.Childhood.forcedTraits != null)
                    {
                        foreach (BackstoryTrait backstoryTrait in pawn.story.Childhood.forcedTraits)
                        {
                            if (backstoryTrait.def == trait.def && (backstoryTrait.degree == 0 || backstoryTrait.degree == trait.Degree))
                            {
                                isSpecial = true;
                                break;
                            }
                        }
                    }
                    
                    // 检查成年背景
                    if (!isSpecial && pawn.story.Adulthood != null && pawn.story.Adulthood.forcedTraits != null)
                    {
                        foreach (BackstoryTrait backstoryTrait in pawn.story.Adulthood.forcedTraits)
                        {
                            if (backstoryTrait.def == trait.def && (backstoryTrait.degree == 0 || backstoryTrait.degree == trait.Degree))
                            {
                                isSpecial = true;
                                break;
                            }
                        }
                    }
                }
                
                // 分类存储
                if (isSpecial)
                {
                    specialTraits.Add(trait);
                }
                else
                {
                    regularTraits.Add(trait);
                }
            }
            
            // 移除所有普通特性，稍后重新生成
            foreach (Trait trait in regularTraits)
            {
                pawn.story.traits.allTraits.Remove(trait);
            }
            
            // 计算目标特性数量
            int targetTraits = Qing_Mod.Settings.PickTraitCount(age);
            
            // 调整特殊特性数量（如果超过目标）
            int specialCount = specialTraits.Count;
            if (specialCount > targetTraits)
            {
                // 只移除非基因来源的特殊特性
                int toRemove = specialCount - targetTraits;
                for (int i = specialTraits.Count - 1; i >= 0 && toRemove > 0; i--)
                {
                    Trait trait = specialTraits[i];
                    if (trait.sourceGene == null)
                    {
                        pawn.story.traits.allTraits.Remove(trait);
                        specialTraits.RemoveAt(i);
                        toRemove--;
                    }
                }
            }
            
            // 计算需要生成的普通特性数量
            int neededTraits = targetTraits - specialTraits.Count;
            
            // 关键修复：在添加新特性之前，先清理可能被挤掉的特性对应的 hediff 和技能
            CleanupOrphanedHediffsAndAbilities(pawn);
            
            // 安全生成新特性（最多尝试500次，防止无限循环）
            if (neededTraits > 0)
            {
                int attempts = 0;
                while (neededTraits > 0 && attempts < 500)
                {
                    List<Trait> newTraits = PawnGenerator.GenerateTraitsFor(pawn, 1, request, true);
                    if (newTraits != null && newTraits.Count > 0)
                    {
                        Trait newTrait = newTraits[0];
                        
                        // 检查是否已存在该特性
                        bool exists = false;
                        foreach (Trait existingTrait in pawn.story.traits.allTraits)
                        {
                            if (existingTrait.def == newTrait.def && existingTrait.Degree == newTrait.Degree)
                            {
                                exists = true;
                                break;
                            }
                        }
                        
                        if (!exists)
                        {
                            pawn.story.traits.GainTrait(newTrait, false);
                            neededTraits--;
                        }
                    }
                    attempts++;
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
            // 调用公共的清理方法，确保逻辑一致性
            TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
        }
        
        // 性取向特性定义名称集合
        private static readonly HashSet<string> SexualityTraitDefNames = new HashSet<string>
        {
            "Gay",
            "Bisexual",
            "Asexual",
            "Straight",
            "HeteroAce",
            "HomoAce",
            "BiAce",
            "Faithful",
            "Philanderer"
        };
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
            if (cachedSettings == null)
            {
                return Color.clear;
            }

            // 如果关闭了强制染色覆盖，直接返回透明色
            // 让其他模组（如 Trait Rarity Colors）的颜色生效
            if (!cachedSettings.ForceColorOverride)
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

            // 优先级1：先检查用户自定义颜色
            if (cachedSettings.CustomTraitColors != null && cachedSettings.CustomTraitColors.TryGetValue(key, out color))
            {
                colorCache[key] = color;
                return color;
            }

            // 优先级2：使用稀有度颜色
            TraitRaritySystem.RarityType rarityType = TraitRaritySystem.TraitColorLoader.GetTraitRarityType(trait.def, trait.Degree);
            
            // 如果稀有度不是Unset，获取对应的颜色
            if (rarityType != TraitRaritySystem.RarityType.Unset)
            {
                TraitRaritySystem.TraitRarityDef rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarityType);
                if (rarityDef != null)
                {
                    color = rarityDef.GetColor();
                    colorCache[key] = color;
                    return color;
                }
            }

            // 如果都没有找到，缓存为透明色
            colorCache[key] = Color.clear;
            return Color.clear;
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
                sb.AppendLine();
                sb.AppendLine();
                sb.AppendLine("QING_Trait_ForcedPassions".Translate().AsTipTitle());

                foreach (SkillDef skillDef in traitDef.forcedPassions)
                {
                    if (skillDef != null)
                    {
                        sb.AppendLine(" - " + skillDef.LabelCap);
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
                else
                {
                    sb.AppendLine();
                    sb.AppendLine();
                }
                sb.AppendLine("QING_Trait_DisabledWorkTags".Translate().AsTipTitle());

                // 遍历所有可能的WorkTags值
                foreach (WorkTags workTag in Enum.GetValues(typeof(WorkTags)))
                {
                    if (workTag != WorkTags.None && traitDef.disabledWorkTags.HasFlag(workTag))
                    {
                        // 使用WorkTags的翻译键获取中文名称
                        string workTagLabel = ("WorkTag_" + workTag).Translate();
                        sb.AppendLine(" - " + workTagLabel);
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
                    else
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                    }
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

                    // 用顿号连接并单行显示，前面加上" - "
                    if (hediffLabels.Count > 0)
                    {
                        sb.AppendLine(" - " + string.Join("、", hediffLabels));
                    }
                }
            }

            // 添加互斥特性信息
            if (Qing_Mod.Settings.ShowConflictingTraits && traitDef.conflictingTraits != null && traitDef.conflictingTraits.Count > 0)
            {
                if (addedAnyContent)
                {
                    sb.AppendLine();
                }
                else
                {
                    sb.AppendLine();
                    sb.AppendLine();
                }
                sb.AppendLine("QING_Trait_ConflictingTraits".Translate().AsTipTitle());

                // 收集所有有效的互斥特性标签
                List<string> conflictingLabels = new List<string>();
                foreach (TraitDef conflictingDef in traitDef.conflictingTraits)
                {
                    if (conflictingDef != null)
                    {
                        // 尝试获取第一个degree的标签
                        if (conflictingDef.degreeDatas != null && conflictingDef.degreeDatas.Count > 0)
                        {
                            string label = conflictingDef.degreeDatas[0].LabelCap;
                            if (!string.IsNullOrEmpty(label))
                            {
                                conflictingLabels.Add(label);
                                continue;
                            }
                        }

                        // 如果degree标签为空，使用特性定义的标签
                        string traitLabel = conflictingDef.LabelCap;

                        // 如果特性标签也为空，使用defName
                        if (string.IsNullOrEmpty(traitLabel))
                        {
                            traitLabel = conflictingDef.defName;
                        }

                        if (!string.IsNullOrEmpty(traitLabel))
                        {
                            conflictingLabels.Add(traitLabel);
                        }
                    }
                }

                // 用顿号连接并单行显示，前面加上" - "
                if (conflictingLabels.Count > 0)
                {
                    sb.AppendLine(" - " + string.Join("、", conflictingLabels));
                }
            }

            __result = sb.ToString();
        }
    }

    #endregion

    #region 调试工具快捷键处理

    /// <summary>
    /// 补丁：在游戏初始化完成后注册调试快捷键处理
    /// 注意：此功能已迁移到 QING_Storytellers 项目
    /// </summary>
    public static class DebugKeyHandler_Patch
    {
        public static void Postfix()
        {
            // 在游戏初始化完成后，添加调试快捷键处理
            // 此功能已迁移到 QING_Storytellers 项目
            // Current.Game?.components.Add(new Storytellers.DebugKeyHandler(Current.Game));
        }
    }

    #endregion

    #region 通用事件系统

    /// <summary>
    /// 通用事件系统 - 提供游戏底层事件拦截点
    /// 允许其他模块注册回调，实现事件驱动的功能扩展
    /// </summary>
    public static class Qing_EventSystem
    {
        #region 心情系统事件

        /// <summary>
        /// 心情值计算事件
        /// 参数：pawn - 角色, thought - 思考实例, moodOffset - 心情值
        /// 返回值：修改后的心情值（如果返回null则使用原值）
        /// </summary>
        public static event Func<Pawn, Thought, float, float?> OnMoodOffsetCalculated;

        /// <summary>
        /// 触发心情值计算事件
        /// </summary>
        public static float? TriggerMoodOffsetCalculated(Pawn pawn, Thought thought, float moodOffset)
        {
            if (OnMoodOffsetCalculated == null)
                return null;

            float? result = moodOffset;
            foreach (var handler in OnMoodOffsetCalculated.GetInvocationList())
            {
                try
                {
                    var handlerFunc = (Func<Pawn, Thought, float, float?>)handler;
                    result = handlerFunc(pawn, thought, result ?? moodOffset);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] 心情值计算事件处理错误: {ex}");
                }
            }
            return result;
        }

        #endregion

        #region ThoughtWorker事件

        /// <summary>
        /// ThoughtWorker计算事件
        /// 参数：worker - ThoughtWorker实例, pawn - 角色
        /// 返回值：计算后的ThoughtState（如果返回null则使用原值）
        /// </summary>
        public static event Func<ThoughtWorker, Pawn, ThoughtState?> OnThoughtWorkerCalculate;

        /// <summary>
        /// 触发ThoughtWorker计算事件
        /// </summary>
        public static ThoughtState? TriggerThoughtWorkerCalculate(ThoughtWorker worker, Pawn pawn)
        {
            if (OnThoughtWorkerCalculate == null)
                return null;

            ThoughtState? result = null;
            foreach (var handler in OnThoughtWorkerCalculate.GetInvocationList())
            {
                try
                {
                    var handlerFunc = (Func<ThoughtWorker, Pawn, ThoughtState?>)handler;
                    result = handlerFunc(worker, pawn);
                    if (result != null && result.Value.Active)
                    {
                        return result;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] ThoughtWorker计算事件处理错误: {ex}");
                }
            }
            return result;
        }

        #endregion

        #region 事件执行事件

        /// <summary>
        /// 事件执行后事件
        /// 参数：worker - IncidentWorker实例, parms - 事件参数, success - 是否成功执行
        /// </summary>
        public static event Action<IncidentWorker, IncidentParms, bool> OnIncidentExecuted;

        /// <summary>
        /// 触发事件执行后事件
        /// </summary>
        public static void TriggerIncidentExecuted(IncidentWorker worker, IncidentParms parms, bool success)
        {
            if (OnIncidentExecuted == null)
                return;

            foreach (var handler in OnIncidentExecuted.GetInvocationList())
            {
                try
                {
                    var handlerAction = (Action<IncidentWorker, IncidentParms, bool>)handler;
                    handlerAction(worker, parms, success);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] 事件执行后事件处理错误: {ex}");
                }
            }
        }

        #endregion

        #region 技能UI事件

        /// <summary>
        /// 技能描述构建事件
        /// 参数：skill - 技能记录, description - 描述字符串构建器
        /// </summary>
        public static event Action<SkillRecord, StringBuilder> OnSkillDescriptionBuilding;

        /// <summary>
        /// 触发技能描述构建事件
        /// </summary>
        public static void TriggerSkillDescriptionBuilding(SkillRecord skill, StringBuilder description)
        {
            if (OnSkillDescriptionBuilding == null)
                return;

            foreach (var handler in OnSkillDescriptionBuilding.GetInvocationList())
            {
                try
                {
                    var handlerAction = (Action<SkillRecord, StringBuilder>)handler;
                    handlerAction(skill, description);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] 技能描述构建事件处理错误: {ex}");
                }
            }
        }

        #endregion

        #region 技能遗忘事件

        /// <summary>
        /// 技能遗忘速度计算事件
        /// 参数：skill - 技能记录, forgetRate - 原始遗忘速度
        /// 返回值：修改后的遗忘速度（如果返回null则使用原值）
        /// </summary>
        public static event Func<SkillRecord, float, float?> OnSkillForgetRateCalculated;

        /// <summary>
        /// 触发技能遗忘速度计算事件
        /// </summary>
        public static float? TriggerSkillForgetRateCalculated(SkillRecord skill, float forgetRate)
        {
            if (OnSkillForgetRateCalculated == null)
                return null;

            float? result = forgetRate;
            foreach (var handler in OnSkillForgetRateCalculated.GetInvocationList())
            {
                try
                {
                    var handlerFunc = (Func<SkillRecord, float, float?>)handler;
                    result = handlerFunc(skill, result ?? forgetRate);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] 技能遗忘速度计算事件处理错误: {ex}");
                }
            }
            return result;
        }

        #endregion

        #region Hediff添加事件

        /// <summary>
        /// Hediff添加前事件
        /// 参数：pawn - 角色, hediff - 要添加的Hediff
        /// 返回值：true-允许添加, false-阻止添加
        /// </summary>
        public static event Func<Pawn, Hediff, bool> OnHediffAdding;

        /// <summary>
        /// 触发Hediff添加前事件
        /// </summary>
        public static bool TriggerHediffAdding(Pawn pawn, Hediff hediff)
        {
            if (OnHediffAdding == null)
                return true;

            bool allow = true;
            foreach (var handler in OnHediffAdding.GetInvocationList())
            {
                try
                {
                    var handlerFunc = (Func<Pawn, Hediff, bool>)handler;
                    allow = handlerFunc(pawn, hediff) && allow;
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] Hediff添加前事件处理错误: {ex}");
                }
            }
            return allow;
        }

        #endregion

        #region 任务结束事件

        /// <summary>
        /// 任务结束事件
        /// 参数：quest - 任务实例, outcome - 任务结果
        /// </summary>
        public static event Action<Quest, QuestEndOutcome> OnQuestEnd;

        /// <summary>
        /// 触发任务结束事件
        /// </summary>
        public static void TriggerQuestEnd(Quest quest, QuestEndOutcome outcome)
        {
            if (OnQuestEnd == null)
                return;

            foreach (var handler in OnQuestEnd.GetInvocationList())
            {
                try
                {
                    var handlerAction = (Action<Quest, QuestEndOutcome>)handler;
                    handlerAction(quest, outcome);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_EventSystem] 任务结束事件处理错误: {ex}");
                }
            }
        }

        #endregion
    }

    #endregion

    #region 通用拦截器实现

    /// <summary>
    /// 拦截器：心情值计算
    /// </summary>
    [HarmonyPatch(typeof(Thought), nameof(Thought.MoodOffset))]
    public static class Patch_Thought_MoodOffset
    {
        [HarmonyPostfix]
        public static void Postfix(Thought __instance, ref float __result)
        {
            if (__result == 0f)
                return;

            Pawn pawn = __instance.pawn;
            if (pawn == null)
                return;

            float? modifiedOffset = Qing_EventSystem.TriggerMoodOffsetCalculated(pawn, __instance, __result);
            if (modifiedOffset.HasValue)
            {
                __result = modifiedOffset.Value;
            }
        }
    }

    /// <summary>
    /// 拦截器：ThoughtWorker计算
    /// </summary>
    [HarmonyPatch(typeof(ThoughtWorker_PsychicDrone), "CurrentStateInternal")]
    public static class Patch_ThoughtWorker_PsychicDrone
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn p, ref ThoughtState __result)
        {
            if (p == null)
                return true;

            ThoughtState? state = Qing_EventSystem.TriggerThoughtWorkerCalculate(new ThoughtWorker_PsychicDrone(), p);
            if (state != null)
            {
                __result = state.Value;
                return false;
            }
            return true;
        }
    }

    /// <summary>
    /// 拦截器：事件执行
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute))]
    public static class Patch_IncidentWorker_TryExecute
    {
        [HarmonyPostfix]
        public static void Postfix(IncidentWorker __instance, IncidentParms parms, ref bool __result)
        {
            Qing_EventSystem.TriggerIncidentExecuted(__instance, parms, __result);
        }
    }

    /// <summary>
    /// 拦截器：技能描述构建
    /// </summary>
    [HarmonyPatch(typeof(SkillUI), "GetSkillDescription")]
    public static class Patch_SkillUI_GetSkillDescription
    {
        [HarmonyPostfix]
        public static void Postfix(SkillRecord sk, ref string __result)
        {
            if (sk == null)
                return;

            StringBuilder sb = new StringBuilder(__result);
            Qing_EventSystem.TriggerSkillDescriptionBuilding(sk, sb);
            __result = sb.ToString();
        }
    }

    /// <summary>
    /// 拦截器：技能遗忘速度
    /// </summary>
    [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Interval))]
    public static class Patch_SkillRecord_Interval
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codeInstructions = instructions.ToList();
            bool foundStloc0 = false;

            MethodInfo triggerMethod = typeof(Qing_EventSystem).GetMethod("TriggerSkillForgetRateCalculated", BindingFlags.Public | BindingFlags.Static);
            MethodInfo applyMethod = typeof(Patch_SkillRecord_Interval).GetMethod("ApplyForgetRate", BindingFlags.Public | BindingFlags.Static);

            for (int i = 0; i < codeInstructions.Count; i++)
            {
                CodeInstruction instruction = codeInstructions[i];
                yield return instruction;

                if (!foundStloc0 && instruction.opcode == OpCodes.Stloc_0)
                {
                    foundStloc0 = true;
                    yield return new CodeInstruction(OpCodes.Ldloc_0);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldloc_0);
                    yield return new CodeInstruction(OpCodes.Call, triggerMethod);
                    yield return new CodeInstruction(OpCodes.Call, applyMethod);
                    yield return new CodeInstruction(OpCodes.Stloc_0);
                }
            }
        }

        public static float ApplyForgetRate(float original, float? modified)
        {
            return modified ?? original;
        }
    }

    /// <summary>
    /// 拦截器：Hediff添加
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), "AddHediff",
    [
        typeof(Hediff),
        typeof(BodyPartRecord),
        typeof(DamageInfo?),
        typeof(DamageWorker.DamageResult)
    ])]
    public static class Patch_Pawn_HealthTracker_AddHediff
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            if (__instance == null || hediff == null)
                return true;

            Pawn pawn = Traverse.Create(__instance).Field("pawn").GetValue<Pawn>();
            if (pawn == null)
                return true;

            return Qing_EventSystem.TriggerHediffAdding(pawn, hediff);
        }
    }

    /// <summary>
    /// 拦截器：任务结束
    /// </summary>
    [HarmonyPatch(typeof(Quest), nameof(Quest.End))]
    public static class Patch_Quest_End
    {
        [HarmonyPostfix]
        public static void Postfix(Quest __instance, QuestEndOutcome outcome)
        {
            if (__instance == null)
                return;

            Qing_EventSystem.TriggerQuestEnd(__instance, outcome);
        }
    }

    #endregion
}
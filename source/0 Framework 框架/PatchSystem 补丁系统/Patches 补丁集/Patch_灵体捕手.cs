using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using QING_Traits.Utilities;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    [HarmonyPatch(typeof(PawnDiedOrDownedThoughtsUtility), "GetThoughts")]
    [QingPatchOwner("Trait")]
    internal static class Patch_PawnDiedOrDownedThoughtsUtility_GetThoughts
    {
        // 缓存特性定义 - 设置为只读
        private static readonly TraitDef ltbsTraitDef;
        private static readonly ThoughtDef killedEntityThoughtDef;

        // 静态构造函数初始化缓存
        static Patch_PawnDiedOrDownedThoughtsUtility_GetThoughts()
        {
            ltbsTraitDef = DefDatabase<TraitDef>.GetNamed("QING_LTBS", false);
            killedEntityThoughtDef = DefDatabase<ThoughtDef>.GetNamed("QING_LTBS_KilledEntity", false);
        }

        [HarmonyPostfix]
        public static void Postfix(Pawn victim, DamageInfo? dinfo, PawnDiedOrDownedThoughtsKind thoughtsKind, List<IndividualThoughtToAdd> outIndividualThoughts, List<ThoughtToAddToAll> outAllColonistsThoughts)
        {
            _ = outAllColonistsThoughts;
            // 快速检查特性是否存在
            if (ltbsTraitDef == null || killedEntityThoughtDef == null)
            {
                return;
            }

            // 检查是否是死亡事件
            if (thoughtsKind != PawnDiedOrDownedThoughtsKind.Died || PawnGenerator.IsBeingGenerated(victim))
            {
                return;
            }

            // 检查是否有击杀者 - 使用模式匹配
            if (dinfo?.Instigator is not Pawn killer || killer.Dead || killer.needs?.mood == null || killer.story == null)
            {
                return;
            }

            // 检查击杀者是否拥有灵体捕手特性（使用缓存系统优化）
            if (!QING_TraitCache.HasTrait(killer, "QING_LTBS"))
            {
                return;
            }

            // 检查被击杀者是否是异常实体
            if (!ModDetectionUtility.IsAnomalyActive || (!victim.RaceProps.IsAnomalyEntity && !victim.IsMutant))
            {
                return;
            }

            // 添加击杀实体的心情
            outIndividualThoughts.Add(new IndividualThoughtToAdd(killedEntityThoughtDef, killer, null, 1f, 1f));
        }
    }

    // ───────────────────────── 2026-11 合并说明 ─────────────────────────
    // 原 Patch_Pawn_HealthTracker_AddHediff_LTBS 与本类挂钩的是同一个目标方法、同一重载
    // （Pawn_HealthTracker.AddHediff / Hediff+BodyPartRecord+DamageInfo?+DamageResult），
    // 功能也完全相同（灵体捕手免疫金属恐怖植入），属重复挂钩。
    //
    // 两者的差异只在实现细节上，但「谁先执行」决定玩家看不看得到免疫提示：
    //   · 原实现：字符串比较 hediff.def.defName == "MetalhorrorImplant"，且会弹提示；
    //   · 本实现：用缓存的 HediffDef 引用比较，判空更严（ltbsTraitDef / metalhorrorImplantDef 双判），
    //            但不弹提示。
    // 同一 mod 内多个补丁的默认执行顺序由注册顺序决定，而这个顺序对作者并不透明
    // （Harmony 官方文档：Load order is not execution order），因此不能靠排序来决定行为。
    //
    // 合并策略：保留本类的判定逻辑（更严谨）＋ 补上原实现的免疫提示消息。
    // 新增同类需求请勿再加 Harmony 补丁，改用 Qing_EventSystem.OnHediffAdding（见 Patch_特性健康状态免疫.cs 样板）。
    // ────────────────────────────────────────────────────────────────────
    // ── 2026-11 迁移说明 ─────────────────────────────────────────────
    // 本类原先是直接 Harmony 挂钩 Pawn_HealthTracker.AddHediff 的 Prefix
    // （且曾与 Patch_Pawn_HealthTracker_AddHediff_LTBS 重复挂钩，2026-11 已合并）。
    // 现已改为订阅 Qing_EventSystem.OnHediffAdding 事件总线，
    // 使 AddHediff 上的 Prefix 收敛为唯一入口（PatchManager_Event_事件管理.cs 的总线）。
    // ─────────────────────────────────────────────────────────────────
    [StaticConstructorOnStartup]
    public static class Qing_SpiritCatcher_HediffImmunity
    {
        // 缓存定义 - 设置为只读
        private static readonly TraitDef ltbsTraitDef;
        private static readonly HediffDef metalhorrorImplantDef;

        // 静态构造函数初始化缓存
        static Qing_SpiritCatcher_HediffImmunity()
        {
            ltbsTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_LTBS");
            metalhorrorImplantDef = HediffDefOf.MetalhorrorImplant;

            Qing_PatchManager.Qing_EventSystem.OnHediffAdding += OnHediffAdding;
        }

        private static bool? OnHediffAdding(Pawn pawn, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
        {
            // 便宜的类型过滤放在最前面：非金属恐怖植入物一律放行
            HediffDef def = hediff?.def;
            if (def == null || def != metalhorrorImplantDef || ltbsTraitDef == null)
            {
                return null;
            }

            try
            {
                if (pawn?.story?.traits == null)
                {
                    return null;
                }

                // 检查是否拥有灵体捕手特性（使用缓存系统优化）
                if (!QING_TraitCache.HasTrait(pawn, "QING_LTBS"))
                {
                    return null;
                }

                // 免疫提示：每次真正拦下一次植入时都提示
                Messages.Message("QING_LTBS_ImmuneMessage".Translate(pawn.LabelShort, pawn), MessageTypeDefOf.PositiveEvent);
                return false;
            }
            catch (Exception ex)
            {
                // 能走到这里，说明「本次添加的确实是金属恐怖植入物」这一前提已经成立。
                // 按保守策略 fail-closed：宁可错拦，也不让玩家在免疫判定失效时莫名中招。
                LogUtil.Error($"灵体捕手植入物免疫判定异常，已按保守策略拦截本次 {def.defName}: {ex}");
                return false;
            }
        }
    }
}

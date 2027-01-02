using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 「老而弥坚」QING_LEMJ —— 4 档随年龄成长的 SSR 特性。
    /// <para>
    /// 设计要点：TraitDef 的 degree 生成后固定，无法随年龄变档，
    /// 所以档位全部由 HediffDef「QING_Hediff_Tier」（Hediff_QING_Level）承载，
    /// 本 Worker 只负责按年龄算目标档并单向升档（老化不可逆，年龄逆转也不掉档）。
    /// </para>
    /// </summary>
    [TraitWorkerFor("QING_LEMJ")]
    [TraitWorkerTick(TickGroup.TickLong)]
    internal sealed class TraitWorker_QING_LEMJ : TraitWorkerBase
    {
        /// <summary>特性本体（凭 DefName 缓存，避免 Tick 里反复查表）</summary>
        private static TraitDef _traitDef;

        /// <summary>档位 Hediff 定义</summary>
        private static HediffDef _tierHediffDef;

        /// <summary>闲聊心情定义</summary>
        private static ThoughtDef _chitchatThoughtDef;

        /// <summary>最高档位</summary>
        private const int MaxTier = 4;
        internal const int ChatPeak = 12;

        internal static TraitDef TraitDefCache =>
            _traitDef ??= DefDatabase<TraitDef>.GetNamedSilentFail("QING_LEMJ");

        internal static HediffDef TierHediffDefCache =>
            _tierHediffDef ??= DefDatabase<HediffDef>.GetNamedSilentFail("QING_Hediff_Tier");

        internal static ThoughtDef ChitchatThoughtDefCache =>
            _chitchatThoughtDef ??= DefDatabase<ThoughtDef>.GetNamedSilentFail("QING_LEMJ_Chitchat");

        public override void OnAddTrait(Pawn pawn, Trait trait)
        {
            RefreshTier(pawn);
        }

        public override void OnSpawn(Pawn pawn, Trait trait)
        {
            RefreshTier(pawn);
        }

        public override void TickLong(Pawn pawn, Trait trait)
        {
            // 每天一次足够：年龄以年为单位缓慢变化，TraitHediffExtension 已负责首挂
            RefreshTier(pawn);
        }

        /// <summary>
        /// 按年龄重算档位并单向提升。
        /// 只升不降：年龄逆转（chronophagy）、成长舱回退都不应该让人「变回年轻」，
        /// 这是「积淀」的核心叙事，也避免玩家用年龄逆转刷档位重算。
        /// </summary>
        private static void RefreshTier(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null || pawn.story?.traits?.HasTrait(TraitDefCache) != true)
            {
                return;
            }

            HediffDef tierDef = TierHediffDefCache;
            if (tierDef == null)
            {
                return;
            }

            try
            {
                // TraitHediffExtension 的 applyImmediately 会在获得特性时挂上初始 1 档；
                // 这里做兜底，防止旧存档 / 扩展未生效时特性形同虚设
                Hediff_QING_Level tier = pawn.health.hediffSet.GetFirstHediffOfDef(tierDef) as Hediff_QING_Level;

                if (tier == null)
                {
                    tier = Hediff_QING_Level.AddOrIncrease(pawn, tierDef, 1);
                    if (tier == null)
                    {
                        return;
                    }
                    TraitHediffRuntimeInstance.MarkCreatedEffect(tier, pawn, TraitDefCache);
                }

                int target = CalculateTier(pawn);
                if (target > tier.level)
                {
                    tier.SetLevelTo(target);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"老而弥坚档位刷新异常（{pawn?.LabelShort ?? "null"}）：{ex}");
            }
        }

        /// <summary>
        /// 计算目标档位（1~4）。阈值锚在「成年年龄」而不是寿命：
        /// 寿命只决定老年病何时出现，成年年龄才决定「什么时候算长成」。
        /// <para>
        /// 人类（成年 13）：19.5 / 32.5 / 65 岁三处切分；
        /// Monolyn Race（成年 12.9）：19.4 / 32.3 / 64.5 岁。
        /// </para>
        /// </summary>
        internal static int CalculateTier(Pawn pawn)
        {
            if (pawn?.ageTracker == null)
            {
                return 1;
            }

            RaceProperties race = pawn.RaceProps;
            if (race == null)
            {
                return 1;
            }

            // 机械体没有成长史：2500 年寿命只是服役年限，按壮年固定第 2 档
            if (race.IsMechanoid)
            {
                return 2;
            }

            float adult = QING_AgeCurveUtility.AdultAge(pawn);

            // 没有成年概念的种族（无人机等，AdultMinAge = 0）不参与分档
            if (adult < 1f)
            {
                return 2;
            }

            float ratio = pawn.ageTracker.AgeBiologicalYearsFloat / adult;

            if (ratio < 1.5f)
            {
                return 1;
            }

            if (ratio < 2.5f)
            {
                return 2;
            }

            return ratio < 5f ? 3 : MaxTier;
        }

        /// <summary>
        /// 闲聊触发：按两人「生命进度」的差距给持有者一条 12 小时心情。
        /// 同龄 +12，差满一整个成年后的寿命跨度 -12，中间线性过渡。
        /// </summary>
        internal static void ApplyChitchatMood(Pawn self, Pawn other)
        {
            if (self?.story?.traits == null || other?.ageTracker == null)
            {
                return;
            }

            TraitDef traitDef = TraitDefCache;
            if (traitDef == null || !self.story.traits.HasTrait(traitDef))
            {
                return;
            }

            ThoughtDef thoughtDef = ChitchatThoughtDefCache;
            MemoryThoughtHandler handler = self.needs?.mood?.thoughts?.memories;
            if (thoughtDef == null || handler == null)
            {
                return;
            }

            try
            {
                float selfProgress = QING_AgeCurveUtility.LifeProgress(self);
                float otherProgress = QING_AgeCurveUtility.LifeProgress(other);
                float delta = Mathf.Abs(selfProgress - otherProgress);

                // 12 - 24Δ：Δ=0 → +12（聊得来），Δ=1 → -12（隔了两辈子）
                int mood = Mathf.RoundToInt(ChatPeak - 2f * ChatPeak * delta);

                // 同一条记忆只存在一份：刷新数值与计时，而不是叠一层新的
                for (int i = 0; i < handler.Memories.Count; i++)
                {
                    Thought_Memory existing = handler.Memories[i];
                    if (existing?.def != thoughtDef)
                    {
                        continue;
                    }

                    existing.moodOffset = mood;
                    existing.age = 0;
                    return;
                }

                Thought_Memory memory = ThoughtMaker.MakeThought(thoughtDef) as Thought_Memory;
                if (memory == null)
                {
                    return;
                }

                memory.moodOffset = mood;
                // 12 小时 = 30000 tick；ThoughtDef 里也写了 durationDays，这里是双保险
                memory.durationTicksOverride = 30000;
                handler.TryGainMemory(memory, other);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"老而弥坚闲聊心情异常（{self?.LabelShort ?? "null"}）：{ex}");
            }
        }
    }

    /// <summary>
    /// 闲聊（Chitchat）完成后按年龄差给「老而弥坚」持有者挂心情。
    /// <para>
    /// 为什么挂在 InteractionWorker.Interacted 而不是 Pawn_InteractionsTracker.TryInteractWith：
    /// 后者全仓已有 Patch_EventCounter_TryInteractWith 的 Postfix（归属 Event 系统），
    /// 再挂一个同目标同类型补丁属于重复挂钩；而 InteractionWorker.Interacted 目前零补丁，
    /// 且天然只会在对话真正发生时触发，过滤成本最低。
    /// </para>
    /// <para>
    /// InteractionWorker_Chitchat 没有重写 Interacted，走的是基类实现，
    /// 所以这里 patch 基类并用 __instance 类型过滤。
    /// </para>
    /// </summary>
    [HarmonyPatch(typeof(InteractionWorker), nameof(InteractionWorker.Interacted))]
    [QingPatchOwner("Trait")]
    internal static class Patch_LEMJ_ChitchatAgeMood
    {
        [HarmonyPostfix]
        public static void Postfix(InteractionWorker __instance, Pawn initiator, Pawn recipient)
        {
            if (__instance is not InteractionWorker_Chitchat)
            {
                return;
            }

            // 闲聊是双向的：两人各自持有时各得一份，同持有者只给自己算
            TraitWorker_QING_LEMJ.ApplyChitchatMood(initiator, recipient);
            TraitWorker_QING_LEMJ.ApplyChitchatMood(recipient, initiator);
        }
    }
}

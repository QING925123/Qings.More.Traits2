using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    internal static partial class QING_TraitRewardExecutor
    {
        // ─────────────────────────────────────────────────────────────
        // 由 TraitRewardExecutor_通用奖励执行器.cs（原 3701 行）按区段拆出。
        // 本文件：外部钩子——仪式完成效果执行、职位晋升效果执行。
        // 拆分方式为 partial 同一类型：private 成员跨文件仍可互访，
        // 因此本次拆分未改动任何可见性、控制流与业务逻辑。
        // ─────────────────────────────────────────────────────────────


        // ==================== 仪式效果执行器（原 QING_RitualEffectExecutor） ====================

        public static void OnRitualFinished(LordJob_Ritual ritual)
        {
            if (ritual == null)
            {
                LogUtil.Warning("仪式效果执行器收到 null ritual");
                return;
            }

            if (!ModsConfig.IdeologyActive)
                return;

            Map map = ritual.Map;
            if (map == null) return;

            // 【仅成功完成判定】原版在 ApplyOutcome() 中设置 cancelled 字段：
            //   正常完成 → cancelled=false；玩家取消/仪式失败 → cancelled=true。
            // 此处读取该字段，被取消或失败中止的仪式一律不发放奖励，
            // 与原版 RitualOutcomeEffectWorker_RemoveConsumableBuilding 的判定逻辑保持一致。
            if (ritual.cancelled)
            {
                LogUtil.Message($"仪式被取消或失败，跳过效果触发: {GetRitualDefName(ritual)}");
                return;
            }

            Pawn organizer = ritual.Organizer;

            var allPawnsToCheck = new HashSet<Pawn>();

            if (organizer != null && !organizer.Dead)
                allPawnsToCheck.Add(organizer);

            try
            {
                var participants = ritual.assignments?.Participants;
                if (participants != null)
                {
                    foreach (var p in participants)
                    {
                        if (p != null && !p.Dead)
                            allPawnsToCheck.Add(p);
                    }
                }
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

            if (allPawnsToCheck.Count == 0)
                return;

            string ritualDefName = GetRitualDefName(ritual);

            foreach (var pawn in allPawnsToCheck)
            {
                TryExecuteRitualEffectsForPawn(pawn, organizer, ritualDefName, map, allPawnsToCheck);
            }
        }

        private static void TryExecuteRitualEffectsForPawn(Pawn pawn, Pawn organizer, string ritualDefName, Map map, IEnumerable<Pawn> allParticipants = null)
        {
            if (pawn == null || pawn.Dead || pawn.story?.traits == null)
                return;

            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait?.def == null || trait.Suppressed) continue;

                var extension = trait.def.GetModExtension<TraitRitualEffectExtension>();
                if (extension == null || !extension.enableRitualEffects) continue;

                foreach (var config in extension.ritualEffects)
                {
                    if (!config.IsValid) continue;
                    if (!config.MatchesRitual(ritualDefName)) continue;

                    // 收集本次奖励实际生成的物品，用于把通知定位到物品位置
                    var spawnedItems = new List<Thing>();
                    if (!ExecuteRewardList(config.rewards, pawn, organizer, map, 0f, allParticipants, null, spawnedItems))
                        continue;
                    SendNotification(config.messageText, config.messageType, pawn, config.letterTitleKey, config.letterTextKey, ritualDefName, spawnedItems);
                }
            }
        }

        private static string GetRitualDefName(LordJob_Ritual ritual)
        {
            try
            {
                var ritualBehavior = ritual?.Ritual;
                if (ritualBehavior != null)
                {
                    var defNameProp = ritualBehavior.GetType().GetProperty("defName",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy);
                    if (defNameProp != null)
                    {
                        var name = defNameProp.GetValue(ritualBehavior);
                        if (name is string s && !string.IsNullOrEmpty(s))
                            return s;
                    }
                    return ritualBehavior.ToString();
                }
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

            return "Unknown";
        }


        // ==================== 职位晋升效果执行器（原 QING_TitleEffectExecutor） ====================

        public static void OnTitleChanged(Pawn pawn, Faction faction, RoyalTitleDef prevTitle, RoyalTitleDef newTitle)
        {
            if (pawn == null)
            {
                LogUtil.Warning("职位效果执行器收到 null pawn");
                return;
            }

            // 保留参数以匹配 Harmony 补丁原版签名，未来扩展阵营相关效果时使用
            _ = faction;

            if (!ModsConfig.RoyaltyActive)
                return;

            TitleChangeType changeType = DetermineTitleChangeType(prevTitle, newTitle);
            if (changeType == TitleChangeType.Promotion)
                LogUtil.Message($"职位晋升检测: {pawn.LabelShort} - {prevTitle?.label ?? "无"} → {newTitle?.label ?? "无"}");

            TryExecuteTitleEffectsForPawn(pawn, changeType, newTitle);
        }

        private static TitleChangeType DetermineTitleChangeType(RoyalTitleDef prevTitle, RoyalTitleDef newTitle)
        {
            int prevSeniority = prevTitle?.seniority ?? -1;
            int newSeniority = newTitle?.seniority ?? -1;

            if (newSeniority > prevSeniority)
                return TitleChangeType.Promotion;

            if (newSeniority < prevSeniority)
                return TitleChangeType.Demotion;

            return TitleChangeType.Promotion;
        }

        private static void TryExecuteTitleEffectsForPawn(Pawn pawn, TitleChangeType changeType, RoyalTitleDef newTitle)
        {
            if (pawn == null || pawn.Dead || pawn.story?.traits == null)
                return;

            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait?.def == null || trait.Suppressed) continue;

                var extension = trait.def.GetModExtension<TraitTitleEffectExtension>();
                if (extension == null || !extension.enableTitleEffects) continue;

                foreach (var config in extension.titleEffects)
                {
                    if (!config.IsValid) continue;
                    if (config.triggerOn != changeType) continue;

                    // 收集本次奖励实际生成的物品，用于把通知定位到物品位置
                    var spawnedItems = new List<Thing>();
                    ExecuteRewardList(config.rewards, pawn, pawn, pawn.Map, 0f, null, null, spawnedItems);

                    string messageText = !string.IsNullOrEmpty(config.messageText)
                        ? config.messageText
                            .Replace("{TITLE_label}", newTitle?.GetLabelFor(pawn.gender) ?? "")
                            .Replace("[TITLE_label]", newTitle?.GetLabelFor(pawn.gender) ?? "")
                        : null;

                    SendNotification(messageText, config.messageType, pawn, config.letterTitleKey, config.letterTextKey, newTitle?.label ?? "", spawnedItems);
                }
            }
        }

    }
}

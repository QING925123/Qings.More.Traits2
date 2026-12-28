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
        // 本文件：对外 API 层——奖励执行入口、目标解析、通知消息、奖励标签。
        // 其余实现已按区段拆到以下 partial 文件（同类型、同可见性）：
        //   TraitRewardExecutor_基础奖励.cs
        //   TraitRewardExecutor_特性替换.cs
        //   TraitRewardExecutor_扩展奖励_状态与控制.cs
        //   TraitRewardExecutor_扩展奖励_特性与护盾.cs
        //   TraitRewardExecutor_仪式与职位.cs
        //   TraitRewardExecutor_尸体与分裂.cs
        // 拆分未改动任何可见性、控制流与业务逻辑（private 成员跨文件可互访）。
        // ─────────────────────────────────────────────────────────────

        // ==================== 通用奖励执行入口 ====================

        /// <summary>仅计数器需要重试。替换失败时不发任何附加奖励，成功后按原顺序执行剩余项。</summary>
        internal static bool TryExecuteCounterRewards(HediffCompProperties_QING_EventCounter props, Pawn pawn)
        {
            if (!props.TryGetReplacement(out var replacement)) return false;
            if (replacement == null)
            {
                ExecuteRewardListSimple(props.rewards, pawn);
                return true;
            }
            if (TryReplaceTrait(pawn, replacement) != TraitReplaceResult.Success) return false;
            if (props.rewards.Count > 1)
                ExecuteRewardListSimple(props.rewards.FindAll(r => !ReferenceEquals(r, replacement)), pawn);
            return true;
        }


        /// <summary>
        /// 简化版奖励执行入口：健康状态组件专用，只需要selfPawn即可
        /// organizer默认=self，map自动从pawn获取
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="selfPawn">自身Pawn（作为traitHolder和organizer）</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器传入，用于hediffDurationPerDamage计算；其余场景传0或省略即可）</param>
        public static void ExecuteRewardListSimple(List<TraitRewardConfig> rewards, Pawn selfPawn, float damageAmount = 0f)
        {
            if (rewards == null || selfPawn == null) return;
            Map map = selfPawn.Spawned ? selfPawn.MapHeld : null;
            ExecuteRewardList(rewards, selfPawn, selfPawn, map, damageAmount, null);
        }

        /// <summary>
        /// 简化版奖励执行入口（带攻击者上下文）：健康状态组件专用
        /// 在 ExecuteRewardListSimple 基础上注入 attacker，供 rewards 中 target=Attacker/LastAttacker 使用
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="selfPawn">自身Pawn（作为traitHolder和organizer）</param>
        /// <param name="attacker">伤害来源Pawn（可为null，null时 Attacker 目标解析为空）</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器传入，用于hediffDurationPerDamage计算；其余场景传0或省略即可）</param>
        public static void ExecuteRewardListSimpleWithAttacker(List<TraitRewardConfig> rewards, Pawn selfPawn, Pawn attacker, float damageAmount = 0f)
        {
            if (rewards == null || selfPawn == null) return;
            Map map = selfPawn.Spawned ? selfPawn.MapHeld : null;
            ExecuteRewardList(rewards, selfPawn, selfPawn, map, damageAmount, null, attacker);
        }

        /// <summary>
        /// 通用奖励执行入口：按顺序执行奖励列表中的所有奖励
        /// </summary>
        /// <param name="rewards">奖励配置列表</param>
        /// <param name="traitHolder">特性持有pawn</param>
        /// <param name="organizer">组织/发起者pawn</param>
        /// <param name="map">地图实例</param>
        /// <param name="damageAmount">可选：上下文实际伤害量（伤害触发器专属；其余场景传0即可）</param>
        /// <param name="spawnedItemsOut">可选：输出本次实际落地的物品，供通知消息定位到物品位置</param>
        /// <returns>是否可发送本组成功通知。事件或任务失败不阻断后续奖励，也不要求重试。</returns>
        public static bool ExecuteRewardList(List<TraitRewardConfig> rewards, Pawn traitHolder, Pawn organizer, Map map, float damageAmount = 0f, IEnumerable<Pawn> ritualParticipants = null, Pawn attacker = null, List<Thing> spawnedItemsOut = null)
        {
            if (rewards == null) return false;

            bool allowNotification = true;
            foreach (var reward in rewards)
            {
                if (reward == null || !reward.IsValid)
                {
                    allowNotification = false;
                    continue;
                }

                // 打包本次奖励的执行参数（readonly struct + in 传参，零堆分配）。
                // 目标解析依旧惰性：只有真正需要目标的 Handler 调用 ctx.GetTargets() 才会触发地图遍历，
                // SpawnItem / Weather / NextStage 这类无目标奖励不会白跑一次地图 Pawn 扫描。
                var ctx = new RewardExecContext(
                    reward, traitHolder, organizer, map, damageAmount, spawnedItemsOut,
                    ritualParticipants, attacker);

                try
                {
                    // 规格表驱动（定义见 TraitRewardExecutor_奖励规格表.cs）：
                    // 执行 / 是否要求目标 / 标签三件套在同一张表里登记，
                    // 新增奖励类型只需加一行表项 + 两个方法，不会再出现「有执行无标签」。
                    if (!TryGetRewardSpec(reward.rewardType, out RewardSpec spec))
                    {
                        LogUtil.ErrorOnce(
                            $"[TraitReward] 奖励类型 {reward.rewardType} 未登记执行规格，已跳过", 908301);
                        allowNotification = false;
                        continue;
                    }

                    // 等价于旧 switch 里 12 处 if (reward.target == TraitRewardTarget.None) break;
                    if (spec.RequiresTarget && reward.target == TraitRewardTarget.None)
                        continue;

                    if (spec.TryExecute != null)
                    {
                        if (!spec.TryExecute(in ctx)) allowNotification = false;
                    }
                    else
                    {
                        spec.Execute(in ctx);
                    }
                }
                catch (Exception ex)
                {
                    allowNotification = false;
                    LogUtil.Error($"奖励执行异常 (类型: {reward.rewardType}): {ex}");
                }
            }
            return allowNotification;
        }



        // ==================== 目标解析 ====================

        public static List<Pawn> ResolveTargets(
            TraitRewardTarget targetType,
            Pawn traitHolder,
            Pawn organizer,
            Map map,
            float searchRadius = 5f,
            bool affectEnemiesOnly = false,
            bool affectAlliesOnly = false,
            bool affectOrganicsOnly = false,
            bool affectIncludeSelf = false,
            IEnumerable<Pawn> ritualParticipants = null,
            Pawn attacker = null)
        {
            var result = new List<Pawn>();

            // 规格表驱动（定义见 TraitRewardExecutor_奖励规格表.cs）：
            // None 未登记（结果保持空列表），其余目标类型各自一个解析方法。
            var ctx = new TargetResolveContext(
                result, traitHolder, organizer, attacker, map, searchRadius,
                affectEnemiesOnly, affectAlliesOnly, affectOrganicsOnly, affectIncludeSelf,
                ritualParticipants);

            if (TargetResolvers.TryGetValue(targetType, out TargetResolver resolver))
                resolver(in ctx);

            return result;
        }

        /// <summary>
        /// 辅助方法：搜索范围内的小人并应用阵营/类型筛选
        /// </summary>
        private static void ResolveNearbyPawns(
            List<Pawn> result,
            Pawn centerPawn,
            Map map,
            float radius,
            bool requireEnemy,
            bool requireAlly,
            bool organicsOnly,
            bool includeSelf)
        {
            if (centerPawn == null || map == null || !centerPawn.Spawned || radius <= 0f)
                return;

            IntVec3 center = centerPawn.Position;
            Faction playerFaction = Faction.OfPlayer;

            int radiusInt = Mathf.CeilToInt(radius);
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radiusInt, true))
            {
                if (!cell.InBounds(map)) continue;
                if (cell.DistanceTo(center) > radius) continue;

                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is not Pawn p) continue;
                    if (p == null || p.Dead) continue;
                    if (!includeSelf && p == centerPawn) continue;
                    if (!PassesOrganicsFilter(p, organicsOnly)) continue;

                    bool isHostileToPlayer = p.Faction != null && p.Faction.HostileTo(playerFaction);
                    bool isAllyToPlayer = p.Faction != null && !p.Faction.HostileTo(playerFaction) && p.Faction != playerFaction;
                    bool isPlayer = p.Faction == playerFaction;

                    if (requireEnemy && !isHostileToPlayer) continue;
                    if (requireAlly && !isAllyToPlayer && !isPlayer) continue;

                    if (!result.Contains(p))
                        result.Add(p);
                }
            }
        }

        /// <summary>
        /// 有机生物过滤：organicsOnly 为 true 时排除无机生命（机械族等，RaceProps.IsFlesh 为 false）。
        /// 统一供范围目标与 Attacker/LastAttacker 目标使用。
        /// </summary>
        private static bool PassesOrganicsFilter(Pawn pawn, bool organicsOnly)
        {
            if (!organicsOnly) return true;
            if (pawn?.RaceProps == null) return true;
            return pawn.RaceProps.IsFlesh;
        }


        // ==================== 工具方法 ====================

        /// <summary>
        /// 解析特性在界面上的显示名称（供奖励描述与日志共用）
        /// RimWorld 的特性名称存放在 degreeDatas 中，TraitDef 顶层 label 常常为空，
        /// 直接读取 traitDef.label 会让奖励描述显示空白，故按 degree 取标签，
        /// 并依次回退到首个 degree 标签 / Def.LabelCap（label 为空时返回 defName，保证不出现空白）
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="degree">特性等级（degreeDatas 中的 degree 值）</param>
        /// <returns>用于显示的特性名称，无法解析时返回 null</returns>
        private static string GetTraitDisplayLabel(TraitDef traitDef, int degree)
        {
            if (traitDef == null)
                return null;

            // 优先按配置的 degree 精确匹配，找不到则退回第一个 degree 数据
            if (!traitDef.degreeDatas.NullOrEmpty())
            {
                TraitDegreeData data = traitDef.degreeDatas.FirstOrDefault(d => d.degree == degree)
                                       ?? traitDef.degreeDatas[0];
                if (data != null && !data.label.NullOrEmpty())
                    return data.label;
            }

            // 最终回退：Def.LabelCap（label 为空时返回 defName，保证不出现空白）
            return traitDef.LabelCap;
        }

        /// <summary>
        /// 生成单个奖励的统一短标签（所有组件共用，词条统一收敛于 QING_RewardLabels.xml）
        /// 新增奖励类型时只需在此补充一个 case，所有组件（伤害触发/事件计数/周期效果/护盾/死亡效果等）自动生效，
        /// 无需再到各组件修改标签逻辑。
        /// 返回 null 表示该类型不在状态栏展示（如 SoundPlay 纯反馈音效）。
        /// </summary>
        public static string GetRewardLabel(TraitRewardConfig reward)
        {
            if (reward == null || !reward.IsValid) return null;

            // 规格表驱动（定义见 TraitRewardExecutor_奖励规格表.cs）：
            // 执行与标签在同一张表登记，不会出现「有执行无标签」；
            // 未登记类型回退成枚举名，与旧 default 分支行为一致。
            if (TryGetRewardSpec(reward.rewardType, out RewardSpec spec) && spec.Label != null)
                return spec.Label(reward);

            return reward.rewardType.ToString();
        }

        public static void SendNotification(
            string messageText,
            string messageType,
            Pawn pawn,
            string letterTitleKey = null,
            string letterTextKey = null,
            string context = null,
            IEnumerable<Thing> itemLookTargets = null)
        {
            if (pawn == null) return;

            // 若本次奖励实际生成了物品，则把通知的 LookTargets 指向物品本身，
            // 玩家点击消息/信件即可跳转并高亮物品位置；否则回退指向角色本人。
            LookTargets lookTargets = null;
            if (itemLookTargets != null)
            {
                var validItems = itemLookTargets.Where(t => t != null && t.Spawned).ToList();
                if (validItems.Count > 0)
                    lookTargets = new LookTargets(validItems);
            }
            if (lookTargets == null)
                lookTargets = new LookTargets(pawn);

            if (!string.IsNullOrEmpty(messageText))
            {
                try
                {
                    string text = messageText.Replace("{PAWN_nameDef}", pawn.Name.ToStringShort)
                        .Replace("[PAWN_nameDef]", pawn.Name.ToStringShort)
                        .Replace("{PAWN_pronoun}", pawn.gender.GetPronoun())
                        .Replace("{PAWN_label}", pawn.LabelShort);

                    MessageTypeDef msgType = ResolveMessageType(messageType);

                    Messages.Message(text, lookTargets, msgType);
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"消息通知异常: {ex}");
                }
                return;
            }

            if (!string.IsNullOrEmpty(letterTitleKey) && !string.IsNullOrEmpty(letterTextKey))
            {
                try
                {
                    string title = letterTitleKey.Translate(pawn.Named("PAWN"));
                    string text = letterTextKey.Translate(
                        pawn.Named("PAWN"),
                        (context ?? "unknown").Named("CONTEXT"));

                    Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent, lookTargets);
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"信件通知异常: {ex}");
                }
            }
        }

        public static MessageTypeDef ResolveMessageType(string typeString)
        {
            if (string.IsNullOrEmpty(typeString))
                return MessageTypeDefOf.NeutralEvent;

            return typeString.ToLower() switch
            {
                "positive" => MessageTypeDefOf.PositiveEvent,
                "negative" => MessageTypeDefOf.NegativeEvent,
                "warning" => MessageTypeDefOf.NegativeEvent,
                "critical" => MessageTypeDefOf.NegativeEvent,
                "neutral" or _ => MessageTypeDefOf.NeutralEvent
            };
        }

    }
}

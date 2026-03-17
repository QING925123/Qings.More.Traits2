using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 帝国通缉犯共鸣组件
    /// </summary>
    public class HediffComp_EmpireFugitiveResonance : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_EmpireFugitiveResonance Props => (HediffCompProperties_EmpireFugitiveResonance)props;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 当前激活的不同通缉犯数量
        /// </summary>
        private int currentActiveCount = 0;

        /// <summary>
        /// 是否已经显示过三级共鸣消息
        /// </summary>
        private bool hasShownTripleMessage = false;

        /// <summary>
        /// 是否已经显示过五级共鸣消息
        /// </summary>
        private bool hasShownFullMessage = false;

        /// <summary>
        /// 是否已经显示过共鸣断开消息
        /// </summary>
        private bool hasShownDisconnectedMessage = false;

        /// <summary>
        /// 组件标签 - 显示不同的格式
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                float severityPercent = Mathf.RoundToInt(parent.Severity * 100);

                if (currentActiveCount >= 5)
                {
                    // 5/5 完全共鸣
                    return "QING.EmpireFugitiveResonance.DisplayFull".Translate(severityPercent);
                }
                if (currentActiveCount >= 3)
                {
                    // 3/3 共鸣激活，x/5 未激活
                    return "QING.EmpireFugitiveResonance.DisplayStage2".Translate(severityPercent, currentActiveCount);
                }
                // x/3 未激活
                return "QING.EmpireFugitiveResonance.DisplayStage1".Translate(severityPercent, currentActiveCount);
            }
        }

        /// <summary>
        /// 组件描述
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                float severityPercent = Mathf.RoundToInt(parent.Severity * 100);
                string tip;

                if (severityPercent >= 100)
                {
                    tip = "QING.EmpireFugitiveResonance.TipFull".Translate();
                }
                else if (severityPercent >= 60)
                {
                    tip = "QING.EmpireFugitiveResonance.TipStage2".Translate(5 - currentActiveCount);
                }
                else
                {
                    tip = "QING.EmpireFugitiveResonance.TipStage1".Translate(3 - currentActiveCount);
                }

                tip += "\n" + "QING.EmpireFugitiveResonance.TipCount".Translate(currentActiveCount);
                tip += "\n" + "QING.EmpireFugitiveResonance.TipSeverity".Translate(severityPercent);
                tip += "\n\n" + "QING.EmpireFugitiveResonance.TipList".Translate();

                return tip;
            }
        }

        /// <summary>
        /// 每5000游戏刻检查一次
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 定期检查（使用可配置的间隔）
            int checkInterval = Props?.checkIntervalTicks ?? 5000;
            if (Find.TickManager.TicksGame - lastCheckTick > checkInterval || lastCheckTick == -1)
            {
                UpdateActiveFugitiveCount();
                UpdateHediffSeverity();
                lastCheckTick = Find.TickManager.TicksGame;
            }
        }

        /// <summary>
        /// 更新激活的通缉犯数量
        /// </summary>
        private void UpdateActiveFugitiveCount()
        {
            if (Pawn?.Map == null)
            {
                currentActiveCount = 0;
                // 当没有殖民者时重置消息状态
                if (currentActiveCount == 0)
                {
                    hasShownTripleMessage = false;
                    hasShownFullMessage = false;
                }
                return;
            }

            // 如果不是殖民者，固定显示为1，不进行计算
            if (!Pawn.IsColonist)
            {
                currentActiveCount = 1;
                return;
            }

            // 获取当前地图的所有殖民者
            var colonists = Pawn.Map.mapPawns.FreeColonists;
            if (colonists == null)
            {
                currentActiveCount = 0;
                return;
            }

            // 使用HashSet来确保只计算不同的通缉犯特性
            HashSet<string> activeTraits = [];  // 进一步简化 IDE0028

            foreach (var colonist in colonists)
            {
                if (colonist?.story?.traits == null)
                    continue;

                // 检查殖民者是否拥有任何通缉犯特性
                foreach (string traitDefName in Props.fugitiveTraits)
                {
                    TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
                    if (traitDef != null && colonist.story.traits.HasTrait(traitDef))
                    {
                        _ = activeTraits.Add(traitDefName);  // 明确丢弃返回值
                        break; // 每个殖民者只贡献一个不同的通缉犯特性
                    }
                }
            }

            int oldCount = currentActiveCount;
            currentActiveCount = activeTraits.Count;

            // 检查是否达到5个（只显示一次）
            if (currentActiveCount >= 5 && !hasShownFullMessage)
            {
                ShowFullResonanceMessage();
                hasShownFullMessage = true;
                // 当达到5个时，三级消息也应该标记为已显示
                hasShownTripleMessage = true;
                // 当达到5个时，共鸣断开消息应该标记为未显示
                hasShownDisconnectedMessage = false;
            }
            // 检查是否达到3个（只显示一次，且未达到5个时）
            else if (currentActiveCount >= 3 && !hasShownTripleMessage && !hasShownFullMessage)
            {
                ShowTripleResonanceMessage();
                hasShownTripleMessage = true;
                // 当达到3个时，共鸣断开消息应该标记为未显示
                hasShownDisconnectedMessage = false;
            }
            // 如果数量下降到0，显示共鸣断开消息
            else if (currentActiveCount == 0 && oldCount >= 3 && !hasShownDisconnectedMessage)
            {
                ShowDisconnectedMessage();
                hasShownDisconnectedMessage = true;
            }
            // 如果数量下降，重置消息状态
            else if (currentActiveCount < 3)
            {
                hasShownTripleMessage = false;
                // 如果从5个下降到少于5个，重置五级消息状态
                if (oldCount >= 5 && currentActiveCount < 5)
                {
                    hasShownFullMessage = false;
                }
            }
            // 如果从5个下降到3-4个，只重置五级消息状态
            else if (oldCount >= 5 && currentActiveCount < 5)
            {
                hasShownFullMessage = false;
            }
        }

        /// <summary>
        /// 显示三重共鸣消息
        /// </summary>
        private void ShowTripleResonanceMessage()
        {
            if (Pawn != null)
            {
                Messages.Message("QING.EmpireFugitiveResonance.MessageTriple".Translate(),
                    Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示完全共鸣消息
        /// </summary>
        private void ShowFullResonanceMessage()
        {
            if (Pawn != null)
            {
                Messages.Message("QING.EmpireFugitiveResonance.MessageFull".Translate(),
                    Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示共鸣断开消息
        /// </summary>
        private void ShowDisconnectedMessage()
        {
            if (Pawn != null)
            {
                Messages.Message("QING.EmpireFugitiveResonance.MessageDisconnected".Translate(),
                    Pawn, MessageTypeDefOf.NegativeEvent);
            }
        }

        /// <summary>
        /// 根据激活的通缉犯数量更新健康状态严重程度
        /// </summary>
        private void UpdateHediffSeverity()
        {
            if (parent == null)
                return;

            // 如果不是殖民者，固定严重度为20%（1个通缉犯）
            if (!Pawn.IsColonist)
            {
                parent.Severity = 0.2f;
                return;
            }

            // 根据规则计算严重程度：
            // 每凑齐一个通缉犯增加20%严重程度
            // 3个通缉犯 = 60% -> 等级一
            // 5个通缉犯 = 100% -> 等级二
            float targetSeverity = currentActiveCount * 0.20f;

            // 确保严重程度在0-1之间
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            // 直接设置严重程度
            parent.Severity = targetSeverity;
        }

        /// <summary>
        /// 检查组件是否应该被移除
        /// </summary>
        public override bool CompShouldRemove
        {
            get
            {
                // 如果Pawn不再有效，移除组件
                if (Pawn?.Dead == true || Pawn?.Map == null)
                {
                    return true;
                }

                return base.CompShouldRemove;
            }
        }

        /// <summary>
        /// 当组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            // 立即更新，避免默认严重度导致的界面错误
            UpdateActiveFugitiveCount();
            UpdateHediffSeverity();
        }

        /// <summary>
        /// 保存和加载游戏数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref currentActiveCount, "currentActiveCount", 0);
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick", -1);
            Scribe_Values.Look(ref hasShownTripleMessage, "hasShownTripleMessage", false);
            Scribe_Values.Look(ref hasShownFullMessage, "hasShownFullMessage", false);
            Scribe_Values.Look(ref hasShownDisconnectedMessage, "hasShownDisconnectedMessage", false);

            // 确保currentActiveCount在合理范围内
            if (currentActiveCount < 0)
            {
                currentActiveCount = 0;
            }
            else if (currentActiveCount > 5)
            {
                currentActiveCount = 5;
            }

            // 重置检查时间，确保加载后立即重新计算
            lastCheckTick = -1;
        }
    }
}
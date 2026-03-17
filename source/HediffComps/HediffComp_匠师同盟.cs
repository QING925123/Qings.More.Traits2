using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 匠师同盟组件
    /// 分级结构：
    /// 1级：少于3人，无加成
    /// 2级：3-4人，有基础加成
    /// 3级：5人，有完整加成
    /// </summary>
    public class HediffComp_CraftsmanAlliance : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_CraftsmanAlliance Props => (HediffCompProperties_CraftsmanAlliance)this.props;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 当前激活的不同匠师数量
        /// </summary>
        private int currentActiveCount = 0;

        /// <summary>
        /// 是否已经显示过二级同盟消息
        /// </summary>
        private bool hasShownLevel2Message = false;

        /// <summary>
        /// 是否已经显示过三级同盟消息
        /// </summary>
        private bool hasShownLevel3Message = false;

        /// <summary>
        /// 是否已经显示过同盟解散消息
        /// </summary>
        private bool hasShownDisbandMessage = false;

        /// <summary>
        /// 组件标签 - 显示不同的格式
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                float severityPercent = Mathf.RoundToInt(this.parent.Severity * 100);

                if (currentActiveCount >= 5)
                {
                    // 5/5 完全同盟
                    return "QING.CraftsmanAlliance.DisplayLevel3".Translate(severityPercent);
                }
                else if (currentActiveCount >= 3)
                {
                    // 3-4/5 基础同盟
                    return "QING.CraftsmanAlliance.DisplayLevel2".Translate(severityPercent, currentActiveCount);
                }
                else
                {
                    // 0-2/5 同盟未激活
                    return "QING.CraftsmanAlliance.DisplayLevel1".Translate(currentActiveCount);
                }
            }
        }

        /// <summary>
        /// 组件描述
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                float severityPercent = Mathf.RoundToInt(this.parent.Severity * 100);
                string tip = "";

                if (currentActiveCount >= 5)
                {
                    tip = "QING.CraftsmanAlliance.TipLevel3".Translate();
                }
                else if (currentActiveCount >= 3)
                {
                    int neededForNext = 5 - currentActiveCount;
                    tip = "QING.CraftsmanAlliance.TipLevel2".Translate(neededForNext);
                }
                else
                {
                    int neededForNext = 3 - currentActiveCount;
                    tip = "QING.CraftsmanAlliance.TipLevel1".Translate(neededForNext);
                }

                tip += "\n" + "QING.CraftsmanAlliance.TipCount".Translate(currentActiveCount);
                tip += "\n" + "QING.CraftsmanAlliance.TipSeverity".Translate(severityPercent);
                tip += "\n\n" + "QING.CraftsmanAlliance.TipList".Translate();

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
                UpdateActiveCraftsmanCount();
                UpdateHediffSeverity();
                lastCheckTick = Find.TickManager.TicksGame;
            }
        }

        /// <summary>
        /// 更新激活的匠师数量
        /// </summary>
        private void UpdateActiveCraftsmanCount()
        {
            if (this.Pawn == null || this.Pawn.Map == null)
                return;

            // 如果不是殖民者，固定显示为1，不进行计算
            if (!this.Pawn.IsColonist)
            {
                currentActiveCount = 1;
                return;
            }

            // 获取当前地图的所有殖民者
            var colonists = this.Pawn.Map.mapPawns.FreeColonists;
            if (colonists == null)
            {
                currentActiveCount = 0;
                // 当没有殖民者时重置消息状态
                if (currentActiveCount == 0)
                {
                    hasShownLevel2Message = false;
                    hasShownLevel3Message = false;
                }
                return;
            }

            // 使用HashSet来确保只计算不同的匠师特性
            HashSet<string> activeTraits = [];

            foreach (var colonist in colonists)
            {
                if (colonist?.story?.traits == null)
                    continue;

                // 检查殖民者是否拥有任何匠师特性
                foreach (var traitDefName in Props.craftsmanTraits)
                {
                    TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
                    if (traitDef != null && colonist.story.traits.HasTrait(traitDef))
                    {
                        activeTraits.Add(traitDefName);
                        break; // 每个殖民者只贡献一个不同的匠师特性
                    }
                }
            }

            int oldCount = currentActiveCount;
            currentActiveCount = activeTraits.Count;

            // 检查是否达到5个（只显示一次）
            if (currentActiveCount >= 5 && !hasShownLevel3Message)
            {
                ShowLevel3Message();
                hasShownLevel3Message = true;
                // 当达到5个时，二级消息也应该标记为已显示
                hasShownLevel2Message = true;
                // 当达到5个时，同盟解散消息应该标记为未显示
                hasShownDisbandMessage = false;
            }
            // 检查是否达到3个（只显示一次，且未达到5个时）
            else if (currentActiveCount >= 3 && !hasShownLevel2Message && !hasShownLevel3Message)
            {
                ShowLevel2Message();
                hasShownLevel2Message = true;
                // 当达到3个时，同盟解散消息应该标记为未显示
                hasShownDisbandMessage = false;
            }
            // 如果数量下降到0，显示同盟解散消息
            else if (currentActiveCount == 0 && oldCount >= 3 && !hasShownDisbandMessage)
            {
                ShowDisbandMessage();
                hasShownDisbandMessage = true;
            }
            // 如果数量下降，重置消息状态
            else if (currentActiveCount < 3)
            {
                hasShownLevel2Message = false;
                // 如果从5个下降到少于5个，重置三级消息状态
                if (oldCount >= 5 && currentActiveCount < 5)
                {
                    hasShownLevel3Message = false;
                }
            }
            // 如果从5个下降到3-4个，只重置三级消息状态
            else if (oldCount >= 5 && currentActiveCount < 5)
            {
                hasShownLevel3Message = false;
            }
        }

        /// <summary>
        /// 显示二级同盟消息
        /// </summary>
        private void ShowLevel2Message()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.CraftsmanAlliance.MessageLevel2".Translate(),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示三级同盟消息
        /// </summary>
        private void ShowLevel3Message()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.CraftsmanAlliance.MessageLevel3".Translate(),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示同盟解散消息
        /// </summary>
        private void ShowDisbandMessage()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.CraftsmanAlliance.MessageDisband".Translate(),
                    this.Pawn, MessageTypeDefOf.NegativeEvent);
            }
        }

        /// <summary>
        /// 根据激活的匠师数量更新健康状态严重程度
        /// </summary>
        private void UpdateHediffSeverity()
        {
            if (this.parent == null)
                return;

            // 如果不是殖民者，固定严重度为20%（1个匠师）
            if (!this.Pawn.IsColonist)
            {
                this.parent.Severity = 0.2f;
                return;
            }

            // 根据规则计算严重程度：
            // 每凑齐一个匠师增加20%严重程度
            // 3个匠师 = 60% -> 等级二
            // 5个匠师 = 100% -> 等级三
            float targetSeverity = currentActiveCount * 0.20f;

            // 确保严重程度在0-1之间
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            // 直接设置严重程度
            this.parent.Severity = targetSeverity;
        }

        /// <summary>
        /// 检查组件是否应该被移除
        /// </summary>
        public override bool CompShouldRemove
        {
            get
            {
                // 如果Pawn不再有效，移除组件
                if (this.Pawn == null || this.Pawn.Dead || this.Pawn.Map == null)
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
            UpdateActiveCraftsmanCount();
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
            Scribe_Values.Look(ref hasShownLevel2Message, "hasShownLevel2Message", false);
            Scribe_Values.Look(ref hasShownLevel3Message, "hasShownLevel3Message", false);
            Scribe_Values.Look(ref hasShownDisbandMessage, "hasShownDisbandMessage", false);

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

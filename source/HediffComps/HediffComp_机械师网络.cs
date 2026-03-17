using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 机械师网络羁绊组件
    /// 设计原则：
    /// 1. 严重度只与特性计数有关，1个特性=20%严重度
    /// 2. 一个殖民者如果有多个列表特性也只计入1
    /// 3. 每5000刻检查一次
    /// 4. 不保存计数，每次都重新计算
    /// </summary>
    public class HediffComp_MechanistNetworkResonance : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_MechanistNetworkResonance Props =>
            (HediffCompProperties_MechanistNetworkResonance)props;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 当前激活的不同机械师网络特性数量
        /// </summary>
        private int currentActiveCount = 0;

        /// <summary>
        /// 是否已经显示过三级网络消息
        /// </summary>
        private bool hasShownTripleMessage = false;

        /// <summary>
        /// 是否已经显示过五级网络消息
        /// </summary>
        private bool hasShownFullMessage = false;

        /// <summary>
        /// 是否已经显示过网络断开消息
        /// </summary>
        private bool hasShownDisconnectedMessage = false;

        /// <summary>
        /// 缓存的TraitDef数组 - 避免重复的DefDatabase查找
        /// </summary>
        private TraitDef[] cachedTraitDefs = null;

        /// <summary>
        /// 初始化TraitDef缓存
        /// </summary>
        private void InitializeCache()
        {
            if (cachedTraitDefs != null)
                return;

            var traitNames = HediffCompProperties_MechanistNetworkResonance.MECHANIST_NETWORK_TRAITS;
            if (traitNames == null || traitNames.Length == 0)
                return;

            var validDefs = new List<TraitDef>(traitNames.Length);

            foreach (var traitName in traitNames)
            {
                TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitName);
                if (traitDef != null)
                {
                    validDefs.Add(traitDef);
                }
                else
                {
                    Log.Warning($"QING_Traits: 未找到机械师网络特性Def: {traitName}");
                }
            }

            cachedTraitDefs = [.. validDefs];
        }

        /// <summary>
        /// 计算激活的机械师网络特性数量
        /// 规则：一个殖民者如果有多个列表特性也只计入1
        /// </summary>
        private int CalculateActiveMechanistTraits()
        {
            // 如果Pawn无效或不在任何地图上，返回0
            if (this.Pawn == null || this.Pawn.MapHeld == null || this.Pawn.Dead)
            {
                return 0;
            }

            // 如果不是殖民者，固定返回1，不进行计算
            if (!this.Pawn.IsColonist)
            {
                return 1;
            }

            var map = this.Pawn.MapHeld;

            // 只获取友方殖民者，不包括囚犯和敌人
            var colonists = map.mapPawns.FreeColonists;
            if (colonists == null || colonists.Count == 0)
            {
                return 0;
            }

            // 确保缓存已初始化
            InitializeCache();
            if (cachedTraitDefs == null || cachedTraitDefs.Length == 0)
                return 0;

            // 使用HashSet跟踪已发现的特性
            HashSet<TraitDef> foundTraits = [];

            // 遍历殖民者
            for (int i = 0; i < colonists.Count; i++)
            {
                var colonist = colonists[i];
                if (colonist?.story?.traits == null)
                    continue;

                var traits = colonist.story.traits;

                // 遍历缓存的TraitDef
                for (int traitIndex = 0; traitIndex < cachedTraitDefs.Length; traitIndex++)
                {
                    var traitDef = cachedTraitDefs[traitIndex];
                    // 如果这个特性已经发现过了，跳过
                    if (foundTraits.Contains(traitDef))
                        continue;

                    if (traits.HasTrait(traitDef))
                    {
                        foundTraits.Add(traitDef);

                        // 如果已经找到所有特性，提前返回
                        if (foundTraits.Count >= cachedTraitDefs.Length)
                        {
                            return foundTraits.Count;
                        }

                        // 跳出内层循环，检查下一个殖民者
                        break;
                    }
                }
            }

            return foundTraits.Count;
        }

        /// <summary>
        /// 根据激活的特性数量更新严重度
        /// 规则：1个特性=20%严重度，不受其他条件影响
        /// </summary>
        private void UpdateHediffSeverity()
        {
            if (this.Pawn == null)
                return;

            // 如果不是殖民者，固定严重度为20%（1个特性）
            if (!this.Pawn.IsColonist)
            {
                this.parent.Severity = 0.2f;
                return;
            }

            // 计算当前激活的特性数量
            int activeCount = CalculateActiveMechanistTraits();

            // 每有一个特性增加20%严重度
            // 1个特性 = 20%，2个特性 = 40%，3个特性 = 60%，4个特性 = 80%，5个特性 = 100%
            float targetSeverity = activeCount * 0.20f;
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            this.parent.Severity = targetSeverity;

            // 检查是否达到5个（只显示一次）
            if (activeCount >= 5 && !hasShownFullMessage)
            {
                ShowFullResonanceMessage();
                hasShownFullMessage = true;
                // 当达到5个时，三级消息也应该标记为已显示
                hasShownTripleMessage = true;
                // 当达到5个时，网络断开消息应该标记为未显示
                hasShownDisconnectedMessage = false;
            }
            // 检查是否达到3个（只显示一次，且未达到5个时）
            else if (activeCount >= 3 && !hasShownTripleMessage && !hasShownFullMessage)
            {
                ShowTripleResonanceMessage();
                hasShownTripleMessage = true;
                // 当达到3个时，网络断开消息应该标记为未显示
                hasShownDisconnectedMessage = false;
            }
            // 如果数量下降到0，显示网络断开消息
            else if (activeCount == 0 && currentActiveCount >= 3 && !hasShownDisconnectedMessage)
            {
                ShowDisconnectedMessage();
                hasShownDisconnectedMessage = true;
            }
            // 如果数量下降，重置消息状态
            else if (activeCount < 3)
            {
                hasShownTripleMessage = false;
                // 如果从5个下降到少于5个，重置五级消息状态
                if (currentActiveCount >= 5 && activeCount < 5)
                {
                    hasShownFullMessage = false;
                }
            }
            // 如果从5个下降到3-4个，只重置五级消息状态
            else if (currentActiveCount >= 5 && activeCount < 5)
            {
                hasShownFullMessage = false;
            }

            // 更新当前计数
            currentActiveCount = activeCount;
        }

        /// <summary>
        /// 显示三重共鸣消息
        /// </summary>
        private void ShowTripleResonanceMessage()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.MechanistNetworkResonance.MessageTriple".Translate(),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示完全共鸣消息
        /// </summary>
        private void ShowFullResonanceMessage()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.MechanistNetworkResonance.MessageFull".Translate(),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示网络断开消息
        /// </summary>
        private void ShowDisconnectedMessage()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.MechanistNetworkResonance.MessageDisconnected".Translate(),
                    this.Pawn, MessageTypeDefOf.NegativeEvent);
            }
        }

        /// <summary>
        /// 每5000刻检查一次
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 如果Pawn无效，直接返回
            if (this.Pawn == null || this.Pawn.MapHeld == null || this.Pawn.Dead)
                return;

            // 定期检查（使用可配置的间隔）
            int checkInterval = Props?.checkIntervalTicks ?? 5000;
            int currentTick = Find.TickManager.TicksGame;

            if (currentTick > lastCheckTick + checkInterval || lastCheckTick == -1)
            {
                lastCheckTick = currentTick;
                UpdateHediffSeverity();
            }
        }

        /// <summary>
        /// 当组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);

            // 立即更新，避免默认严重度导致的界面错误
            // 初始化缓存
            InitializeCache();

            // 更新严重度
            UpdateHediffSeverity();

            // 设置初始检查时间
            lastCheckTick = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 组件描述
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                // 重新计算当前激活的特性数量
                int activeCount = CalculateActiveMechanistTraits();

                // 确保严重度在0-1范围内
                float clampedSeverity = Mathf.Clamp(this.parent.Severity, 0f, 1f);
                float severityPercent = Mathf.RoundToInt(clampedSeverity * 100);
                string tip = "";

                // 根据activeCount判断网络等级
                if (activeCount >= 5)
                {
                    tip = "QING.MechanistNetworkResonance.TipFull".Translate();
                }
                else if (activeCount >= 3)
                {
                    int neededForNext = 5 - activeCount;
                    tip = "QING.MechanistNetworkResonance.TipStage2".Translate(neededForNext);
                }
                else
                {
                    int neededForNext = 3 - activeCount;
                    tip = "QING.MechanistNetworkResonance.TipStage1".Translate(neededForNext);
                }

                tip += "\n" + "QING.MechanistNetworkResonance.TipCount".Translate(activeCount);
                tip += "\n" + "QING.MechanistNetworkResonance.TipSeverity".Translate(severityPercent);

                // 添加机械师网络成员列表
                tip += "\n\n" + "QING.MechanistNetworkResonance.TraitList".Translate();

                return tip;
            }
        }

        /// <summary>
        /// 组件标签 - 显示不同的格式
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                // 重新计算当前激活的特性数量
                int activeCount = CalculateActiveMechanistTraits();

                // 确保严重度在0-1范围内
                float clampedSeverity = Mathf.Clamp(this.parent.Severity, 0f, 1f);
                float severityPercent = Mathf.RoundToInt(clampedSeverity * 100);

                string label = "";

                if (activeCount >= 5)
                {
                    // 五级网络
                    label = "QING.MechanistNetworkResonance.DisplayFull".Translate(severityPercent);
                }
                else if (activeCount >= 3)
                {
                    // 三级网络
                    label = "QING.MechanistNetworkResonance.DisplayStage1".Translate(activeCount, 5);
                }
                else
                {
                    // 网络未连接
                    label = "QING.MechanistNetworkResonance.DisplayStage0".Translate(activeCount, 3);
                }

                return label;
            }
        }

        /// <summary>
        /// 保存游戏数据
        /// 不保存计数，每次都重新计算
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

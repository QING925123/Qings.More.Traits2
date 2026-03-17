using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 交叉火力网组件 - 高度优化版本
    /// 优化要点：
    /// 1. 检查频率从2500刻降低到5000刻
    /// 2. 缓存TraitDef对象避免重复查找
    /// 3. 消除List分配，使用直接计数
    /// 4. 添加智能缓存机制
    /// 5. 只对友方殖民者生效
    /// </summary>
    public class HediffComp_CrossfireNetwork : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_CrossfireNetwork Props =>
            (HediffCompProperties_CrossfireNetwork)props;

        /// <summary>
        /// 当前拥有铅火风暴特性的人数
        /// </summary>
        private int activeCount = 0;

        /// <summary>
        /// 当前网络等级
        /// </summary>
        private int currentStage = 0;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 是否已经显示过一级网络消息
        /// </summary>
        private bool hasShownStage1Message = false;

        /// <summary>
        /// 是否已经显示过二级网络消息
        /// </summary>
        private bool hasShownStage2Message = false;

        /// <summary>
        /// 是否已经显示过三级网络消息
        /// </summary>
        private bool hasShownStage3Message = false;

        /// <summary>
        /// 缓存的铅火风暴TraitDef - 避免重复的DefDatabase查找
        /// </summary>
        private TraitDef cachedLeadFirestormTrait = null;

        /// <summary>
        /// 缓存上一次计算的结果
        /// </summary>
        private int lastColonistCount = 0;
        private int lastColonistTick = -1;
        private int cachedActiveCount = 0;

        /// <summary>
        /// 只对友方殖民者生效：检查Pawn是否符合条件
        /// </summary>
        private bool IsValidPawn
        {
            get
            {
                // 检查1：Pawn必须存在
                if (this.Pawn == null)
                    return false;

                // 检查2：Pawn必须在某个地图上
                if (this.Pawn.MapHeld == null)
                    return false;

                // 检查3：Pawn必须是活着的
                if (this.Pawn.Dead)
                    return false;

                return true;
            }
        }

        /// <summary>
        /// 初始化TraitDef缓存
        /// </summary>
        private void InitializeCache()
        {
            if (cachedLeadFirestormTrait != null)
                return;

            cachedLeadFirestormTrait = DefDatabase<TraitDef>.GetNamedSilentFail(
                HediffCompProperties_CrossfireNetwork.LEAD_FIRESTORM_TRAIT);

            if (cachedLeadFirestormTrait == null)
            {
                Log.Warning($"QING_Traits: 未找到铅火风暴特性Def: {HediffCompProperties_CrossfireNetwork.LEAD_FIRESTORM_TRAIT}");
            }
        }

        /// <summary>
        /// 高效计算拥有铅火风暴特性的人数
        /// </summary>
        private int CountLeadFirestormTraits()
        {
            // 如果Pawn无效或不在任何地图上，返回0
            if (!IsValidPawn || this.Pawn.MapHeld == null)
                return 0;

            // 如果不是殖民者，固定返回1，不进行计算
            if (!this.Pawn.IsColonist)
                return 1;

            var map = this.Pawn.MapHeld;

            // 只获取友方殖民者，不包括囚犯和敌人
            var colonists = map.mapPawns.FreeColonists;
            if (colonists == null || colonists.Count == 0)
                return 0;

            int colonistCount = colonists.Count;

            // 检查是否可以复用缓存结果
            if (colonistCount == lastColonistCount &&
                Find.TickManager.TicksGame - lastColonistTick < 2500) // 2.5小时内
            {
                return cachedActiveCount;
            }

            // 确保缓存已初始化
            InitializeCache();
            if (cachedLeadFirestormTrait == null)
                return 0;

            int count = 0;

            // 直接遍历计数，避免LINQ和List分配
            for (int i = 0; i < colonists.Count; i++)
            {
                var colonist = colonists[i];

                // 快速检查：殖民者必须有故事组件和特性组件
                if (colonist?.story?.traits == null)
                    continue;

                // 检查是否拥有铅火风暴特性
                if (colonist.story.traits.HasTrait(cachedLeadFirestormTrait))
                {
                    count++;
                }
            }

            // 更新缓存
            lastColonistCount = colonistCount;
            cachedActiveCount = count;
            lastColonistTick = Find.TickManager.TicksGame;

            return count;
        }

        /// <summary>
        /// 根据人数更新严重度
        /// </summary>
        private void UpdateHediffSeverity()
        {
            if (this.parent == null)
                return;

            // 如果不是殖民者，固定严重度为20%（1人）
            if (!this.Pawn.IsColonist)
            {
                this.parent.Severity = 0.2f;
                return;
            }

            // 计算严重度（基于人数占最大人数的比例）
            // 9人 = 100%，6人 = 66%，3人 = 33%
            float targetSeverity = (float)activeCount / Props.maxForFull;

            // 确保严重程度在0-1之间
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            // 直接设置严重程度
            this.parent.Severity = targetSeverity;
        }

        /// <summary>
        /// 更新网络状态
        /// </summary>
        private void UpdateNetworkStage()
        {
            // 如果Pawn无效，重置状态并返回
            if (!IsValidPawn)
            {
                activeCount = 0;
                currentStage = 0;
                ResetMessageStates();
                return;
            }

            int oldStage = currentStage;
            int oldCount = activeCount;

            // 高效计算当前人数
            activeCount = CountLeadFirestormTraits();

            // 更新严重度
            UpdateHediffSeverity();

            // 确定当前阶段
            if (activeCount >= Props.minForStage3)
            {
                currentStage = 3; // 三级网络
            }
            else if (activeCount >= Props.minForStage2)
            {
                currentStage = 2; // 二级网络
            }
            else if (activeCount >= Props.minForStage1)
            {
                currentStage = 1; // 一级网络
            }
            else
            {
                currentStage = 0; // 网络未激活
            }

            // 如果阶段发生变化，发送消息
            if (oldStage != currentStage)
            {
                SendStageChangeMessage(oldStage, currentStage);
            }

            // 更新消息显示状态
            UpdateMessageStates(oldStage, oldCount);
        }

        /// <summary>
        /// 更新消息显示状态
        /// </summary>
        private void UpdateMessageStates(int oldStage, int oldCount)
        {
            // 检查是否达到三级网络
            if (activeCount >= Props.minForStage3 && !hasShownStage3Message)
            {
                ShowStage3Message();
                hasShownStage3Message = true;
                hasShownStage1Message = true;
                hasShownStage2Message = true;
            }
            // 检查是否达到二级网络
            else if (activeCount >= Props.minForStage2 && !hasShownStage2Message)
            {
                ShowStage2Message();
                hasShownStage2Message = true;
                hasShownStage1Message = true;
            }
            // 检查是否达到一级网络
            else if (activeCount >= Props.minForStage1 && !hasShownStage1Message)
            {
                ShowStage1Message();
                hasShownStage1Message = true;
            }

            // 如果人数下降，重置对应阶段的消息状态
            UpdateMessageResetStates(oldStage, oldCount);
        }

        /// <summary>
        /// 根据人数下降重置消息状态
        /// </summary>
        private void UpdateMessageResetStates(int oldStage, int oldCount)
        {
            // 如果人数下降到少于一级网络要求
            if (activeCount < Props.minForStage1)
            {
                hasShownStage1Message = false;
                hasShownStage2Message = false;
                hasShownStage3Message = false;
            }
            // 如果从三级网络下降到少于三级
            else if (oldStage >= 3 && currentStage < 3)
            {
                hasShownStage3Message = false;
            }
            // 如果从二级网络下降到少于二级
            else if (oldStage >= 2 && currentStage < 2)
            {
                hasShownStage2Message = false;
                hasShownStage3Message = false;
            }
        }

        /// <summary>
        /// 重置消息显示状态
        /// </summary>
        private void ResetMessageStates()
        {
            if (activeCount == 0)
            {
                hasShownStage1Message = false;
                hasShownStage2Message = false;
                hasShownStage3Message = false;
            }
        }

        /// <summary>
        /// 显示一级网络消息
        /// </summary>
        private void ShowStage1Message()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.CrossfireNetwork.MessageStage1".Translate(activeCount),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示二级网络消息
        /// </summary>
        private void ShowStage2Message()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.CrossfireNetwork.MessageStage2".Translate(activeCount),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 显示三级网络消息
        /// </summary>
        private void ShowStage3Message()
        {
            if (this.Pawn != null)
            {
                Messages.Message("QING.CrossfireNetwork.MessageStage3".Translate(activeCount),
                    this.Pawn, MessageTypeDefOf.PositiveEvent);
            }
        }

        /// <summary>
        /// 发送阶段变化消息
        /// </summary>
        private void SendStageChangeMessage(int oldStage, int newStage)
        {
            if (newStage == 0 && oldStage > 0)
            {
                // 网络断开
                Messages.Message("QING.CrossfireNetwork.MessageDeactivated".Translate(),
                    MessageTypeDefOf.NeutralEvent);
            }
        }

        /// <summary>
        /// 每刻更新
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 如果Pawn无效，直接返回
            if (!IsValidPawn)
                return;

            // 定期检查（使用可配置的间隔）
            int checkInterval = Props?.checkIntervalTicks ?? 5000;
            if (Find.TickManager.TicksGame > lastCheckTick + checkInterval || lastCheckTick == -1)
            {
                lastCheckTick = Find.TickManager.TicksGame;
                UpdateNetworkStage();
            }
        }

        /// <summary>
        /// 当组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);

            // 延迟一帧更新，确保所有殖民者已加载
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                // 初始化缓存
                InitializeCache();

                // 更新状态
                UpdateNetworkStage();

                // 设置初始检查时间
                lastCheckTick = Find.TickManager.TicksGame;
            });
        }

        /// <summary>
        /// 检查组件是否应该被移除
        /// </summary>
        public override bool CompShouldRemove
        {
            get
            {
                // 如果Pawn不再是有效的殖民者，移除组件
                if (!IsValidPawn)
                {
                    return true;
                }

                return base.CompShouldRemove;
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

                if (activeCount >= Props.minForStage3)
                {
                    tip = "QING.CrossfireNetwork.TipStage3".Translate();
                }
                else if (activeCount >= Props.minForStage2)
                {
                    int neededForNext = Props.minForStage3 - activeCount;
                    tip = "QING.CrossfireNetwork.TipStage2".Translate(neededForNext);
                }
                else if (activeCount >= Props.minForStage1)
                {
                    int neededForNext = Props.minForStage2 - activeCount;
                    tip = "QING.CrossfireNetwork.TipStage1".Translate(neededForNext);
                }
                else
                {
                    int neededForNext = Props.minForStage1 - activeCount;
                    tip = "QING.CrossfireNetwork.TipStage0".Translate(neededForNext);
                }

                tip += "\n" + "QING.CrossfireNetwork.TipCount".Translate(activeCount);
                tip += "\n" + "QING.CrossfireNetwork.TipSeverity".Translate(severityPercent);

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
                float severityPercent = Mathf.RoundToInt(this.parent.Severity * 100);

                if (activeCount >= Props.minForStage3)
                {
                    // 三级网络 (9/9)
                    return "QING.CrossfireNetwork.DisplayStage3".Translate(activeCount, Props.maxForFull);
                }
                else if (activeCount >= Props.minForStage2)
                {
                    // 二级网络 (6/9)
                    return "QING.CrossfireNetwork.DisplayStage2".Translate(activeCount, Props.maxForFull);
                }
                else if (activeCount >= Props.minForStage1)
                {
                    // 一级网络 (3/9)
                    return "QING.CrossfireNetwork.DisplayStage1".Translate(activeCount, Props.maxForFull);
                }
                else
                {
                    // 网络未激活 (1/3)
                    return "QING.CrossfireNetwork.DisplayStage0".Translate(activeCount, Props.minForStage1);
                }
            }
        }

        /// <summary>
        /// 保存游戏数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref activeCount, "activeCount", 0);
            Scribe_Values.Look(ref currentStage, "currentStage", 0);
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick", -1);
            Scribe_Values.Look(ref hasShownStage1Message, "hasShownStage1Message", false);
            Scribe_Values.Look(ref hasShownStage2Message, "hasShownStage2Message", false);
            Scribe_Values.Look(ref hasShownStage3Message, "hasShownStage3Message", false);
            Scribe_Values.Look(ref lastColonistCount, "lastColonistCount", 0);
            Scribe_Values.Look(ref cachedActiveCount, "cachedActiveCount", 0);
            Scribe_Values.Look(ref lastColonistTick, "lastColonistTick", -1);

            // cachedLeadFirestormTrait不需要保存，它可以从静态字符串重新生成
        }
    }
}
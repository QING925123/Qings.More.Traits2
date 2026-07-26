using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 羁绊组件
    /// 基于特性列表的羁绊健康状态组件
    /// </summary>
    public class HediffComp_QING_TraitBond : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_QING_TraitBond Props => (HediffCompProperties_QING_TraitBond)props;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 当前已激活的特性数量
        /// </summary>
        private int currentActivatedCount = 0;

        /// <summary>
        /// 当前等级索引
        /// </summary>
        private int currentStageIndex = -1;

        /// <summary>
        /// 每个等级的消息是否已显示
        /// </summary>
        private List<bool> stageMessageShown = [];

        /// <summary>
        /// 组件标签 - 显示当前进度
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                float severityPercent = Mathf.RoundToInt(parent.Severity * 100);
                
                if (Props.mode == TraitBondMode.SingleTrait)
                {
                    return $"「{currentActivatedCount}人 {severityPercent}%」";
                }
                else
                {
                    int totalTraits = Props.bondTraits.Count;
                    return $"「{currentActivatedCount}/{totalTraits} {severityPercent}%」";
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
                string tip = "";

                // 显示当前等级描述
                if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count)
                {
                    var stage = Props.stages[currentStageIndex];
                    string descText = GetStageDescription(stage);
                    if (!string.IsNullOrEmpty(descText))
                    {
                        tip += descText + "\n\n";
                    }
                }

                if (Props.mode == TraitBondMode.SingleTrait)
                {
                    // 单特性模式：显示收集进度
                    tip += "QING.TraitBond.SingleTrait.CurrentProgress".Translate(currentActivatedCount);

                    // 显示距离下个等级还需要多少人
                    if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count - 1)
                    {
                        int nextStageIndex = currentStageIndex + 1;
                        int nextStageMinCount = Props.stages[nextStageIndex].minTraitCount;
                        int needed = nextStageMinCount - currentActivatedCount;
                        if (needed > 0)
                        {
                            tip += "\n" + "QING.TraitBond.SingleTrait.NeededForNextStage".Translate(needed);
                        }
                    }

                    // 显示特性名称
                    if (!string.IsNullOrEmpty(Props.singleTraitDefName))
                    {
                        TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(Props.singleTraitDefName);
                        if (traitDef != null)
                        {
                            tip += "\n\n" + "QING.TraitBond.SingleTrait.TraitName".Translate(GetTraitLabel(traitDef));
                        }
                    }
                }
                else
                {
                    // 多特性模式：原有逻辑
                    // 显示当前收集进度
                    int totalTraits = Props.bondTraits.Count;
                    tip += "QING.TraitBond.CurrentProgress".Translate(currentActivatedCount, totalTraits);

                    // 显示距离下个等级还需要多少特性
                    if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count - 1)
                    {
                        int nextStageIndex = currentStageIndex + 1;
                        int nextStageMinCount = Props.stages[nextStageIndex].minTraitCount;
                        int needed = nextStageMinCount - currentActivatedCount;
                        if (needed > 0)
                        {
                            tip += "\n" + "QING.TraitBond.NeededForNextStage".Translate(needed);
                        }
                    }

                    // 显示特性列表
                    tip += "\n\n" + "QING.TraitBond.TraitList".Translate();
                    for (int i = 0; i < Props.bondTraits.Count; i++)
                    {
                        string traitDefName = Props.bondTraits[i];
                        TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);

                        if (traitDef != null)
                        {
                            string traitLabel = GetTraitLabel(traitDef);
                            // 只有当特性标签不为空时才添加到列表
                            if (!string.IsNullOrEmpty(traitLabel))
                            {
                                // 检查该特性是否已激活，显示对应的符号
                                if (IsTraitActivated(traitDefName))
                                {
                                    traitLabel += " <color={Props.highlightColor}>√</color>";
                                }
                                else
                                {
                                    traitLabel += " ×";
                                }
                                tip += $"\n• {traitLabel}";
                            }
                        }
                    }
                }

                return tip;
            }
        }

        /// <summary>
        /// 获取特性标签
        /// </summary>
        private string GetTraitLabel(TraitDef traitDef)
        {
            if (traitDef == null)
                return "";

            // 尝试获取第一个degree的标签
            if (traitDef.degreeDatas != null && traitDef.degreeDatas.Count > 0)
            {
                string label = traitDef.degreeDatas[0].LabelCap;
                if (!string.IsNullOrEmpty(label))
                {
                    return label;
                }
            }

            // 如果degree标签为空，使用特性定义的标签
            string traitLabel = traitDef.LabelCap;
            
            // 如果特性标签也为空，使用defName
            if (string.IsNullOrEmpty(traitLabel))
            {
                traitLabel = traitDef.defName;
            }

            return traitLabel;
        }

        /// <summary>
        /// 检查指定特性是否已激活
        /// </summary>
        private bool IsTraitActivated(string traitDefName)
        {
            if (Pawn?.Map == null || !Pawn.IsColonist)
                return false;

            var colonists = Pawn.Map.mapPawns.FreeColonists;
            if (colonists == null)
                return false;

            TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            if (traitDef == null)
                return false;

            // 检查是否有殖民者拥有该特性
            foreach (var colonist in colonists)
            {
                if (colonist?.story?.traits == null)
                    continue;

                if (colonist.story.traits.HasTrait(traitDef))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 获取等级描述文本
        /// </summary>
        private string GetStageDescription(BondStageConfig stage)
        {
            // 优先使用自然语言
            if (!string.IsNullOrEmpty(stage.description))
            {
                return stage.description;
            }
            // 其次使用翻译键
            if (!string.IsNullOrEmpty(stage.descriptionKey))
            {
                return stage.descriptionKey.Translate();
            }
            return "";
        }

        /// <summary>
        /// 组件初始化时调用
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            InitializeStageMessages();
        }

        /// <summary>
        /// 组件被移除时调用 - 清理全局状态
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            BondStageState.RemovePawn(Pawn, parent.def.defName);
        }

        /// <summary>
        /// 初始化等级消息状态
        /// </summary>
        private void InitializeStageMessages()
        {
            stageMessageShown.Clear();
            for (int i = 0; i < Props.stages.Count; i++)
            {
                stageMessageShown.Add(false);
            }
        }

        /// <summary>
        /// 每帧更新方法
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 定期检查
            int checkInterval = Props?.checkIntervalTicks ?? 5000;
            if (Find.TickManager.TicksGame - lastCheckTick > checkInterval || lastCheckTick == -1)
            {
                UpdateActivatedTraits();
                UpdateHediffSeverity();
                CheckStageChanges();
                lastCheckTick = Find.TickManager.TicksGame;
            }
        }

        /// <summary>
        /// 更新已激活的特性数量
        /// </summary>
        private void UpdateActivatedTraits()
        {
            // 如果不是殖民者，锁定为1，不进行计算，节约性能
            if (!Pawn.IsColonist)
            {
                currentActivatedCount = 1;
                return;
            }

            if (Pawn?.Map == null)
            {
                // 如果没有地图，但还是殖民者，也锁定为1，不移除状态
                currentActivatedCount = 1;
                return;
            }

            // 获取当前地图的所有殖民者
            var colonists = Pawn.Map.mapPawns.FreeColonists;
            if (colonists == null)
            {
                currentActivatedCount = 1;
                return;
            }

            if (Props.mode == TraitBondMode.SingleTrait)
            {
                // 单特性模式：计算拥有该特性的殖民者数量
                int activatedCount = 0;

                // 获取目标特性
                TraitDef targetTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail(Props.singleTraitDefName);
                if (targetTraitDef != null)
                {
                    // 统计拥有该特性的殖民者数量
                    foreach (var colonist in colonists)
                    {
                        if (colonist?.story?.traits != null && colonist.story.traits.HasTrait(targetTraitDef))
                        {
                            activatedCount++;
                        }
                    }
                }

                currentActivatedCount = activatedCount;
            }
            else
            {
                // 多特性模式：原有逻辑
                // 使用HashSet来跟踪已分配的殖民者，确保每个殖民者只贡献一次
                HashSet<Pawn> assignedColonists = [];

                // 遍历配置的特性列表
                int activatedCount = 0;
                for (int i = 0; i < Props.bondTraits.Count; i++)
                {
                    string traitDefName = Props.bondTraits[i];
                    TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);

                    if (traitDef == null)
                        continue;

                    // 寻找一个未分配的、拥有该特性的殖民者
                    foreach (var colonist in colonists)
                    {
                        if (colonist?.story?.traits == null)
                            continue;

                        // 如果这个殖民者已经被分配过，跳过
                        if (assignedColonists.Contains(colonist))
                            continue;

                        // 检查殖民者是否拥有该特性
                        if (colonist.story.traits.HasTrait(traitDef))
                        {
                            activatedCount++;
                            assignedColonists.Add(colonist);
                            break; // 每个特性只分配给一个殖民者
                        }
                    }
                }

                // 计算已激活特性数量
                currentActivatedCount = activatedCount;
            }

            // 确保至少为1，避免状态被移除
            if (currentActivatedCount == 0)
            {
                currentActivatedCount = 1;
            }
        }

        /// <summary>
        /// 根据已激活特性数量更新健康状态严重程度
        /// </summary>
        private void UpdateHediffSeverity()
        {
            if (parent == null)
                return;

            // 根据stages配置设置严重度
            float targetSeverity = 0f;

            // 找到符合当前数量的最高等级
            for (int i = Props.stages.Count - 1; i >= 0; i--)
            {
                if (currentActivatedCount >= Props.stages[i].minTraitCount)
                {
                    targetSeverity = Props.stages[i].severity;
                    break;
                }
            }

            // 确保严重程度在0-1之间
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            // 确保严重度至少为0.01，避免被原生系统移除
            targetSeverity = Mathf.Max(targetSeverity, 0.01f);

            // 直接设置严重程度
            parent.Severity = targetSeverity;
        }

        /// <summary>
        /// 检查等级变化并显示消息
        /// </summary>
        private void CheckStageChanges()
        {
            // 找到当前等级
            int newStageIndex = -1;
            for (int i = Props.stages.Count - 1; i >= 0; i--)
            {
                if (currentActivatedCount >= Props.stages[i].minTraitCount)
                {
                    newStageIndex = i;
                    break;
                }
            }

            // 如果等级发生变化
            if (newStageIndex != currentStageIndex)
            {
                // 如果升级了，显示消息
                if (newStageIndex > currentStageIndex && Props.showMessage)
                {
                    ShowStageMessage(newStageIndex);
                }

                currentStageIndex = newStageIndex;
            }

            // 更新全局状态追踪器（每次检查都更新，确保状态最新）
            BondStageState.UpdateStage(Pawn, parent.def.defName, currentStageIndex, parent.Severity);
        }

        /// <summary>
        /// 显示等级消息
        /// </summary>
        private void ShowStageMessage(int stageIndex)
        {
            // 只在殖民者身上显示消息
            if (Pawn == null || !Pawn.IsColonist)
                return;

            if (stageIndex < 0 || Props?.stages == null || stageIndex >= Props.stages.Count)
                return;

            var stage = Props.stages[stageIndex];
            if (stage == null)
                return;

            string messageText = GetStageMessage(stage);
            
            if (string.IsNullOrEmpty(messageText))
                return;

            // 确保stageMessageShown列表已初始化
            stageMessageShown ??= [];

            // 确保列表长度足够
            while (stageMessageShown.Count < Props.stages.Count)
            {
                stageMessageShown.Add(false);
            }

            // 如果这个等级的消息已经显示过，不再显示
            if (stageMessageShown.Count > stageIndex && stageMessageShown[stageIndex])
                return;

            // 显示消息，如果messageType为null则使用默认值
            MessageTypeDef msgType = stage.messageType ?? MessageTypeDefOf.PositiveEvent;
            Messages.Message(messageText, Pawn, msgType);

            // 标记消息已显示
            if (stageMessageShown.Count > stageIndex)
            {
                stageMessageShown[stageIndex] = true;
            }
        }

        /// <summary>
        /// 获取等级消息文本
        /// </summary>
        private string GetStageMessage(BondStageConfig stage)
        {
            // 优先使用自然语言
            if (!string.IsNullOrEmpty(stage.message))
            {
                return stage.message;
            }
            // 其次使用翻译键
            if (!string.IsNullOrEmpty(stage.messageKey))
            {
                return stage.messageKey.Translate();
            }
            return "";
        }

        /// <summary>
        /// 当组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            // 立即更新，避免默认严重度导致的界面错误
            UpdateActivatedTraits();
            UpdateHediffSeverity();
            // 同步到全局状态追踪器
            BondStageState.UpdateStage(Pawn, parent.def.defName, currentStageIndex, parent.Severity);
        }

        /// <summary>
        /// 保存和加载游戏数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref currentActivatedCount, "currentActivatedCount", 0);
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick", -1);
            Scribe_Values.Look(ref currentStageIndex, "currentStageIndex", -1);
            Scribe_Collections.Look(ref stageMessageShown, "stageMessageShown", LookMode.Value);

            // 确保数据在合理范围内
            if (currentActivatedCount < 0)
            {
                currentActivatedCount = 0;
            }
            else if (Props?.bondTraits != null && currentActivatedCount > Props.bondTraits.Count)
            {
                currentActivatedCount = Props.bondTraits.Count;
            }

            if (currentStageIndex < -1)
            {
                currentStageIndex = -1;
            }
            else if (Props?.stages != null && currentStageIndex >= Props.stages.Count)
            {
                currentStageIndex = Props.stages.Count - 1;
            }

            // 确保stageMessageShown列表已正确初始化
            stageMessageShown ??= [];

            // 如果Props和stages存在，确保列表长度匹配
            if (Props?.stages != null)
            {
                while (stageMessageShown.Count < Props.stages.Count)
                {
                    stageMessageShown.Add(false);
                }
            }

            // 重置检查时间，确保加载后立即重新计算
            lastCheckTick = -1;
        }
    }
}

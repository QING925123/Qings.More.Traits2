using RimWorld;
using Verse;
using System.Collections.Generic;
using UnityEngine;
using System.Text;

namespace QING_Traits
{
    /// <summary>
    /// 羁绊组件
    /// 基于特性列表的羁绊健康状态组件
    ///
    /// 【性能优化 v2.0 — 2026-08-08】
    /// 1. UpdateActivatedTraits 不再独立扫描全地图，改为查询 GlobalBondScanCache 全局缓存
    ///    复杂度从 M × N² 降为 N（M=羁绊种类，N=殖民者数）
    /// 2. 新增 _cachedTraitActivatedMap：本地缓存多特性模式的激活标记
    ///    UI悬停时直接查询本地缓存，不再每次重算分配算法
    /// 3. CompTipStringExtra 改用 StringBuilder，消除字符串拼接的 GC 分配
    /// 4. IsTraitActivated 方法废弃，改为查 _cachedTraitActivatedMap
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

        // ================================================================
        // v2.0 新增：UI本地缓存（解决悬停重复计算问题 — P1优化）
        // ================================================================

        /// <summary>
        /// 多特性模式下每个特性的激活标记（true=√, false=×）
        /// 由 UpdateActivatedTraits 同步写入，CompTipStringExtra 直接读取
        /// 彻底消除 UI 悬停时的全地图扫描
        /// </summary>
        private Dictionary<string, bool> _cachedTraitActivatedMap = [];

        /// <summary>
        /// 单特性模式下的激活人数缓存（和 currentActivatedCount 值相同，单独存一份用于逻辑一致性）
        /// </summary>
        private int _cachedSingleTraitCount = 0;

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
                    return "QING.TraitBond.SingleTrait.BracketLabel".Translate(currentActivatedCount, severityPercent);
                }
                else
                {
                    int totalTraits = Props.bondTraits.Count;
                    return "QING.TraitBond.MultiTrait.BracketLabel".Translate(currentActivatedCount, totalTraits, severityPercent);
                }
            }
        }

        /// <summary>
        /// 组件描述（P1优化：使用 StringBuilder 消除 GC 分配；多特性√×直接读本地缓存）
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                // 使用 StringBuilder 预分配容量，消除字符串拼接的GC分配
                StringBuilder sb = new(512);

                // 显示当前等级描述
                if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count)
                {
                    var stage = Props.stages[currentStageIndex];
                    string descText = GetStageDescription(stage);
                    if (!string.IsNullOrEmpty(descText))
                    {
                        sb.Append(descText);
                        sb.Append("\n\n");
                    }
                }

                if (Props.mode == TraitBondMode.SingleTrait)
                {
                    // 单特性模式：显示收集进度
                    sb.Append("QING.TraitBond.SingleTrait.CurrentProgress".Translate(_cachedSingleTraitCount));

                    // 显示距离下个等级还需要多少人
                    if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count - 1)
                    {
                        int nextStageIndex = currentStageIndex + 1;
                        int nextStageMinCount = Props.stages[nextStageIndex].minTraitCount;
                        int needed = nextStageMinCount - _cachedSingleTraitCount;
                        if (needed > 0)
                        {
                            sb.Append('\n');
                            sb.Append("QING.TraitBond.SingleTrait.NeededForNextStage".Translate(needed));
                        }
                    }

                    // 显示特性名称
                    if (!string.IsNullOrEmpty(Props.singleTraitDefName))
                    {
                        TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(Props.singleTraitDefName);
                        if (traitDef != null)
                        {
                            sb.Append("\n\n");
                            sb.Append("QING.TraitBond.SingleTrait.TraitName".Translate(GetTraitLabel(traitDef)));
                        }
                    }
                }
                else
                {
                    // 多特性模式：原有逻辑 — √× 标记从本地缓存读取，不再扫描全图
                    int totalTraits = Props.bondTraits.Count;
                    sb.Append("QING.TraitBond.CurrentProgress".Translate(currentActivatedCount, totalTraits));

                    // 显示距离下个等级还需要多少特性
                    if (currentStageIndex >= 0 && currentStageIndex < Props.stages.Count - 1)
                    {
                        int nextStageIndex = currentStageIndex + 1;
                        int nextStageMinCount = Props.stages[nextStageIndex].minTraitCount;
                        int needed = nextStageMinCount - currentActivatedCount;
                        if (needed > 0)
                        {
                            sb.Append('\n');
                            sb.Append("QING.TraitBond.NeededForNextStage".Translate(needed));
                        }
                    }

                    // 显示特性列表 — P1优化：√× 直接查 _cachedTraitActivatedMap，零GC零扫描
                    sb.Append("\n\n");
                    sb.Append("QING.TraitBond.TraitList".Translate());

                    for (int i = 0; i < Props.bondTraits.Count; i++)
                    {
                        string traitDefName = Props.bondTraits[i];
                        TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);

                        if (traitDef != null)
                        {
                            string traitLabel = GetTraitLabel(traitDef);
                            if (!string.IsNullOrEmpty(traitLabel))
                            {
                                // ✅ 从本地缓存查激活状态，不再触发全地图扫描
                                bool activated = _cachedTraitActivatedMap.TryGetValue(traitDefName, out bool a) && a;

                                if (activated)
                                {
                                    traitLabel += $" <color={Props.highlightColor}>√</color>";
                                }
                                else
                                {
                                    traitLabel += " ×";
                                }
                                sb.Append("\n• ");
                                sb.Append(traitLabel);
                            }
                        }
                    }
                }

                return sb.ToString();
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
        /// 【v2.0 已废弃】旧的 IsTraitActivated 方法 — 每次悬停都会扫全图
        /// 保留空壳防止编译错误（XML反射/外部Mod如果有调用不会炸），内部直接查缓存
        /// </summary>
        private bool IsTraitActivated(string traitDefName)
        {
            // 防御性：如果缓存未初始化（刚AddHediff时的极短窗口），返回保守值false
            if (_cachedTraitActivatedMap == null)
                return false;

            return _cachedTraitActivatedMap.TryGetValue(traitDefName, out bool activated) && activated;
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
        /// 每帧更新方法（v2.0：Hediff本身不再扫描全图，改成查全局缓存）
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 定期检查（保留原来的节流机制，避免同一轮里不同Hediff因tick相位不同而反复调用全局缓存）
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
        /// v2.0 更新已激活的特性数量
        ///
        /// 【优化前】
        ///   每个Hediff独立扫一遍全地图殖民者，O(M×N²)
        ///   并且每次分配都new HashSet，GC压力很大
        ///
        /// 【优化后】
        ///   查询 GlobalBondScanCache 全局缓存：
        ///   - SingleTrait：GetTraitCount(map, traitDefName) → O(1) 字典查询
        ///   - MultiTrait：GetMultiTraitResult(map, bondTraits) → 同图同羁绊共享计算结果
        ///   同步写入本地 UI 缓存（_cachedTraitActivatedMap / _cachedSingleTraitCount）
        /// </summary>
        private void UpdateActivatedTraits()
        {
            // 如果不是殖民者，锁定为1，不进行计算，节约性能
            if (!Pawn.IsColonist)
            {
                currentActivatedCount = 1;
                _cachedSingleTraitCount = 1;
                return;
            }

            Map map = Pawn?.Map;
            if (map == null)
            {
                // 如果没有地图，但还是殖民者，也锁定为1，不移除状态
                currentActivatedCount = 1;
                _cachedSingleTraitCount = 1;
                return;
            }

            if (Props.mode == TraitBondMode.SingleTrait)
            {
                // 单特性模式：查询全局缓存 → 拥有该特性的殖民者数量（O(1)）
                int count = GlobalBondScanCache.GetTraitCount(map, Props.singleTraitDefName);
                _cachedSingleTraitCount = count;
                currentActivatedCount = count;
            }
            else
            {
                // 多特性模式：查询全局缓存 → 激活数 + 每个特性的激活标记
                // 同一地图、同一份bondTraits只会算一次分配，所有Hediff共享结果
                var result = GlobalBondScanCache.GetMultiTraitResult(map, Props.bondTraits);

                // 更新激活数
                currentActivatedCount = result.ActivatedCount;

                // 同步写入本地UI缓存（深拷贝 activatedMap，避免外部缓存被清时UI读到脏引用）
                _cachedTraitActivatedMap ??= new Dictionary<string, bool>(Props.bondTraits.Count);
                _cachedTraitActivatedMap.Clear();

                if (result.TraitActivatedMap != null)
                {
                    foreach (var kv in result.TraitActivatedMap)
                    {
                        _cachedTraitActivatedMap[kv.Key] = kv.Value;
                    }
                }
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
        /// 当组件被添加到健康状态时调用 — 立即拉取全局缓存，避免默认严重度导致的界面错误
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            // 立即更新（从全局缓存拉取，本身很快）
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

            // 重置检查时间，确保加载后立即重新计算（拉取最新全局缓存）
            lastCheckTick = -1;

            // v2.0 新增：加载后立刻重建本地UI缓存（防止刚加载完悬停时缓存为空显示×）
            // 实际的数值重建会在下一次 UpdateActivatedTraits（lastCheckTick=-1 会立刻触发）时发生
            _cachedTraitActivatedMap ??= [];
        }
    }
}

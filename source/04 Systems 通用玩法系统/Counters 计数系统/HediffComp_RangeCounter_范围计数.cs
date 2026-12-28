using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 通用范围计数组件
    ///
    /// 周期性统计宿主周围指定类型目标的数量，并驱动两种输出：
    ///   1. 层级（二选一）：
    ///      · SeveritySync —— severity 直接同步数量（尸王式，配合 stages.minSeverity 生效）
    ///      · LevelStack  —— 宿主须为 Hediff_QING_Level，达标向目标层数爬升，不达标逐层衰减
    ///   2. 通用奖励（跃迁沿触发）：未达标→达标 执行 activeRewards，达标→未达标 执行 lostRewards
    ///
    /// 每个条目独立统计/独立节流/独立触发，互不影响。
    ///
    /// 【性能优化】
    ///   · 结果缓存 cachedCounts：UI 面板只读缓存，避免每帧全图扫描
    ///   · 同 tick 内同源合并：相同 (类型, 半径) 的多个条目只扫描一次
    ///   · 单次遍历填充多类型：Enemies/Allies/AllPawns 共用一次 AllPawnsSpawned 遍历
    /// </summary>
    public class HediffComp_QING_RangeCounter : HediffComp
    {
        /// <summary>强类型配置引用</summary>
        public HediffCompProperties_QING_RangeCounter Props => (HediffCompProperties_QING_RangeCounter)props;

        /// <summary>各条目的达标状态（Key=条目索引，用于跃迁沿检测与存档）</summary>
        private readonly Dictionary<int, bool> activeStates = [];

        /// <summary>各条目的数量缓存（Key=条目索引，供 UI 显示，避免每帧扫描）</summary>
        private readonly Dictionary<int, int> cachedCounts = [];

        #region 扫描期复用缓冲（消除每次触发的容器分配）

        // 每次达到检查间隔都会跑一次「收集 → 扫描 → 处理」。
        // 旧实现每轮都 new 出 toProcess(List) + counts(Dictionary) + need(字典) + （每种目标类型一个）List<float>，
        // 而这些容器的生命周期只有一轮 —— 改为实例字段复用后，稳态下这条路径零分配。
        //
        // 注意：以下是「单轮临时状态」，不可重入。目前只有 CompPostTick 一处驱动，
        // 且 ProcessEntry 的奖励回调不会再触发本组件的扫描，因此实例字段是安全的
        // （即便重入，另一个 hediff 实例用的是它自己的缓冲，不会互相踩）。

        /// <summary>本轮需要处理的条目（复用缓冲）</summary>
        private readonly List<(int index, RangeCountEntry entry)> toProcessBuffer = [];

        /// <summary>本轮各 (目标类型, 半径) 的计数结果（复用缓冲）</summary>
        private readonly Dictionary<(RangeCountTargetType, float), int> countsBuffer = [];

        /// <summary>各目标类型本轮需要扫描的半径列表（复用缓冲；值列表每轮清空后继续用）</summary>
        private readonly Dictionary<RangeCountTargetType, List<float>> needRadiiBuffer = [];

        /// <summary>本轮真正用到的目标类型（用于区分「上一轮残留的键」与「本轮需要扫描」）</summary>
        private readonly List<RangeCountTargetType> usedTargetTypesBuffer = [];

        #endregion

        #region 生命周期

        public override void CompPostMake()
        {
            base.CompPostMake();
            // 初始化所有条目的达标状态与数量缓存
            for (int i = 0; i < Props.entries.Count; i++)
            {
                activeStates[i] = false;
                cachedCounts[i] = 0;
            }
        }

        /// <summary>
        /// 每 tick 节流处理：收集本次命中检查间隔的条目 → 合并扫描一次 → 逐个处理。
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            Pawn pawn = base.Pawn;
            if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null) return;
            if (Props.entries == null || Props.entries.Count == 0) return;

            // ===== 1. 收集本次需要处理的条目（各条目独立节流间隔） =====
            toProcessBuffer.Clear();
            for (int i = 0; i < Props.entries.Count; i++)
            {
                RangeCountEntry entry = Props.entries[i];
                if (entry == null) continue;
                if (!pawn.IsHashIntervalTick(entry.checkIntervalTicks)) continue;
                toProcessBuffer.Add((i, entry));
            }
            if (toProcessBuffer.Count == 0) return;

            // ===== 2. 合并扫描：一次遍历填充所有需要 (类型, 半径) 的计数（结果写入 countsBuffer） =====
            CollectCounts(pawn, toProcessBuffer);

            // ===== 3. 逐个条目处理（层级应用 + 跃迁奖励），并写入缓存 =====
            foreach ((int index, RangeCountEntry entry) in toProcessBuffer)
            {
                int count = countsBuffer.TryGetValue((entry.targetType, entry.radius), out int c) ? c : 0;
                ProcessEntry(index, entry, pawn, count);
            }
        }

        /// <summary>存档：保存各条目达标状态（保证读档后跃迁沿不误触发）</summary>
        public override void CompExposeData()
        {
            base.CompExposeData();

            // 存档为 List 简化 Scribe 处理
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                List<bool> saveList = [];
                for (int i = 0; i < Props.entries.Count; i++)
                {
                    saveList.Add(activeStates.TryGetValue(i, out bool a) && a);
                }
                Scribe_Collections.Look(ref saveList, "activeStates", LookMode.Value);
            }
            else if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                List<bool> loadList = [];
                Scribe_Collections.Look(ref loadList, "activeStates", LookMode.Value);
                activeStates.Clear();
                for (int i = 0; i < Props.entries.Count; i++)
                {
                    bool wasActive = loadList != null && i < loadList.Count && loadList[i];
                    activeStates[i] = wasActive;
                }
            }
        }

        #endregion

        #region 合并扫描

        /// <summary>
        /// 单次合并扫描：为所有需要 (类型, 半径) 组合填充计数。
        ///   · 尸体走 listerThings 高效集合，一次遍历
        ///   · 囚犯/殖民者走各自专用集合
        ///   · Enemies/Allies/AllPawns 共用一次 AllPawnsSpawned 遍历
        /// </summary>
        private void CollectCounts(Pawn pawn, List<(int index, RangeCountEntry entry)> toProcess)
        {
            Map map = pawn.Map;
            IntVec3 center = pawn.Position;

            // ===== 复用缓冲：先清空（消除「每轮新建容器」的分配） =====
            countsBuffer.Clear();
            usedTargetTypesBuffer.Clear();
            // 半径列表全部清空后继续复用；本轮到底用哪些类型由 usedTargetTypesBuffer 记录，
            // 因此字典里残留的旧键不会被误判成「本轮需要扫描」
            foreach (KeyValuePair<RangeCountTargetType, List<float>> kv in needRadiiBuffer)
            {
                kv.Value.Clear();
            }

            // ===== 收集需要扫描的 (类型 → 半径列表) =====
            // 同一 (类型, 半径) 只登记一次，由 radii.Contains 保证去重
            foreach ((_, RangeCountEntry entry) in toProcess)
            {
                if (!needRadiiBuffer.TryGetValue(entry.targetType, out List<float> radii))
                {
                    radii = [];
                    needRadiiBuffer[entry.targetType] = radii;
                }
                if (!usedTargetTypesBuffer.Contains(entry.targetType))
                {
                    usedTargetTypesBuffer.Add(entry.targetType);
                }
                if (!radii.Contains(entry.radius)) radii.Add(entry.radius);
            }

            // ===== 尸体：listerThings 一次遍历 =====
            if (usedTargetTypesBuffer.Contains(RangeCountTargetType.Corpses))
            {
                List<float> corpseRadii = needRadiiBuffer[RangeCountTargetType.Corpses];
                foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse))
                {
                    if (t == null || !t.Spawned) continue;
                    for (int i = 0; i < corpseRadii.Count; i++)
                    {
                        if (!t.Position.InHorDistOf(center, corpseRadii[i])) continue;
                        countsBuffer[(RangeCountTargetType.Corpses, corpseRadii[i])] =
                            countsBuffer.TryGetValue((RangeCountTargetType.Corpses, corpseRadii[i]), out int cc) ? cc + 1 : 1;
                    }
                }
            }

            // ===== 囚犯 / 殖民者：各自专用集合 =====
            FillDedicated(pawn, map, center,
                RangeCountTargetType.Prisoners, map.mapPawns.PrisonersOfColonySpawned);
            FillDedicated(pawn, map, center,
                RangeCountTargetType.Colonists, map.mapPawns.FreeColonistsSpawned);

            // ===== Enemies / Allies / AllPawns：共用一次 AllPawnsSpawned 遍历 =====
            bool scanEnemies = usedTargetTypesBuffer.Contains(RangeCountTargetType.Enemies);
            bool scanAllies = usedTargetTypesBuffer.Contains(RangeCountTargetType.Allies);
            bool scanAllPawns = usedTargetTypesBuffer.Contains(RangeCountTargetType.AllPawns);
            if (scanEnemies || scanAllies || scanAllPawns)
            {
                List<float> eRadii = scanEnemies ? needRadiiBuffer[RangeCountTargetType.Enemies] : null;
                List<float> aRadii = scanAllies ? needRadiiBuffer[RangeCountTargetType.Allies] : null;
                List<float> pRadii = scanAllPawns ? needRadiiBuffer[RangeCountTargetType.AllPawns] : null;

                foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                {
                    if (p == pawn || p.Dead) continue;

                    // 先用实际半径筛选。敌友共用本次结果，范围外和仅统计总人数时不查阵营。
                    bool? hostile = null;
                    if (scanEnemies)
                    {
                        for (int i = 0; i < eRadii.Count; i++)
                        {
                            if (!p.Position.InHorDistOf(center, eRadii[i])) continue;
                            hostile ??= p.HostileTo(pawn);
                            if (hostile.Value)
                            {
                                countsBuffer[(RangeCountTargetType.Enemies, eRadii[i])] =
                                    countsBuffer.TryGetValue((RangeCountTargetType.Enemies, eRadii[i]), out int ec) ? ec + 1 : 1;
                            }
                        }
                    }

                    if (scanAllies)
                    {
                        for (int i = 0; i < aRadii.Count; i++)
                        {
                            if (!p.Position.InHorDistOf(center, aRadii[i])) continue;
                            hostile ??= p.HostileTo(pawn);
                            if (!hostile.Value && !p.IsPrisonerOfColony)
                            {
                                countsBuffer[(RangeCountTargetType.Allies, aRadii[i])] =
                                    countsBuffer.TryGetValue((RangeCountTargetType.Allies, aRadii[i]), out int ac) ? ac + 1 : 1;
                            }
                        }
                    }

                    if (scanAllPawns)
                    {
                        for (int i = 0; i < pRadii.Count; i++)
                        {
                            if (p.Position.InHorDistOf(center, pRadii[i]))
                            {
                                countsBuffer[(RangeCountTargetType.AllPawns, pRadii[i])] =
                                    countsBuffer.TryGetValue((RangeCountTargetType.AllPawns, pRadii[i]), out int pc) ? pc + 1 : 1;
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 填充专用集合类型（囚犯/殖民者）：一次遍历统计所有需要半径。
        /// </summary>
        private void FillDedicated(
            Pawn pawn, Map map, IntVec3 center,
            RangeCountTargetType type, List<Pawn> collection)
        {
            if (!usedTargetTypesBuffer.Contains(type)) return;
            if (collection == null) return;

            List<float> radii = needRadiiBuffer[type];

            foreach (Pawn p in collection)
            {
                if (p == pawn || p.Dead) continue;
                for (int i = 0; i < radii.Count; i++)
                {
                    if (!p.Position.InHorDistOf(center, radii[i])) continue;
                    countsBuffer[(type, radii[i])] =
                        countsBuffer.TryGetValue((type, radii[i]), out int c) ? c + 1 : 1;
                }
            }
        }

        #endregion

        #region 主处理

        /// <summary>
        /// 处理单个条目：达标判定 → 层级应用 → 跃迁奖励，并写缓存。
        /// </summary>
        private void ProcessEntry(int index, RangeCountEntry entry, Pawn pawn, int count)
        {
            // ===== 1. 数量封顶 =====
            if (entry.maxCount > 0 && count > entry.maxCount)
            {
                count = entry.maxCount;
            }
            cachedCounts[index] = count;

            // ===== 2. 达标判定 =====
            bool isActive = count >= entry.minCount;
            bool wasActive = activeStates.TryGetValue(index, out bool a) && a;

            // ===== 3. 层级应用 =====
            ApplyLevelMode(entry, pawn, count, isActive);

            // ===== 4. 跃迁沿奖励 =====
            if (isActive != wasActive)
            {
                activeStates[index] = isActive;

                if (isActive)
                {
                    // 未达标 → 达标：执行 activeRewards
                    if (entry.activeRewards is { Count: > 0 })
                    {
                        QING_TraitRewardExecutor.ExecuteRewardListSimple(entry.activeRewards, pawn);
                    }
                    SendTransitionMessage(entry, pawn, isActive);
                }
                else
                {
                    // 达标 → 未达标：执行 lostRewards
                    if (entry.lostRewards is { Count: > 0 })
                    {
                        QING_TraitRewardExecutor.ExecuteRewardListSimple(entry.lostRewards, pawn);
                    }
                    SendTransitionMessage(entry, pawn, isActive);
                }
            }
        }

        /// <summary>
        /// 按层级模式应用效果：
        ///   SeveritySync —— severity = count × 系数（保底 idleSeverity）
        ///   LevelStack   —— 宿主为 Hediff_QING_Level，向目标层数爬升/衰减
        /// </summary>
        private void ApplyLevelMode(RangeCountEntry entry, Pawn pawn, int count, bool isActive)
        {
            switch (entry.levelMode)
            {
                case RangeCountLevelMode.SeveritySync:
                    // 尸王式：severity 直接随数量变化（0 时保底防移除）
                    float targetSeverity = count > 0 ? count * entry.severityPerCount : entry.idleSeverity;

                    // 渐进衰减：目标值低于当前值时按「每次检查最大降幅」逐次逼近，
                    // 尸体移出范围后加成就不会瞬间消失；上升则立即生效，保证响应灵敏。
                    if (entry.severityDownPerCheck > 0f && targetSeverity < parent.Severity)
                    {
                        parent.Severity = Mathf.Max(targetSeverity, parent.Severity - entry.severityDownPerCheck);
                    }
                    else
                    {
                        parent.Severity = targetSeverity;
                    }
                    break;

                case RangeCountLevelMode.LevelStack:
                    // 宿主必须是可堆叠层级状态
                    if (!(parent is Hediff_QING_Level levelHediff)) return;

                    // 目标层数：达标 = 数量 / 每层数量；未达标 = 0（逐层衰减归零）
                    int targetLevel = isActive ? count / entry.levelPerCount : 0;
                    int currentLevel = levelHediff.level;

                    if (currentLevel < targetLevel)
                    {
                        // 爬升：单次检查最多 +levelUpPerCheck 层
                        int step = entry.levelUpPerCheck > 0 ? entry.levelUpPerCheck : 1;
                        int delta = targetLevel - currentLevel;
                        levelHediff.ChangeLevel(delta > step ? step : delta);
                    }
                    else if (currentLevel > targetLevel)
                    {
                        // 衰减：单次检查最多 -levelDownPerCheck 层（逐层衰减）
                        int step = entry.levelDownPerCheck > 0 ? entry.levelDownPerCheck : 1;
                        int delta = currentLevel - targetLevel;
                        levelHediff.ChangeLevel(-(delta > step ? step : delta));
                    }
                    break;
            }
        }

        /// <summary>发送跃迁消息（messageKey 为空则跳过）</summary>
        private void SendTransitionMessage(RangeCountEntry entry, Pawn pawn, bool isActive)
        {
            if (entry.messageKey.NullOrEmpty()) return;

            MessageTypeDef type = entry.messageType ?? MessageTypeDefOf.NeutralEvent;
            Messages.Message(entry.messageKey.Translate(pawn.LabelShort), pawn, type);
        }

        #endregion

        #region 面板显示

        /// <summary>
        /// 健康面板列表的括号信息：显示各条目当前计数（如「尸体 7」）。
        /// 让玩家在列表行就能看到数量，不必悬停。直接读 cachedCounts 缓存，零扫描。
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (Props.entries == null || Props.entries.Count == 0) return null;

                StringBuilder sb = new();
                for (int i = 0; i < Props.entries.Count; i++)
                {
                    RangeCountEntry entry = Props.entries[i];
                    if (entry == null) continue;

                    int count = cachedCounts.TryGetValue(i, out int c) ? c : 0;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append("QING_RangeCounter_LabelInBrackets".Translate(
                        ("QING_RangeCounter_Type_" + entry.targetType).Translate(), count));
                }

                return sb.Length > 0 ? sb.ToString() : null;
            }
        }

        /// <summary>
        /// 健康面板悬停详情：极简两段式——「类型 · 计数」+ 一行当前进度。
        ///   线性模式（stage 带 multiplyStatChangesBySeverity）—— 只报当前累计加成
        ///   阶梯模式（多个 stage 分档）—— 只报「当前 / 上限（档名）」
        /// 换算标准与全档加成对照表已移除：前者玩家用不到，后者原版提示已在顶部单独列出。
        /// 未达标时计数染灰，替代「（未达标）」这类冗余文字。
        /// 直接读 cachedCounts 缓存，零扫描。
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                if (Props.entries == null || Props.entries.Count == 0) return null;
                if (base.Pawn == null || base.Pawn.Map == null) return null;

                StringBuilder sb = new(256);
                // 标题沿用原版「提示区块标题」配色，与游戏内其它提示观感一致
                sb.Append("QING_RangeCounter_Title".Translate().Colorize(ColoredText.TipSectionTitleColor));

                for (int i = 0; i < Props.entries.Count; i++)
                {
                    RangeCountEntry entry = Props.entries[i];
                    if (entry == null) continue;

                    int count = cachedCounts.TryGetValue(i, out int c) ? c : 0;
                    bool isActive = activeStates.TryGetValue(i, out bool a) && a;
                    string typeLabel = ("QING_RangeCounter_Type_" + entry.targetType).Translate();

                    // ── 条目标题：类型 · 计数 ──
                    // 未达标时把计数染灰，用颜色替代文字提示
                    string countText = isActive
                        ? count.ToString()
                        : count.ToString().Colorize(ColoredText.SubtleGrayColor);

                    sb.AppendLine();
                    sb.Append("QING_RangeCounter_EntryHeader".Translate(typeLabel, countText));

                    // ── 只留一行「当前进度」：换算标准与全档对照表已移除 ──
                    if (IsLinearMode())
                    {
                        AppendLinearMode(sb, entry);
                    }
                    else
                    {
                        AppendStageMode(sb, entry);
                    }
                }

                return sb.ToString();
            }
        }

        /// <summary>
        /// 是否为「线性模式」：stage 开启了 multiplyStatChangesBySeverity。
        /// 该模式下 stat 值随 severity 线性缩放：
        ///   statOffsets → 值 × severity
        ///   statFactors → 1 − (1 − 值) × severity
        /// </summary>
        private bool IsLinearMode()
        {
            List<HediffStage> stages = parent.def?.stages;
            if (stages == null || stages.Count == 0) return false;
            return stages[0].multiplyStatChangesBySeverity;
        }

        /// <summary>取线性模式用于读取加成原值的 stage（severity 过低时 CurStage 可能为 null）。</summary>
        private HediffStage GetLinearStage()
        {
            List<HediffStage> stages = parent.def?.stages;
            if (stages == null || stages.Count == 0) return null;
            return parent.CurStage ?? stages[0];
        }

        /// <summary>取当前 stage 的标签；未配置 label 时回落为「第 N 档」。</summary>
        private string GetStageLabel()
        {
            HediffStage stage = parent.CurStage;
            if (stage == null) return null;
            if (!stage.label.NullOrEmpty()) return stage.label;
            return "QING_RangeCounter_StageFallback".Translate(parent.CurStageIndex + 1);
        }

        /// <summary>
        /// 汇总某个 stage 的属性变化为可读文本，并按 scale 做线性缩放。
        ///   statOffsets → 值 × scale
        ///   statFactors → 1 − (1 − 值) × scale
        /// scale 传 1 时即原始档位数值（阶梯模式）。
        /// 使用原版 StatDef.ValueToString，天然走 stat 的本地化名称与数值格式。
        /// </summary>
        private static string BuildStatText(HediffStage stage, float scale)
        {
            if (stage == null) return null;

            StringBuilder sb = new();

            if (stage.statOffsets != null)
            {
                foreach (StatModifier modifier in stage.statOffsets)
                {
                    if (modifier?.stat == null) continue;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(modifier.stat.LabelCap).Append(' ')
                      .Append(modifier.stat.ValueToString(modifier.value * scale, ToStringNumberSense.Offset));
                }
            }

            if (stage.statFactors != null)
            {
                foreach (StatModifier modifier in stage.statFactors)
                {
                    if (modifier?.stat == null) continue;
                    // 与 StatWorker.ScaleFactor 保持一致：1 − (1 − factor) × scale
                    float scaled = 1f - (1f - modifier.value) * scale;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(modifier.stat.LabelCap).Append(' ')
                      .Append(modifier.stat.ValueToString(scaled, ToStringNumberSense.Factor));
                }
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }

        /// <summary>
        /// 线性模式输出：只保留「当前累计加成」一行。
        /// 不再显示「每个目标加成」——那属于换算标准，玩家看计数即可自行判断。
        /// </summary>
        private void AppendLinearMode(StringBuilder sb, RangeCountEntry entry)
        {
            HediffStage stage = GetLinearStage();
            if (stage == null) return;

            string current = BuildStatText(stage, parent.Severity);
            if (current.NullOrEmpty()) return;

            sb.AppendLine();
            sb.Append("QING_RangeCounter_CurrentBonus".Translate(current));
        }

        /// <summary>
        /// 档位进度输出：只给一行「当前 / 上限」，不再罗列每一档的加成。
        /// 当前档位的具体加成，原版 Hediff.TipStringExtra 已在提示顶部列出，无需重复。
        ///   LevelStack   —— 层级 x / 封顶层数（档名）
        ///   SeveritySync —— 阶段 x / 总档数（档名）
        /// </summary>
        private void AppendStageMode(StringBuilder sb, RangeCountEntry entry)
        {
            List<HediffStage> stages = parent.def?.stages;
            if (stages == null || stages.Count == 0) return;

            string stageLabel = GetStageLabel();
            if (stageLabel.NullOrEmpty()) stageLabel = "-";

            sb.AppendLine();
            if (entry.levelMode == RangeCountLevelMode.LevelStack)
            {
                // 封顶层数：优先取 HediffDef.maxSeverity，未配置时回落到档位总数
                int maxLevel = parent.def.maxSeverity > 0f
                    ? Mathf.RoundToInt(parent.def.maxSeverity)
                    : stages.Count;
                int level = parent is Hediff_QING_Level levelHediff ? levelHediff.level : 0;
                sb.Append("QING_RangeCounter_ProgressLevel".Translate(level, maxLevel, stageLabel));
            }
            else
            {
                sb.Append("QING_RangeCounter_ProgressStage".Translate(
                    parent.CurStageIndex + 1, stages.Count, stageLabel));
            }
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 需要监听层级变化的 HediffComp 接口
    /// 实现该接口的组件会在层数变化（增加/减少）时收到回调，可用于：
    ///   - 层级衰减计时器（到时 -1 层并重置，升层时重置计时）
    ///   - 层级触发效果（达到指定层级时桥接通用奖励系统触发一次奖励）
    /// </summary>
    public interface IHediffCompLevelChanged
    {
        /// <summary>层级变化回调</summary>
        /// <param name="oldLevel">变化前层数</param>
        /// <param name="newLevel">变化后层数</param>
        void OnLevelChanged(int oldLevel, int newLevel);
    }

    /// <summary>
    /// 通用可堆叠层级健康状态（无身体部位版）
    ///
    /// 【设计意图】
    /// 原版 Hediff_Level（机械师植入体等级）要求 Hediff 必须挂在身体部位上：
    ///   - PostAdd 时 Part 为 null 会打一条 Error 日志
    ///   - ExposeData 读档时 Part 为 null 会把这个 Hediff 直接从身上移除
    /// 本类保留原版 Hediff_Level 的核心机制（整数 level 记录层数 + Severity 同步），
    /// 去掉部位要求，并扩展「层级变化回调」，供所有无部位可堆叠状态使用。
    ///
    /// 【功能】
    ///  - 整数层数记录，健康标签显示「名称xN」（如「战斗印记x3」）
    ///  - stages 的 minSeverity 按 1/2/3... 逐层生效，每层 statOffsets 独立配置
    ///  - 层数变化会通知实现了 IHediffCompLevelChanged 的组件：
    ///      · HediffComp_QING_LevelTimer   —— 配置消失计时器，到时 -1 层并重置
    ///      · HediffComp_QING_LevelTrigger —— 达到指定层级时桥接通用奖励系统触发效果
    ///
    /// 【性能优化（CurStageIndex 二分查找）】
    /// 原版 Hediff.CurStageIndex 是「从 stages 末尾线性回扫」，层数上限越大越慢
    /// （每次读取都是 O(层数)）。本类改为：
    ///   - 二分查找：O(log 档位数)，且自动把超出最后一档的层数钳制到最后一档
    ///   - 记忆化：Severity 未变化时直接返回上次结果，重复读取为 O(1)
    /// 注意：不能简单用「层数 - 1」当索引，因为档位间距不一定是 1
    /// （例如 minSeverity = 0/3/6/9/12 而 maxSeverity = 30 的配置）。
    ///
    /// 【连续曲线模式（可选，由 ModExtension_QING_ContinuousStage 开启）】
    /// 在 HediffDef 上挂载 ModExtension_QING_ContinuousStage 后，
    /// 本类不再使用 XML 里手写的 stages，而是按曲线公式实时算出一个动态 HediffStage，
    /// 实现「平滑成长 / 收益递减」这类阶梯式档位表达不了的效果。
    ///
    /// 【使用方式】
    ///  - XML 中 hediffClass 填 QING_Traits.Hediff_QING_Level
    ///  - maxSeverity = 最大层数（建议同时设置 minSeverity=0）
    ///  - 任何系统想实现"添加同特性叠层"时，统一调用 AddOrIncrease(pawn, def)
    /// </summary>
    public class Hediff_QING_Level : HediffWithComps
    {
        /// <summary>
        /// 当前层数（整数）。层数降为 0 时自动移除。
        /// </summary>
        public int level = 1;

        #region CurStageIndex 记忆化缓存

        /// <summary>上次计算 CurStageIndex 时使用的 Severity（float.NaN = 尚未计算）</summary>
        private float cachedStageSeverity = float.NaN;

        /// <summary>上次计算出的档位索引</summary>
        private int cachedStageIndex;

        #endregion

        #region 连续曲线动态 Stage 缓存

        /// <summary>运行时生成的动态 Stage（连续曲线模式专用）</summary>
        private HediffStage continuousStage;

        /// <summary>生成 continuousStage 时对应的层数（int.MinValue = 尚未生成）</summary>
        private int continuousStageLevel = int.MinValue;

        /// <summary>上次生成 continuousStage 的 tick（用于节流刷新）</summary>
        private int continuousStageTick = int.MinValue;

        /// <summary>连续曲线扩展（懒加载缓存，避免每次访问都查 modExtensions）</summary>
        private ModExtension_QING_ContinuousStage continuousExtension;

        /// <summary>是否已尝试查找过连续曲线扩展</summary>
        private bool continuousExtensionSearched;

        /// <summary>动态 Stage 的节流刷新间隔（tick，60 = 1 秒）</summary>
        private const int ContinuousStageRefreshInterval = 60;

        #endregion

        /// <summary>
        /// 标签显示：def.label 后紧跟层数（如「战斗印记x3」），
        /// 并附加组件提供的括号信息（如层级衰减剩余时间）。
        /// </summary>
        public override string Label
        {
            get
            {
                string baseLabel = def.label + "x" + level;
                string extra = CompLabelInBracketsAll;
                return extra.NullOrEmpty() ? baseLabel : baseLabel + " (" + extra + ")";
            }
        }

        /// <summary>
        /// 层数降为 0 时自动移除本状态
        /// </summary>
        public override bool ShouldRemove => level <= 0;

        /// <summary>
        /// 当前档位索引（二分查找 + 记忆化，替代原版 O(层数) 的线性回扫）
        /// </summary>
        public override int CurStageIndex
        {
            get
            {
                List<HediffStage> stages = def?.stages;
                if (stages == null || stages.Count == 0)
                {
                    // 与原版保持一致：没有 stages 时返回 0
                    return 0;
                }

                float severity = Severity;
                // 记忆化：Severity 未变化时（绝大多数读取场景）直接命中缓存
                if (severity == cachedStageSeverity)
                {
                    return cachedStageIndex;
                }

                cachedStageSeverity = severity;
                cachedStageIndex = FindStageIndexBinary(stages, severity);
                return cachedStageIndex;
            }
        }

        /// <summary>
        /// 二分查找：返回最后一个 minSeverity &lt;= severity 的档位索引。
        /// stages 按 minSeverity 升序（原版约定），因此结果等价于原版线性回扫，
        /// 但复杂度从 O(档位数) 降到 O(log 档位数)，且天然把超出最后一档的层数钳制到末档。
        /// </summary>
        private static int FindStageIndexBinary(List<HediffStage> stages, float severity)
        {
            int low = 0;
            int high = stages.Count - 1;
            int result = 0;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (severity >= stages[mid].minSeverity)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }
            return result;
        }

        /// <summary>
        /// 当前档位：连续曲线模式下返回运行时算出的动态 Stage，
        /// 否则走原版逻辑（def.stages[CurStageIndex]）。
        /// </summary>
        public override HediffStage CurStage
        {
            get
            {
                if (GetContinuousExtension() == null)
                {
                    return base.CurStage;
                }

                RefreshContinuousStage(false);
                return continuousStage ?? base.CurStage;
            }
        }

        /// <summary>
        /// 严重度写入钩子：补齐「连续曲线」模式下缺失的面板刷新。
        ///
        /// 【为什么必须重写】
        /// 原版 Hediff.Severity 只在「档位索引发生变化」时才通知 Pawn 刷新缓存
        /// （见 Hediff.cs：仅当 CurStageIndex != curStageIndex 才调 Notify_HediffChanged）。
        /// 连续曲线模式下 def.stages 为空，本类 CurStageIndex 恒返回 0，
        /// 于是 Severity 无论怎么变都触发不了通知，能力/属性缓存会一直沿用旧档位。
        /// 典型漏网场景：TickInterval 里的 Severity = level、读档后层数被改写等
        /// 绕过 ChangeLevel 的写入路径。
        ///
        /// 顺序很关键：必须先按新层数重算动态 Stage，再让缓存失效，
        /// 否则缓存重算时会读到尚未更新的 continuousStage。
        /// </summary>
        public override float Severity
        {
            get => base.Severity;
            set
            {
                float before = base.Severity;
                base.Severity = value;

                // 数值没变就不用惊动缓存，避免每 tick 空转
                if (base.Severity == before) return;

                // 连续曲线模式：先产出新的动态 Stage，再让缓存失效
                if (GetContinuousExtension() != null)
                {
                    RefreshContinuousStage(true);
                }

                Pawn holder = pawn;
                if (holder?.health?.hediffSet == null) return;
                if (!holder.health.hediffSet.hediffs.Contains(this)) return;

                holder.health.hediffSet.DirtyCache();
            }
        }

        /// <summary>
        /// 悬浮提示：连续曲线模式下追加「当前层数 → 当前各项数值」的说明。
        /// base.TipStringExtra 已包含所有组件（CompTipStringExtra）的文本。
        /// </summary>
        public override string TipStringExtra
        {
            get
            {
                string baseText = base.TipStringExtra;
                ModExtension_QING_ContinuousStage ext = GetContinuousExtension();
                if (ext == null)
                {
                    return baseText;
                }

                RefreshContinuousStage(false);
                string extra = ext.BuildTooltipText(level, def);
                if (extra.NullOrEmpty())
                {
                    return baseText;
                }
                return baseText.NullOrEmpty() ? extra : baseText + "\n" + extra;
            }
        }

        /// <summary>
        /// 每 tick 将 Severity 同步为 level，
        /// 确保 stages 的 minSeverity 判断与 statOffsets 能按层数正确生效。
        /// 连续曲线模式下同时按节流刷新动态 Stage。
        /// </summary>
        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            Severity = level;

            if (GetContinuousExtension() != null)
            {
                RefreshContinuousStage(false);
            }
        }

        /// <summary>
        /// 层数增减（自动限制在 minSeverity ~ maxSeverity 之间）。
        /// 层级变化后会立即同步 Severity，并通知所有实现了 IHediffCompLevelChanged 的组件。
        /// </summary>
        /// <param name="levelOffset">层数变化量（正数叠加，负数削减）</param>
        public void ChangeLevel(int levelOffset)
        {
            if (levelOffset == 0) return;

            int oldLevel = level;
            // 下限至少为 0（0 会触发 ShouldRemove 自动移除）
            float min = Math.Max(def.minSeverity, 0f);
            // 上限：XML 未配置 maxSeverity 时不设上限
            float max = def.maxSeverity > 0f ? def.maxSeverity : float.MaxValue;
            level = (int)Mathf.Clamp(level + levelOffset, min, max);
            if (level == oldLevel) return;

            // 立即同步 Severity，让层级效果马上生效（不必等下一个 TickInterval）
            Severity = level;

            // 连续曲线模式：层数变化立即重算动态 Stage，并通知游戏刷新属性缓存
            if (GetContinuousExtension() != null)
            {
                RefreshContinuousStage(true);
                pawn?.health?.Notify_HediffChanged(this);
            }

            // 通知组件：层级已变化
            NotifyCompLevelChanged(oldLevel, level);
        }

        /// <summary>
        /// 直接设定层数
        /// </summary>
        public void SetLevelTo(int targetLevel)
        {
            if (targetLevel != level)
            {
                ChangeLevel(targetLevel - level);
            }
        }

        /// <summary>
        /// 保存/读取层数
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref level, "level", 1);

            // 读档后清空所有缓存，避免沿用旧值
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cachedStageSeverity = float.NaN;
                continuousStage = null;
                continuousStageLevel = int.MinValue;
                continuousStageTick = int.MinValue;
                continuousExtension = null;
                continuousExtensionSearched = false;
            }
        }

        /// <summary>
        /// 【统一叠层入口】
        /// 给指定 Pawn 添加该状态：
        ///   - 若身上还没有 → 添加并设为 amount 层
        ///   - 若已有 → 层数 + amount
        /// 任何系统（物品、能力、战斗效果…）都可以调用它来实现"添加同特性则+1层"。
        /// </summary>
        /// <param name="pawn">目标小人</param>
        /// <param name="def">可堆叠状态定义（hediffClass 必须为本类或其子类）</param>
        /// <param name="amount">每次叠加的层数（默认 1）</param>
        /// <returns>生效后的状态实例；参数非法或失败时返回 null</returns>
        public static Hediff_QING_Level AddOrIncrease(Pawn pawn, HediffDef def, int amount = 1)
        {
            // 防御性空值检查
            if (pawn == null || pawn.health == null || def == null)
            {
                return null;
            }

            // 已有 → 直接叠层
            Hediff_QING_Level existing = pawn.health.hediffSet?.GetFirstHediffOfDef(def) as Hediff_QING_Level;
            if (existing != null)
            {
                existing.ChangeLevel(amount);
                return existing;
            }

            // 没有 → 新建并设为 amount 层
            Hediff_QING_Level hediff = HediffMaker.MakeHediff(def, pawn) as Hediff_QING_Level;
            if (hediff == null)
            {
                return null;
            }
            hediff.SetLevelTo(Math.Max(amount, 1));
            hediff.Severity = hediff.level;
            pawn.health.AddHediff(hediff);
            return hediff;
        }

        /// <summary>
        /// 收集所有组件的括号附加信息（如层级衰减剩余时间），以逗号拼接。
        /// </summary>
        private string CompLabelInBracketsAll
        {
            get
            {
                if (comps == null) return null;
                StringBuilder sb = null;
                foreach (HediffComp comp in comps)
                {
                    string extra = comp.CompLabelInBracketsExtra;
                    if (!extra.NullOrEmpty())
                    {
                        if (sb == null) sb = new StringBuilder();
                        else sb.Append(", ");
                        sb.Append(extra);
                    }
                }
                return sb?.ToString();
            }
        }

        /// <summary>
        /// 通知所有实现了 IHediffCompLevelChanged 的组件：层级已变化。
        /// </summary>
        private void NotifyCompLevelChanged(int oldLevel, int newLevel)
        {
            if (comps == null) return;
            foreach (HediffComp comp in comps)
            {
                if (comp is IHediffCompLevelChanged listener)
                {
                    listener.OnLevelChanged(oldLevel, newLevel);
                }
            }
        }

        /// <summary>
        /// 懒加载连续曲线扩展（只在首次访问时查询 def.modExtensions）。
        /// </summary>
        private ModExtension_QING_ContinuousStage GetContinuousExtension()
        {
            if (!continuousExtensionSearched)
            {
                continuousExtensionSearched = true;
                continuousExtension = def?.GetModExtension<ModExtension_QING_ContinuousStage>();
            }
            return continuousExtension;
        }

        /// <summary>
        /// 刷新连续曲线动态 Stage。
        /// 节流策略：层数未变化且距上次刷新不足 ContinuousStageRefreshInterval 时直接跳过，
        /// 避免在 CurStage / TipStringExtra 这类高频读取点重复计算与产生 GC。
        /// </summary>
        /// <param name="force">true = 忽略节流立即重算（层数变化时使用）</param>
        private void RefreshContinuousStage(bool force)
        {
            ModExtension_QING_ContinuousStage ext = continuousExtension;
            if (ext == null) return;

            TickManager tickManager = Find.TickManager;
            int tick = tickManager == null ? 0 : tickManager.TicksGame;

            if (!force
                && continuousStage != null
                && continuousStageLevel == level
                && tick - continuousStageTick < ContinuousStageRefreshInterval)
            {
                return;
            }

            continuousStageLevel = level;
            continuousStageTick = tick;
            continuousStage = ext.BuildStage(level, def);
        }
    }
}

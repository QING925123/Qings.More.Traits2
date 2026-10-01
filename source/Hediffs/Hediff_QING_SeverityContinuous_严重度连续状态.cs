using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 严重度连续状态 —— Severity 驱动的「连续曲线」Hediff（不依赖层级机制）
    ///
    /// 【设计意图】
    /// Hediff_QING_Level 的连续曲线是用「层数（level）」归一化的，自带叠层语义：
    /// 升级、层级回调、衰减计时器等。但有些状态根本不需要层级，只需要
    /// 「Severity 随环境连续变化 → 属性/能力平滑变化」，例如：
    ///   - 周围尸体越多，意识越强（收益递减、无上限）
    ///   - 站在某区域越久，移速越快
    ///
    /// 本类直接继承原版 HediffWithComps，只做一件事：
    /// 用当前 Severity 作为驱动值，向 ModExtension_QING_ContinuousStage 求出一个动态 Stage。
    ///
    /// 【与 Hediff_QING_Level 的分工】
    ///   需要「叠层 / 升级 / 层级联动」        → Hediff_QING_Level + LevelStack
    ///   只需要「Severity 驱动的平滑曲线」     → 本类 + SeveritySync
    ///
    /// 【性能】
    ///   - 以 Severity 作记忆化键：数值没变化时直接复用缓存对象，零 GC 分配
    ///   - StatWorker 每次算属性都会读 CurStage，因此缓存命中率极高
    ///   - 仅当 Severity 真正变化后才重建一次 HediffStage
    ///
    /// 【使用方式】
    ///   hediffClass 填 QING_Traits.Hediff_QING_SeverityContinuous
    ///   + 挂载 ModExtension_QING_ContinuousStage 描述曲线
    ///   + 用 HediffCompProperties_QING_RangeCounter（levelMode = SeveritySync）驱动 Severity
    /// </summary>
    public class Hediff_QING_SeverityContinuous : HediffWithComps
    {
        #region 动态 Stage 缓存

        /// <summary>运行时按曲线算出的动态 Stage</summary>
        private HediffStage continuousStage;

        /// <summary>生成 continuousStage 时使用的 Severity（float.NaN = 尚未生成）</summary>
        private float continuousStageSeverity = float.NaN;

        /// <summary>连续曲线扩展（懒加载缓存，避免每次访问都查 modExtensions 列表）</summary>
        private ModExtension_QING_ContinuousStage continuousExtension;

        /// <summary>是否已尝试查找过连续曲线扩展</summary>
        private bool continuousExtensionSearched;

        #endregion

        /// <summary>
        /// 档位索引：曲线模式下 def.stages 为空，固定返回 0，
        /// 避免原版回扫逻辑在空列表上取值。
        /// </summary>
        public override int CurStageIndex
        {
            get
            {
                if (def?.stages == null || def.stages.Count == 0) return 0;
                return base.CurStageIndex;
            }
        }

        /// <summary>
        /// 当前档位：曲线模式下返回运行时算出的动态 Stage。
        /// 挂载曲线扩展时完全不调用 base.CurStage（此时 def.stages 为空，调用无意义）。
        /// </summary>
        public override HediffStage CurStage
        {
            get
            {
                if (GetContinuousExtension() == null)
                {
                    return base.CurStage;
                }

                RefreshContinuousStage();
                return continuousStage;
            }
        }

        /// <summary>
        /// 严重度写入钩子：补齐「连续曲线」缺失的面板刷新。
        ///
        /// 【为什么必须重写】
        /// 原版 Hediff.Severity 只在「档位索引发生变化」时才通知 Pawn 刷新缓存
        /// （见 Hediff.cs：仅当 CurStageIndex != curStageIndex 才调 Notify_HediffChanged）。
        /// 而本类走的是「无档位的连续曲线」——def.stages 为空、CurStageIndex 恒为 0，
        /// 于是严重度无论怎么变都触发不了通知，PawnCapacitiesHandler 的能力缓存永不失效。
        /// 表现就是：tooltip 能算出新数值，但健康面板上的意识等能力数值一动不动。
        ///
        /// 这里补一次 DirtyCache()：它会一并清掉能力缓存、健康摘要、疼痛/流血缓存
        /// 与渲染缓存，保证刷新的是「整体面板」而不只是单条数值。
        /// </summary>
        public override float Severity
        {
            get => base.Severity;
            set
            {
                float before = base.Severity;
                base.Severity = value;

                // 数值没变就不用惊动缓存；尚未真正挂到 Pawn 身上时也跳过
                if (base.Severity == before) return;

                Pawn holder = pawn;
                if (holder?.health?.hediffSet == null) return;
                if (!holder.health.hediffSet.hediffs.Contains(this)) return;

                holder.health.hediffSet.DirtyCache();
            }
        }

        /// <summary>
        /// 悬浮提示：追加「连续层级效果」各项当前数值。
        /// base.TipStringExtra 已包含所有组件（CompTipStringExtra）的文本。
        /// </summary>
        public override string TipStringExtra
        {
            get
            {
                string baseText = base.TipStringExtra;
                ModExtension_QING_ContinuousStage ext = GetContinuousExtension();
                if (ext == null) return baseText;

                RefreshContinuousStage();
                string extra = ext.BuildTooltipText(Severity, def);
                if (extra.NullOrEmpty()) return baseText;
                return baseText.NullOrEmpty() ? extra : baseText + "\n" + extra;
            }
        }

        /// <summary>
        /// 读档后清空缓存，避免沿用旧值。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                continuousStage = null;
                continuousStageSeverity = float.NaN;
            }
        }

        /// <summary>
        /// 懒加载连续曲线扩展（带「已查找」标记，避免反复遍历 modExtensions）。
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
        /// 按当前 Severity 重建动态 Stage。
        /// Severity 没变就直接复用缓存对象；变了才重建一次。
        /// </summary>
        private void RefreshContinuousStage()
        {
            float severity = Severity;

            if (continuousStage != null && severity == continuousStageSeverity)
            {
                return;
            }

            continuousStageSeverity = severity;
            continuousStage = continuousExtension?.BuildStage(severity, def);
        }
    }
}
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性：无信者 (N级)
    /// 
    /// 参考实现：HVT_Conformist（Hediff_Conform + HVTUtility.ConformistConversion）
    /// 
    /// 效果：
    /// 每5天（300,000 ticks），将自身意识形态转换为殖民地主流文化。
    /// 如果已经是主流文化，则不做任何事。
    /// 转换时弹出消息通知玩家（使用翻译key）。
    /// 
    /// 性能说明：
    /// - 用基类 IntervalElapsedFor 做每 Pawn 独立累计计时。不用 IsHashIntervalTick 的原因：
    ///   它只在 TicksGame 恰好整除间隔的那一帧为 true，而 TickRare 是每 Pawn 约 2520t
    ///   才轮到一次的稀疏采样，300000 与 2520 的公因数只有 120，会导致大量 Pawn 永不触发。
    /// - 计时状态由基类的 ConditionalWeakTable 按 Pawn 持有，Pawn 被回收时自动释放，无需手动清理
    /// - 所有空值路径均有防御性检查
    /// </summary>
    [TraitWorkerFor("QING_WXZ")]
    [TraitWorkerTick(TickGroup.TickRare)]
    public class TraitWorker_WuXinZhe : TraitWorkerBase
    {
        /// <summary>检查间隔：5天（300,000 ticks）</summary>
        internal const int CHECK_INTERVAL = 300000;

        public override void TickRare(Pawn pawn, Trait trait)
        {
            // 防御性检查：空值和状态
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;
            if (pawn.ideo == null || pawn.Faction == null) return;
            if (!ModsConfig.IdeologyActive) return;
            if (pawn.Faction.ideos == null) return;

            // 每 Pawn 独立累计计时，满 5 天才皈依殖民地主流文化
            if (!IntervalElapsedFor(pawn, CHECK_INTERVAL)) return;

            // 获取派系主流意识形态
            Ideo primaryIdeo = pawn.Faction.ideos.PrimaryIdeo;
            if (primaryIdeo == null) return;

            // 如果已经是主流文化，跳过（不弹消息）
            if (pawn.Ideo == primaryIdeo) return;

            // 执行转换
            pawn.ideo.SetIdeo(primaryIdeo);

            // 弹出通知消息（使用翻译key，左上角标准消息）
            Messages.Message(
                "QING_WXZ.ConvertToMajority".Translate(pawn.Named("PAWN")).Resolve(),
                pawn,
                MessageTypeDefOf.NeutralEvent
            );
        }
    }
}

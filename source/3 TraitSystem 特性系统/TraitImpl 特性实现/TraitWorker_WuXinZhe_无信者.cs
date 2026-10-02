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
    /// - 使用 IsHashIntervalTick 保证每个Pawn独立计时，避免实例字段共享问题
    /// - TickRare频率（~2500tick/次）下直接做整数取模检查，开销可忽略
    /// - 所有空值路径均有防御性检查
    /// </summary>
    [TraitWorkerFor("QING_WXZ")]
    [TraitWorkerTick(TickGroup.TickRare)]
    public class TraitWorker_WuXinZhe : TraitWorkerBase
    {
        /// <summary>检查间隔：5天（300,000 ticks）</summary>
        private const int CHECK_INTERVAL = 300000;

        public override void TickRare(Pawn pawn, Trait trait)
        {
            // 防御性检查：空值和状态
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;
            if (pawn.ideo == null || pawn.Faction == null) return;
            if (!ModsConfig.IdeologyActive) return;
            if (pawn.Faction.ideos == null) return;

            // 使用 IsHashIntervalTick 保证每pawn独立计时
            // IsHashIntervalTick 内部用 thingIDNumber 做hash偏移，不会所有pawn同时触发
            if (!pawn.IsHashIntervalTick(CHECK_INTERVAL)) return;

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

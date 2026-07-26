using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn环境污染检测器
    /// 检测Pawn当前站立的格位是否存在污染（Biotech DLC）
    /// 使用 RimWorld 原版 API: IntVec3.IsPolluted(Map)
    /// </summary>
    public class PawnPollutionChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum PollutionCheckMode
        {
            /// <summary>
            /// 检测是否处于污染环境中（站立的格子是污染地形）
            /// </summary>
            IsPolluted,

            /// <summary>
            /// 检测是否处于洁净环境中（站立的格子不是污染地形）
            /// </summary>
            IsClean
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public PollutionCheckMode Mode { get; set; } = PollutionCheckMode.IsPolluted;

        public override string CheckerId => "PawnPollution";

        public override string Label => "环境污染检测";

        public override string Description => "检测Pawn当前站立位置是否为污染地形（需Biotech DLC）";

        /// <summary>
        /// 禁用冷却：污染状态变化需要即时响应
        /// </summary>
        public override int CooldownTicks => 0;

        /// <summary>
        /// 缓存键需包含检测模式，确保不同模式的检测结果独立缓存
        /// </summary>
        public override string GetCacheKey() => $"PawnPollution_{Mode}";

        protected override bool DoCheck(ConditionCheckContext context)
        {
            Pawn pawn = context.Pawn;
            if (pawn?.Map == null)
                return false;

            // 检查Biotech DLC是否激活
            if (!ModsConfig.BiotechActive)
                return false;

            Map map = pawn.Map;
            IntVec3 position = pawn.Position;

            // 使用 RimWorld 原版 API 检查当前格子是否污染
            bool isPolluted = position.IsPolluted(map);

            bool result = Mode switch
            {
                PollutionCheckMode.IsPolluted => isPolluted,
                PollutionCheckMode.IsClean => !isPolluted,
                _ => isPolluted
            };

            if (isPolluted)
                context.ResultDetail = "当前位置为污染地形";
            else
                context.ResultDetail = "当前位置为洁净地形";

            return result;
        }
    }
}

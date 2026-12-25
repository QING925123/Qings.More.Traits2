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

        /// <summary>
        /// 禁用冷却：污染状态变化需要即时响应
        /// </summary>
        public override int CooldownTicks => 0;

        /// <summary>
        /// 缓存键需包含检测模式，确保不同模式的检测结果独立缓存
        /// </summary>
        public override string GetCacheKey()
        {
            return Mode switch
            {
                PollutionCheckMode.IsPolluted => "PawnPollution_IsPolluted",
                PollutionCheckMode.IsClean => "PawnPollution_IsClean",
                _ => $"PawnPollution_{Mode}"
            };
        }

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


            return result;
        }
    }
}

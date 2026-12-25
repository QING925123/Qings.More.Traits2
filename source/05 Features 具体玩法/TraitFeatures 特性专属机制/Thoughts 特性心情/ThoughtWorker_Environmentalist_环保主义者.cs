using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 环保主义者心情工作器
    /// 检测角色是否站在污染地形上，从而改变心情
    /// 阶段0：洁净环境（+10心情）
    /// 阶段1：污染环境（-10心情）
    /// </summary>
    public class ThoughtWorker_Environmentalist : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p?.Map == null)
                return ThoughtState.Inactive;

            // 检查Biotech DLC是否激活
            if (!ModsConfig.BiotechActive)
                return ThoughtState.Inactive;

            // 获取当前站立位置
            Map map = p.Map;
            IntVec3 position = p.Position;

            // 使用 RimWorld 原版 API 检查是否污染
            bool isPolluted = position.IsPolluted(map);

            // 阶段0 = 洁净环境（!isPolluted），阶段1 = 污染环境（isPolluted）
            return ThoughtState.ActiveAtStage(isPolluted ? 1 : 0);
        }
    }
}

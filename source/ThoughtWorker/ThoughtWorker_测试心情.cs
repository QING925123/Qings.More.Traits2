using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 测试心情工作器
    /// 根据模组设置中的开关状态决定是否激活测试心情
    /// 开关默认关闭，开启后所有殖民者获得 +500 心情加成
    /// </summary>
    public class ThoughtWorker_TestMood : ThoughtWorker
    {
        /// <summary>
        /// 检查当前状态，判断是否应该触发测试心情
        /// </summary>
        /// <param name="p">要检查的殖民者</param>
        /// <returns>心情状态（激活/未激活）</returns>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 空值检查，防止 NullReferenceException
            if (p == null)
            {
                return ThoughtState.Inactive;
            }

            // 检查设置开关是否开启
            if (Qing_Mod.Settings != null && Qing_Mod.Settings.EnableTestMood)
            {
                return ThoughtState.ActiveAtStage(0);
            }

            return ThoughtState.Inactive;
        }
    }
}

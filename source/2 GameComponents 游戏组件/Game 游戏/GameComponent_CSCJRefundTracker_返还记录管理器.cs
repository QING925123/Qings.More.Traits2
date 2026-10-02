using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 粗手粗脚特性：修理失败返还记录管理器
    ///
    /// 用途：
    /// - 记录「当前这一轮损坏中已经返还过材料」的建筑
    /// - 保证同一栋建筑在被修好之前只结算一次返还，堵住「反复修理失败无限刷材料」的漏洞
    /// - 建筑被修好时清除记录，下一次损坏可以重新结算一次
    ///
    /// 为什么用 GameComponent 而不是静态集合：
    /// - 静态集合不随存档持久化，玩家可以通过存读档重置记录重复刷取
    /// - GameComponent 属于存档状态，联机环境下各客户端保持一致，不会破坏 MPSafeRandom 的同步体系
    /// </summary>
    public class GameComponent_CSCJRefundTracker : GameComponent
    {
        /// <summary>
        /// 已返还过材料的建筑 thingIDNumber 集合
        /// thingIDNumber 全局递增且不复用，因此建筑被销毁后残留的记录不会误伤新建建筑
        /// </summary>
        private HashSet<int> refundedBuildingIds = [];

        /// <summary>
        /// 无参构造：RimWorld 反射实例化时的兜底入口
        /// </summary>
        public GameComponent_CSCJRefundTracker()
        {
        }

        /// <summary>
        /// 标准构造：RimWorld 通过 Activator.CreateInstance(type, Game) 实例化组件
        /// </summary>
        public GameComponent_CSCJRefundTracker(Game _)
        {
        }

        /// <summary>
        /// 存档读写：让返还记录随存档持久化
        /// </summary>
        public override void ExposeData()
        {
            Scribe_Collections.Look(ref refundedBuildingIds, "QING_CSCJ_RefundedBuildings", LookMode.Value);

            // 读档后兜底：旧存档没有该字段时，避免后续空引用
            if (Scribe.mode == LoadSaveMode.PostLoadInit && refundedBuildingIds == null)
            {
                refundedBuildingIds = [];
            }
        }

        /// <summary>
        /// 尝试把建筑标记为「已返还」
        /// </summary>
        /// <param name="building">目标建筑</param>
        /// <returns>true = 此前未标记过，允许本次返还；false = 本轮已返还过（或无法取得记录器），不再返还</returns>
        public static bool TryMarkRefunded(Thing building)
        {
            if (building == null)
                return false;

            GameComponent_CSCJRefundTracker tracker = Current.Game?.GetComponent<GameComponent_CSCJRefundTracker>();
            if (tracker?.refundedBuildingIds == null)
            {
                // 拿不到记录器时按「已返还」处理：宁可少发材料，也不留下刷取漏洞
                LogUtil.Warning("[青的更多特性] 粗手粗脚：未找到返还记录管理器，本次跳过材料返还");
                return false;
            }

            // HashSet.Add 在元素不存在时返回 true，天然完成「首次才通过」的判定
            return tracker.refundedBuildingIds.Add(building.thingIDNumber);
        }

        /// <summary>
        /// 清除建筑的返还记录（建筑被修好时调用），使其下一次损坏可以重新结算
        /// </summary>
        /// <param name="building">目标建筑</param>
        public static void ClearRefunded(Thing building)
        {
            if (building == null)
                return;

            Current.Game?.GetComponent<GameComponent_CSCJRefundTracker>()?.refundedBuildingIds?.Remove(building.thingIDNumber);
        }
    }
}

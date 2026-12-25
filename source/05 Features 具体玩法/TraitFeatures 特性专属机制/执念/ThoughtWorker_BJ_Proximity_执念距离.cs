using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 病娇执念距离心情检测器
    /// 根据病娇角色与执念目标的距离产生不同的心情效果
    /// 
    /// 心情等级设计：
    /// ┌─────────────┬──────────┬────────────────────────────┐
    /// │ 距离范围    │ 心情值   │ 描述                       │
    /// ├─────────────┼──────────┼────────────────────────────┤
    /// │ ≤5格        │ +15      │ "与挚爱在一起，心跳加速💓" │
    /// │ 6-15格      │ +8       │ "能感受到TA的存在..."       │
    /// │ 16-30格     │ -5       │ "TA不在视线内...不安..."   │
    /// │ >30格或同地图│ -12      │ "太远了...无法呼吸..."     │
    /// │ 不同地图     │ -20      │ "TA不在这里...心好痛..."   │
    /// └─────────────┴──────────┴────────────────────────────┘
    /// 
    /// V2.2 性能与正确性优化：
    /// 1. 目标查找从"每次全图遍历 Find.Maps × mapPawns.AllPawns"改为
    ///    向 GameComponent_BJ_执念管理器 做 O(1) 反向索引查询（内部带兜底重扫）
    ///    情境心情每 100 tick 重算一次，大殖民地时原实现是明显的热点
    /// 2. 移除实例字段 cachedTargetName
    ///    ThoughtWorker 实例是 ThoughtDef 级别的共享单例（ThoughtDef.Worker 只创建一次），
    ///    用实例字段缓存"当前查验的目标名"会被多个病娇互相覆盖，
    ///    导致需求面板显示别人的名字。现在改为 PostProcessDescription 时按需 O(1) 查询。
    /// </summary>
    public class ThoughtWorker_BJ_Proximity : ThoughtWorker
    {
        #region 距离阈值常量

        /// <summary>
        /// 亲密距离（≤5格）：非常开心
        /// </summary>
        private const float INTIMACY_RADIUS = 5f;

        /// <summary>
        /// 感知距离（6-15格）：轻微开心
        /// </summary>
        private const float SENSING_RADIUS = 15f;

        /// <summary>
        /// 不安距离（16-30格）：轻微负面
        /// </summary>
        private const float UNEASY_RADIUS = 30f;

        #endregion

        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            // 1. 检查是否有病娇特性
            if (!QING_TraitCache.HasTrait(pawn, "QING_BJ"))
                return ThoughtState.Inactive;

            // 2. 查找执念目标（O(1) 索引查询，未命中时由管理器兜底重扫）
            Pawn target = GameComponent_BJ_执念管理器.GetObsessionTarget(pawn);
            if (target == null)
            {
                // 没有执念目标 → 无效（可能技能还没使用过）
                return ThoughtState.Inactive;
            }

            // 3. 计算距离并返回对应的心情阶段
            return CalculateMoodStage(pawn, target);
        }

        /// <summary>
        /// 后处理描述文本 - 动态替换占位符为实际名字
        /// 
        /// 工作流程：
        /// 1. RimWorld 调用 CurrentStateInternal → 返回心情阶段
        /// 2. RimWorld 调用此方法 → 按需查询执念目标名并格式化描述
        /// 3. 最终显示："{PAWN_nameDef}的心跳因**小明**的靠近而加速..."
        /// 
        /// 注意：这里不再使用实例字段缓存名字。
        /// ThoughtWorker 实例在同一个 ThoughtDef 上是共享的，
        /// 实例字段会被同时存在的多个病娇互相覆盖（共享可变状态 bug）。
        /// 
        /// 占位符说明：
        /// {0} → 执念目标的名字（如"小明"）
        /// {1} → 病娇角色自己的名字（如"小红"）
        /// </summary>
        public override string PostProcessDescription(Pawn pawn, string description)
        {
            // 按需 O(1) 查询：索引命中时只是一次弱引用表查找 + 少量校验
            Pawn target = GameComponent_BJ_执念管理器.GetObsessionTarget(pawn);

            // 安全检查：没有目标或名字为空时，原样返回描述
            if (target == null || string.IsNullOrEmpty(target.LabelShort))
                return description;

            // 使用 Formatted 方法替换 {0} 和 {1}
            return description.Formatted(target.LabelShort, pawn.LabelShort);
        }

        #region 核心逻辑：计算心情阶段

        /// <summary>
        /// 根据与执念目标的距离计算心情阶段
        /// </summary>
        /// <param name="pawn">病娇角色</param>
        /// <param name="target">执念目标</param>
        /// <returns>对应的心情阶段状态</returns>
        private ThoughtState CalculateMoodStage(Pawn pawn, Pawn target)
        {
            // 安全检查
            if (pawn == null || target == null)
                return ThoughtState.Inactive;

            // 情况1：两人都在世界层（远行队 / 世界地图上）
            // 远行队成员处于 despawn 状态，Map 都是 null，不能再用 Map 比较：
            // 同一支远行队 = 在一起（最亲密），不同队伍 = 不同地图（最负面）
            if (pawn.Map == null && target.Map == null)
            {
                Caravan pawnCaravan = CaravanUtility.GetCaravan(pawn);
                Caravan targetCaravan = CaravanUtility.GetCaravan(target);
                if (pawnCaravan != null && pawnCaravan == targetCaravan)
                {
                    return ThoughtState.ActiveAtStage(0);  // 与挚爱在一起
                }
                return ThoughtState.ActiveAtStage(4);  // 心痛阶段
            }

            // 情况2：一人在地图、一人在世界层 → 不同地图 → 最严重的负面心情
            if (pawn.Map == null || target.Map == null || target.Map != pawn.Map)
            {
                return ThoughtState.ActiveAtStage(4);  // 心痛阶段
            }

            // 计算同一地图内的距离
            float distance = pawn.Position.DistanceTo(target.Position);

            // 情况2：亲密距离（≤5格）→ 非常开心
            if (distance <= INTIMACY_RADIUS)
            {
                return ThoughtState.ActiveAtStage(0);  // 与挚爱在一起
            }

            // 情况3：感知距离（6-15格）→ 轻微开心
            if (distance <= SENSING_RADIUS)
            {
                return ThoughtState.ActiveAtStage(1);  // 感受存在
            }

            // 情况4：不安距离（16-30格）→ 轻微负面
            if (distance <= UNEASY_RADIUS)
            {
                return ThoughtState.ActiveAtStage(2);  // 不安
            }

            // 情况5：远距离（>30格）→ 较严重负面
            return ThoughtState.ActiveAtStage(3);  // 无法呼吸
        }

        #endregion
    }
}

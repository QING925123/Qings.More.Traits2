using RimWorld;
using System.Collections.Generic;
using System.Linq;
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

        #region 目标名字缓存

        /// <summary>
        /// 缓存当前检测到的执念目标名字
        /// 用于 PostProcessDescription 动态替换描述中的占位符
        /// 
        /// 为什么需要缓存？
        /// - CurrentStateInternal 先执行，负责查找目标和计算心情阶段
        /// - PostProcessDescription 后执行，负责格式化描述文本
        /// - 需要在两次调用之间传递目标信息
        /// </summary>
        private string cachedTargetName = "";

        #endregion

        protected override ThoughtState CurrentStateInternal(Pawn pawn)
        {
            // 1. 检查是否有病娇特性
            if (!QING_TraitCache.HasTrait(pawn, "QING_BJ"))
                return ThoughtState.Inactive;

            // 2. 查找执念目标
            Pawn target = FindObsessionTarget(pawn);
            if (target == null)
            {
                // 没有执念目标 → 无效（可能技能还没使用过）
                cachedTargetName = "";
                return ThoughtState.Inactive;
            }

            // 缓存目标名字供 PostProcessDescription 使用
            cachedTargetName = target.LabelShort;

            // 3. 计算距离并返回对应的心情阶段
            return CalculateMoodStage(pawn, target);
        }

        /// <summary>
        /// 后处理描述文本 - 动态替换占位符为实际名字
        /// 
        /// 工作流程：
        /// 1. RimWorld 调用 CurrentStateInternal → 返回心情阶段 + 缓存目标名字
        /// 2. RimWorld 调用此方法 → 用缓存的名字格式化描述
        /// 3. 最终显示："{PAWN_nameDef}的心跳因**小明**的靠近而加速..."
        /// 
        /// 占位符说明：
        /// {0} → 执念目标的名字（如"小明"）
        /// {1} → 病娇角色自己的名字（如"小红"）
        /// </summary>
        public override string PostProcessDescription(Pawn pawn, string description)
        {
            // 安全检查：确保有有效的目标名字
            if (string.IsNullOrEmpty(cachedTargetName))
                return description;

            // 使用 Formatted 方法替换 {0} 和 {1}
            return description.Formatted(cachedTargetName, pawn.LabelShort);
        }

        #region 核心逻辑：查找执念目标

        /// <summary>
        /// 查找指定病娇角色的执念目标
        /// 遍历所有地图上的Pawn，查找被此角色执念的目标
        /// 
        /// 多病娇支持：每个病娇角色独立查找自己的执念目标
        /// </summary>
        /// <param name="caster">要查找的病娇角色</param>
        /// <returns>执念目标Pawn，如果没有则返回null</returns>
        private Pawn FindObsessionTarget(Pawn caster)
        {
            if (caster?.Map == null)
                return null;

            // 获取执念Hediff定义
            HediffDef obsessionDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_Hediff_Obsession");
            if (obsessionDef == null)
                return null;

            // 遍历所有地图查找执念目标
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map == null) continue;

                List<Pawn> allPawns = map.mapPawns.AllPawns;
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn potentialTarget = allPawns[i];

                    // 安全检查：确保目标有健康系统
                    if (potentialTarget?.health?.hediffSet == null)
                        continue;

                    // 跳过没有执念Hediff的Pawn
                    if (!potentialTarget.health.hediffSet.HasHediff(obsessionDef))
                        continue;

                    // 获取执念标记组件（使用静态方法，内部已做安全检查）
                    var markComp = HediffComp_BJ_执念标记.GetObsessionMark(potentialTarget);
                    if (markComp?.ObsessionSource != caster)
                        continue;

                    return potentialTarget;  // 找到了！
                }
            }

            return null;  // 没有找到
        }

        #endregion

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

            // 情况1：不同地图 → 最严重的负面心情
            if (target.Map != pawn.Map || pawn.Map == null)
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

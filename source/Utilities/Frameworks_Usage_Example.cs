using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace QING_Traits.Utilities
{
    /// <summary>
    /// 框架使用示例 - 展示如何使用环境检测和行为管理框架
    /// </summary>
    public static class FrameworksUsageExample
    {
        #region 环境检测框架使用示例

        /// <summary>
        /// 示例：检测角色是否在海边
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否在海边</returns>
        public static bool Example_CheckIfNearSea(Pawn pawn)
        {
            // 方法1：直接检测附近是否有海洋
            bool hasSeaNearby = EnvironmentDetector.HasSeaNearby(pawn, 5);
            
            // 方法2：使用缓存检测整个地图是否有足够的海洋
            bool hasEnoughSea = EnvironmentDetector.CachedEnvironmentCheck(
                $"SeaCheck_{pawn.Map?.GetUniqueLoadID()}",
                () => EnvironmentDetector.HasEnoughSea(pawn.Map, 40),
                2000
            );
            
            return hasSeaNearby || hasEnoughSea;
        }

        /// <summary>
        /// 示例：检测角色是否在山区
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>是否在山区</returns>
        public static bool Example_CheckIfNearMountain(Pawn pawn)
        {
            // 方法1：直接检测附近是否有山脉
            bool hasMountainNearby = EnvironmentDetector.HasMountainNearby(pawn, 5);
            
            // 方法2：使用缓存检测整个地图是否有足够的山脉
            bool hasEnoughMountain = EnvironmentDetector.CachedEnvironmentCheck(
                $"MountainCheck_{pawn.Map?.GetUniqueLoadID()}",
                () => EnvironmentDetector.HasEnoughMountain(pawn.Map, 100),
                2000
            );
            
            return hasMountainNearby || hasEnoughMountain;
        }

        /// <summary>
        /// 示例：检测当前天气
        /// </summary>
        /// <param name="map">要检测的地图</param>
        /// <returns>天气描述</returns>
        public static string Example_CheckWeather(Map map)
        {
            if (EnvironmentDetector.IsRaining(map))
                return "正在下雨";
            else if (EnvironmentDetector.IsClearWeather(map))
                return "天气晴朗";
            else if (EnvironmentDetector.IsSpecificWeather(map, "Fog"))
                return "大雾天气";
            else
                return "其他天气";
        }

        /// <summary>
        /// 示例：检测光照条件
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>光照描述</returns>
        public static string Example_CheckLighting(Pawn pawn)
        {
            if (EnvironmentDetector.IsDark(pawn))
                return "环境黑暗";
            else if (EnvironmentDetector.IsBright(pawn))
                return "环境明亮";
            else
                return "环境光线适中";
        }

        #endregion

        #region 行为管理框架使用示例

        /// <summary>
        /// 示例：尝试中断角色的工作
        /// </summary>
        /// <param name="pawn">要中断工作的角色</param>
        /// <returns>是否成功中断</returns>
        public static bool Example_TryInterruptWork(Pawn pawn)
        {
            // 添加强制工作（如果需要）
            if (pawn.CurJob != null && !BehaviorManager.HasForcedJob(pawn))
            {
                BehaviorManager.AddForcedJob(pawn, pawn.CurJob);
            }

            // 尝试中断工作
            return BehaviorManager.TryInterruptWork(
                pawn,
                chance: 0.03f, // 3%的概率
                minTicksSinceLastInterrupt: 7200, // 2小时内不重复中断
                messageKey: "QING_WorkInterrupted" // 自定义消息翻译键
            );
        }

        /// <summary>
        /// 示例：尝试让角色逃跑
        /// </summary>
        /// <param name="pawn">要逃跑的角色</param>
        /// <returns>是否成功逃跑</returns>
        public static bool Example_TryForceFlee(Pawn pawn)
        {
            return BehaviorManager.TryForceFlee(
                pawn,
                chance: 0.1f, // 10%的概率
                maxDistance: 15f, // 最大逃跑距离15格
                messageKey: "QING_PawnFlees" // 自定义消息翻译键
            );
        }

        /// <summary>
        /// 示例：尝试破坏角色当前使用的椅子
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <returns>是否成功破坏</returns>
        public static bool Example_TryBreakChair(Pawn pawn)
        {
            return BehaviorManager.TryBreakChair(
                pawn,
                chance: 0.05f, // 5%的概率
                damagePercentage: 0.6f, // 造成60%的伤害
                messageKey: "QING_ChairBroken" // 自定义消息翻译键
            );
        }

        /// <summary>
        /// 示例：检查角色是否独处
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <returns>是否独处</returns>
        public static bool Example_CheckIfAlone(Pawn pawn)
        {
            return BehaviorManager.IsPawnAlone(pawn, 10f);
        }

        /// <summary>
        /// 示例：给角色添加想法
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="thoughtDef">想法定义</param>
        /// <returns>是否成功添加</returns>
        public static bool Example_AddThought(Pawn pawn, ThoughtDef thoughtDef)
        {
            return BehaviorManager.TryAddThought(pawn, thoughtDef, 1f);
        }

        #endregion

        #region 综合使用示例

        /// <summary>
        /// 示例：根据环境条件触发行为
        /// </summary>
        /// <param name="pawn">角色</param>
        public static void Example_EnvironmentBasedBehavior(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null)
                return;

            // 检查是否在海边
            if (Example_CheckIfNearSea(pawn))
            {
                // 在海边时的行为
                Log.Message($"{pawn.LabelShort} 在海边，心情愉快！");
                // 可以在这里添加具体的行为逻辑
            }

            // 检查是否在山区
            if (Example_CheckIfNearMountain(pawn))
            {
                // 在山区时的行为
                Log.Message($"{pawn.LabelShort} 在山区，感到宁静！");
                // 可以在这里添加具体的行为逻辑
            }

            // 检查天气
            string weather = Example_CheckWeather(pawn.Map);
            if (weather == "正在下雨")
            {
                // 下雨时的行为
                Log.Message($"{pawn.LabelShort} 在雨中，感到湿润！");
                // 可以在这里添加具体的行为逻辑
            }

            // 检查是否独处
            if (Example_CheckIfAlone(pawn))
            {
                // 独处时的行为
                Log.Message($"{pawn.LabelShort} 独处中，感到孤独！");
                // 可以在这里添加具体的行为逻辑
            }
        }

        /// <summary>
        /// 示例：定期行为检查
        /// </summary>
        /// <param name="pawn">角色</param>
        public static void Example_PeriodicBehaviorCheck(Pawn pawn)
        {
            if (pawn == null || pawn.Map == null)
                return;

            // 每60tick检查一次工作中断
            if (Find.TickManager.TicksGame % 60 == 0)
            {
                Example_TryInterruptWork(pawn);
            }

            // 每300tick检查一次逃跑行为
            if (Find.TickManager.TicksGame % 300 == 0)
            {
                Example_TryForceFlee(pawn);
            }

            // 每500tick检查一次椅子破坏
            if (Find.TickManager.TicksGame % 500 == 0)
            {
                Example_TryBreakChair(pawn);
            }

            // 每2000tick清理一次缓存和无效记录
            if (Find.TickManager.TicksGame % 2000 == 0)
            {
                EnvironmentDetector.CleanupCache();
                BehaviorManager.CleanupInvalidRecords();
            }
        }

        #endregion
    }
}

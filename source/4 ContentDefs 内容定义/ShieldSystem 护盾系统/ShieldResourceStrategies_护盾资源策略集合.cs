using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 食物资源策略
    /// 处理护盾消耗食物资源的逻辑
    /// </summary>
    public class FoodResourceStrategy : IShieldResourceStrategy
    {
        public ShieldResourceType ResourceType => ShieldResourceType.Food;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            var food = pawn?.needs?.food;
            return food != null ? food.CurLevelPercentage * 100f : 0f;
        }

        public bool ConsumeResource(Pawn pawn, float amount)
        {
            var food = pawn?.needs?.food;
            if (food == null) return false;

            float consumptionPercentage = amount / 100f * food.MaxLevel;
            if (food.CurLevel >= consumptionPercentage)
            {
                food.CurLevel -= consumptionPercentage;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 休息资源策略
    /// 处理护盾消耗休息资源的逻辑
    /// </summary>
    public class RestResourceStrategy : IShieldResourceStrategy
    {
        public ShieldResourceType ResourceType => ShieldResourceType.Rest;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            var rest = pawn?.needs?.rest;
            return rest != null ? rest.CurLevelPercentage * 100f : 0f;
        }

        public bool ConsumeResource(Pawn pawn, float amount)
        {
            var rest = pawn?.needs?.rest;
            if (rest == null) return false;

            float consumptionPercentage = amount / 100f * rest.MaxLevel;
            if (rest.CurLevel >= consumptionPercentage)
            {
                rest.CurLevel -= consumptionPercentage;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 舒适度资源策略
    /// 处理护盾消耗舒适度资源的逻辑
    /// </summary>
    public class ComfortResourceStrategy : IShieldResourceStrategy
    {
        public ShieldResourceType ResourceType => ShieldResourceType.Comfort;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            var comfort = pawn?.needs?.comfort;
            return comfort != null ? comfort.CurLevelPercentage * 100f : 0f;
        }

        public bool ConsumeResource(Pawn pawn, float amount)
        {
            var comfort = pawn?.needs?.comfort;
            if (comfort == null) return false;

            float consumptionPercentage = amount / 100f * comfort.MaxLevel;
            if (comfort.CurLevel >= consumptionPercentage)
            {
                comfort.CurLevel -= consumptionPercentage;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 娱乐资源策略
    /// 处理护盾消耗娱乐资源的逻辑
    /// </summary>
    public class JoyResourceStrategy : IShieldResourceStrategy
    {
        public ShieldResourceType ResourceType => ShieldResourceType.Joy;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            var joy = pawn?.needs?.joy;
            return joy != null ? joy.CurLevelPercentage * 100f : 0f;
        }

        public bool ConsumeResource(Pawn pawn, float amount)
        {
            var joy = pawn?.needs?.joy;
            if (joy == null) return false;

            float consumptionPercentage = amount / 100f * joy.MaxLevel;
            if (joy.CurLevel >= consumptionPercentage)
            {
                joy.CurLevel -= consumptionPercentage;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 环境资源策略（室外/室内）—— 条件型策略
    ///
    /// 语义说明（条件型，不是消耗型）：
    /// · GetCurrentResourceValue 把「是否处于指定环境」这个布尔条件伪装成百分比：
    ///   条件成立返回 100，不成立返回 0；
    /// · ConsumeResource 不扣除任何资源，只回答「条件是否成立」。
    /// 因此该策略实现的是「护盾只能在室外/室内充能」，不存在资源被消耗光的可能。
    /// </summary>
    public class EnvironmentResourceStrategy(bool requireOutdoors) : IShieldResourceStrategy
    {
        private readonly bool requireOutdoors = requireOutdoors;

        public ShieldResourceType ResourceType => 
            requireOutdoors ? ShieldResourceType.Outdoors : ShieldResourceType.Indoors;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            if (pawn?.Map == null || !pawn.Spawned) return 0f;
            bool isOutdoors = !pawn.PositionHeld.Roofed(pawn.Map);
            return (isOutdoors == requireOutdoors) ? 100f : 0f;
        }

        /// <summary>
        /// 条件型：不消耗资源，仅返回当前环境条件是否成立
        /// </summary>
        public bool ConsumeResource(Pawn pawn, float amount)
        {
            return GetCurrentResourceValue(pawn) > 0f;
        }
    }

    /// <summary>
    /// 美观度资源策略 —— 条件型策略
    ///
    /// 语义说明（条件型，不是消耗型）：
    /// · GetCurrentResourceValue 把周围平均美观度换算成百分比充能效率：
    ///   每点美观度 = 10%，并**钳制到 0-100**；
    /// · ConsumeResource 恒返回 true（美观度是被动环境值，无法被「消耗」）。
    ///
    /// 为什么要钳制（修复前的真实问题）：
    ///   原实现直接返回 BeautyUtility.AverageBeautyPerceptible(...) * 10f，
    ///   而美观度可以为负（垃圾、尸体、血迹）也能远大于 10（雕像房间），
    ///   于是返回值可能是 -80 或 +300：
    ///     · 负值会让 HediffComp_Shield.PostTick 里 `currentResourceValue <= 0f` 直接 return，
    ///       表现为「环境太丑 → 护盾永久不充能」，但这一行为此前没有任何注释或文档说明；
    ///     · 超过 100 的值没有意义（调用方只判断 > 0，但 UI 显示会失真）。
    ///   钳制后语义收敛为「美观度充能效率：0% - 100%」。
    /// </summary>
    public class BeautyResourceStrategy : IShieldResourceStrategy
    {
        public ShieldResourceType ResourceType => ShieldResourceType.Beauty;

        /// <summary>每点美观度折算的充能百分比</summary>
        private const float BeautyToPercentFactor = 10f;
        /// <summary>充能百分比下限（美观度为负时按 0 处理，即不充能）</summary>
        private const float MinPercent = 0f;
        /// <summary>充能百分比上限</summary>
        private const float MaxPercent = 100f;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            if (pawn?.Map == null || !pawn.Spawned) return 0f;
            // 先钳制再返回：把「负美观度」和「极高美观度」都收敛到合法百分比区间
            return Mathf.Clamp(
                BeautyUtility.AverageBeautyPerceptible(pawn.Position, pawn.Map) * BeautyToPercentFactor,
                MinPercent,
                MaxPercent);
        }

        /// <summary>
        /// 条件型：美观度无法被消耗，恒返回 true（永远不会因为「资源耗尽」而停止充能）
        /// </summary>
        public bool ConsumeResource(Pawn pawn, float amount)
        {
            return true;
        }
    }
}

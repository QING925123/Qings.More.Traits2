using RimWorld;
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
    /// 环境资源策略（室外/室内）
    /// 处理护盾基于环境类型的充能逻辑
    /// </summary>
    public class EnvironmentResourceStrategy : IShieldResourceStrategy
    {
        private readonly bool requireOutdoors;

        public EnvironmentResourceStrategy(bool requireOutdoors)
        {
            this.requireOutdoors = requireOutdoors;
        }

        public ShieldResourceType ResourceType => 
            requireOutdoors ? ShieldResourceType.Outdoors : ShieldResourceType.Indoors;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            if (pawn?.Map == null || !pawn.Spawned) return 0f;
            bool isOutdoors = !pawn.PositionHeld.Roofed(pawn.Map);
            return (isOutdoors == requireOutdoors) ? 100f : 0f;
        }

        public bool ConsumeResource(Pawn pawn, float amount)
        {
            return GetCurrentResourceValue(pawn) > 0f;
        }
    }

    /// <summary>
    /// 美观度资源策略
    /// 处理护盾基于美观度的充能逻辑
    /// </summary>
    public class BeautyResourceStrategy : IShieldResourceStrategy
    {
        public ShieldResourceType ResourceType => ShieldResourceType.Beauty;

        public float GetCurrentResourceValue(Pawn pawn)
        {
            if (pawn?.Map == null || !pawn.Spawned) return 0f;
            return BeautyUtility.AverageBeautyPerceptible(pawn.Position, pawn.Map) * 10f;
        }

        public bool ConsumeResource(Pawn pawn, float amount)
        {
            return true;
        }
    }
}

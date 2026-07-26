using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 护盾资源策略工厂
    /// 使用工厂模式创建和管理资源处理策略实例
    /// </summary>
    public static class ShieldResourceStrategyFactory
    {
        /// <summary>
        /// 策略实例缓存字典
        /// 使用静态字典缓存所有策略实例，避免重复创建
        /// </summary>
        private static readonly Dictionary<ShieldResourceType, IShieldResourceStrategy> strategies;

        /// <summary>
        /// 静态构造函数：初始化所有策略实例
        /// </summary>
        static ShieldResourceStrategyFactory()
        {
            strategies = new Dictionary<ShieldResourceType, IShieldResourceStrategy>
            {
                { ShieldResourceType.Food, new FoodResourceStrategy() },
                { ShieldResourceType.Rest, new RestResourceStrategy() },
                { ShieldResourceType.Comfort, new ComfortResourceStrategy() },
                { ShieldResourceType.Outdoors, new EnvironmentResourceStrategy(true) },
                { ShieldResourceType.Indoors, new EnvironmentResourceStrategy(false) },
                { ShieldResourceType.Joy, new JoyResourceStrategy() },
                { ShieldResourceType.Beauty, new BeautyResourceStrategy() }
            };
        }

        /// <summary>
        /// 获取资源处理策略
        /// </summary>
        /// <param name="resourceType">资源类型</param>
        /// <returns>对应的资源处理策略，如果不存在则返回null</returns>
        public static IShieldResourceStrategy GetStrategy(ShieldResourceType resourceType)
        {
            if (strategies.TryGetValue(resourceType, out var strategy))
            {
                return strategy;
            }
            LogUtil.Warning($"[QING_Traits] 未找到资源类型 {resourceType} 的处理策略");
            return null;
        }

        /// <summary>
        /// 检查是否支持指定的资源类型
        /// </summary>
        /// <param name="resourceType">资源类型</param>
        /// <returns>是否支持该资源类型</returns>
        public static bool IsSupported(ShieldResourceType resourceType)
        {
            return strategies.ContainsKey(resourceType);
        }

        /// <summary>
        /// 获取所有支持的资源类型
        /// </summary>
        /// <returns>支持的资源类型列表</returns>
        public static IEnumerable<ShieldResourceType> GetSupportedTypes()
        {
            return strategies.Keys;
        }
    }
}

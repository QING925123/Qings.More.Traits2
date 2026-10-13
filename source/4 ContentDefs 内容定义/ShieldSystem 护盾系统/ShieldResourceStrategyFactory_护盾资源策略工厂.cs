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

        /// <summary>
        /// 获取资源类型的本地化显示名
        ///
        /// 设计意图（为什么放在工厂而不是 UI 层）：
        ///   原先 Gizmo 里写了一个 7 分支的 switch，硬枚举每个 ShieldResourceType → 翻译 key。
        ///   新增一种资源类型时要同时改「枚举、策略类、工厂字典、Gizmo 的 switch」四处，
        ///   与「策略模式消除 switch」的初衷矛盾。
        ///   改为约定式命名后：翻译 key = "QING_ResourceType_" + 枚举名，
        ///   UI 层只调用本方法，扩展点收敛回工厂一处。
        ///
        /// 容错策略：
        ///   1. 先用 GetSupportedTypes() 校验该类型是否已注册策略；未注册则直接返回枚举名，
        ///      避免为一个不存在的类型去拼翻译 key；
        ///   2. RimWorld 的 Translate 在 key 缺失时会**原样返回 key**，
        ///      所以再做一次比对，命中这种情况同样回退为枚举名，
        ///      保证玩家看到的最差情况是 "Beauty" 而不是 "QING_ResourceType_Beauty"。
        /// </summary>
        /// <param name="resourceType">资源类型</param>
        /// <returns>本地化显示名；无翻译时回退为枚举名字符串</returns>
        public static string GetDisplayName(ShieldResourceType resourceType)
        {
            // 1. 未注册策略的类型不做翻译查找
            bool supported = false;
            foreach (ShieldResourceType type in GetSupportedTypes())
            {
                if (type == resourceType)
                {
                    supported = true;
                    break;
                }
            }
            if (!supported)
            {
                return resourceType.ToString();
            }

            // 2. 约定式 key：QING_ResourceType_<枚举名>
            string key = "QING_ResourceType_" + resourceType;
            string translated = (string)key.Translate();

            // 3. 翻译缺失时 Translate 返回 key 本身，回退枚举名
            return string.IsNullOrEmpty(translated) || translated == key
                ? resourceType.ToString()
                : translated;
        }
    }
}

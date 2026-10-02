using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn天气检测器
    /// 检测当前地图的天气状态（下雨、晴天、指定天气等）
    /// 对应 HediffApplicationConfig.onlyDuringRain、onlyDuringClearWeather、requiredWeathers 条件
    /// </summary>
    public class PawnWeatherChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测模式
        /// </summary>
        public enum WeatherCheckMode
        {
            /// <summary>
            /// 检测是否下雨（雨量 > 0.01）
            /// </summary>
            Raining,

            /// <summary>
            /// 检测是否晴天（无雨无雪）
            /// </summary>
            Clear,

            /// <summary>
            /// 检测是否为指定天气
            /// </summary>
            SpecificWeather
        }

        /// <summary>
        /// 检测模式
        /// </summary>
        public WeatherCheckMode Mode { get; set; } = WeatherCheckMode.Raining;

        /// <summary>
        /// 要求的天气列表（defName形式）
        /// 仅当 Mode 为 SpecificWeather 时有效
        /// </summary>
        public List<string> RequiredWeathers { get; set; }

        /// <summary>
        /// 要求的天气定义（直接使用WeatherDef）
        /// 仅当 Mode 为 SpecificWeather 时有效
        /// 优先于 RequiredWeathers 使用
        /// </summary>
        public WeatherDef RequiredWeatherDef { get; set; }

        public override string CheckerId => "PawnWeather";

        public override string Label => "天气检测";

        public override string Description => "检测当前地图的天气状态";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：天气变化通过事件驱动触发，桥接方法已有间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.Map == null)
                return false;

            // ✅ v3性能优化：优先使用Map级别天气缓存
            // 从GameComponent缓存读取，避免每个Pawn都重复访问weatherManager
            WeatherDef curWeather = GameComponent_HediffExtension.GetMapWeather(context.Pawn.Map);

            // 缓存不可用时回退到直接访问
            if (curWeather == null)
            {
                curWeather = context.Pawn.Map.weatherManager.curWeather;
            }

            switch (Mode)
            {
                case WeatherCheckMode.Raining:
                    if (curWeather.rainRate >= 0.01f)
                    {
                        context.ResultDetail = $"当前天气: {curWeather.label}, 雨量: {curWeather.rainRate:F2}";
                        return true;
                    }
                    return false;

                case WeatherCheckMode.Clear:
                    if (curWeather.rainRate <= 0.01f && curWeather.snowRate <= 0.01f)
                    {
                        context.ResultDetail = $"当前天气: {curWeather.label} (晴天)";
                        return true;
                    }
                    return false;

                case WeatherCheckMode.SpecificWeather:
                    // 优先使用 RequiredWeatherDef
                    if (RequiredWeatherDef != null)
                    {
                        if (curWeather == RequiredWeatherDef)
                        {
                            context.ResultDetail = $"当前天气: {curWeather.label}";
                            return true;
                        }
                        return false;
                    }

                    if (RequiredWeathers == null || RequiredWeathers.Count == 0)
                        return false;

                    if (RequiredWeathers.Contains(curWeather.defName))
                    {
                        context.ResultDetail = $"当前天气: {curWeather.label}";
                        return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}

using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits
{
    public class ThoughtWorker_RainLover : ThoughtWorker
    {
        private static readonly List<string> LovedWeatherDefNames =
        [
            // 水相关天气
            "Rain",                    // 雨
            "GentleRain",              // 小雨
            "HeavyRain",                // 大雨
            "FoggyRain",               // 雾雨
            "RainyThunderstorm",         // 雷雨
            "DryThunderstorm",          // 干雷暴
            "Fog",                     // 雾
            "Snow",                     // 雪（降水）
            "GentleSnow",              // 小雪
            "HardSnow",                 // 大雪
            
            // DLC相关天气
            "UnnaturalFog",            // 异常雾（Anomaly DLC）
            "GrayPall"                 // 灰色阴霾（Anomaly DLC）
        ];

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (!p.story?.traits?.HasTrait(TraitDef.Named("QING_JYZ")) ?? true)
                return ThoughtState.Inactive;

            Map map = p.Map;
            if (map == null)
                return ThoughtState.Inactive;

            WeatherDef currentWeather = map.weatherManager.CurWeatherPerceived;
            bool isLovedWeather = LovedWeatherDefNames.Contains(currentWeather.defName);

            return ThoughtState.ActiveAtStage(isLovedWeather ? 0 : 1);
        }
    }
}

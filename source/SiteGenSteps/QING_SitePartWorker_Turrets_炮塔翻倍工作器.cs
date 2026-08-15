using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 任务炮塔部件的工作器
    /// 继承原版 SitePartWorker_Turrets，将炮塔数量翻倍，
    /// 以"炮塔代替人海"的方式增强任务守备强度，避免过度堆人
    /// </summary>
    public class QING_SitePartWorker_Turrets : SitePartWorker_Turrets
    {
        /// <summary>
        /// 炮塔数量倍率（原版按威胁点数/炮塔战力计算，此处翻倍）
        /// </summary>
        private const float TurretsMultiplier = 2f;

        public override SitePartParams GenerateDefaultParams(float myThreatPoints, PlanetTile tile, Faction faction)
        {
            SitePartParams parms = base.GenerateDefaultParams(myThreatPoints, tile, faction);
            // 炮塔数量翻倍（原版 clamp 2~11，这里放大到 4~18）
            parms.turretsCount = Mathf.Clamp(Mathf.RoundToInt(parms.turretsCount * TurretsMultiplier), 4, 18);
            return parms;
        }
    }
}

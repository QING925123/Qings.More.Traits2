using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 充电站兼容扩展 —— 声明某个充电站对哪些"非机械体"种族开放。
    ///
    /// 背景：
    /// 原版 Building_MechCharger.IsCompatibleWithCharger(ThingDef chargerDef, ThingDef mechRace)
    /// 只允许同时满足以下三条的种族使用充电站：
    ///   ① race.IsMechanoid == true
    ///   ② 带有 CompProperties_OverseerSubject 组件
    ///   ③ race.mechWeightClass != null
    /// 人类等非机械体种族被直接判定为不合格，导致选择"带到充电站"时提示
    /// "没有合适的充电站"（CannotCarryToRechargerNoneAvailable）。
    ///
    /// 本扩展挂在充电站的 ThingDef 上，用于显式声明"该充电站对非机械体开放"。
    /// 只有声明了本扩展的充电站才会被放行，未声明的充电站行为与原版完全一致。
    ///
    /// 备注：放行只解除"物种白名单"这一道限制，
    ///       供电（PowerNet）、废料已满（IsFullOfWaste）、已被占用等判定仍然由原版逻辑负责。
    /// </summary>
    public class ModExtension_QING_MechCharger : DefModExtension
    {
        /// <summary>
        /// 是否允许非机械体使用本充电站。
        /// 默认 false，即完全保持原版行为。
        /// </summary>
        public bool allowNonMechanoid = false;

        /// <summary>
        /// 种族白名单。为空或未配置时表示"允许所有非机械体种族"。
        /// 配置后仅列表内的种族可以使用本充电站。
        /// </summary>
        public List<ThingDef> allowedRaces;

        /// <summary>
        /// 判断指定种族是否被允许使用本充电站。
        /// </summary>
        /// <param name="raceDef">待判定的种族 ThingDef（即 pawn.def）</param>
        /// <returns>允许返回 true</returns>
        public bool AllowsRace(ThingDef raceDef)
        {
            // 未开启放行开关，或传入的种族无效 → 不放行
            if (!allowNonMechanoid || raceDef?.race == null)
            {
                return false;
            }

            // 配置了白名单且非空时，只放行白名单内的种族
            if (allowedRaces != null && allowedRaces.Count > 0 && !allowedRaces.Contains(raceDef))
            {
                return false;
            }

            return true;
        }
    }
}

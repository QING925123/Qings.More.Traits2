using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn游戏事件/条件检测器
    /// 检测当前地图是否处于指定的游戏事件/条件中（如日食、热浪、寒流等）
    /// 对应 HediffApplicationConfig.requiredGameConditions 条件
    /// </summary>
    public class PawnGameConditionChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 要求的游戏事件列表（defName形式）
        /// 只要满足其中任意一个即通过检测
        /// </summary>
        public List<string> RequiredGameConditions { get; set; }

        /// <summary>
        /// 要求的游戏事件定义列表（直接使用GameConditionDef）
        /// 优先于 RequiredGameConditions 使用
        /// </summary>
        public List<GameConditionDef> RequiredGameConditionDefs { get; set; }

        /// <summary>
        /// 是否要求满足所有条件（默认false，满足任意一个即可）
        /// </summary>
        public bool RequireAll { get; set; } = false;

        public override string CheckerId => "PawnGameCondition";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制：游戏事件变化需要实时响应，桥接方法已有60/180tick间隔控制
        /// </summary>
        public override int CooldownTicks => 0;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            var manager = context.Pawn?.Map?.gameConditionManager;
            if (manager == null) return false;

            if (RequiredGameConditionDefs is { Count: > 0 } defs)
            {
                foreach (var def in defs)
                    if ((def != null && manager.ConditionIsActive(def)) != RequireAll)
                        return !RequireAll;
                return RequireAll;
            }

            if (RequiredGameConditions is not { Count: > 0 } names) return false;

            foreach (var name in names)
            {
                var def = DefDatabase<GameConditionDef>.GetNamed(name, false);
                if ((def != null && manager.ConditionIsActive(def)) != RequireAll)
                    return !RequireAll;
            }
            return RequireAll;
        }
    }
}

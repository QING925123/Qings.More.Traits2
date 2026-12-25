using Verse;
using RimWorld;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn季节检测器
    /// 检测当前季节是否为指定季节
    /// 整合自 EnvironmentDetector_环境检测工具
    /// </summary>
    public class PawnSeasonChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 要求的季节
        /// </summary>
        public Season RequiredSeason { get; set; } = Season.Spring;

        /// <summary>
        /// 是否检测温暖季节（春天或夏天）
        /// </summary>
        public bool CheckWarmSeason { get; set; } = false;

        /// <summary>
        /// 是否检测寒冷季节（秋天或冬天）
        /// </summary>
        public bool CheckColdSeason { get; set; } = false;

        public override string CheckerId => "PawnSeason";

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 禁用冷却机制（与项目其它检测器约定保持一致）
        /// 季节检测依赖每 Tick 的实时状态，若保留默认 60000 Tick 冷却，
        /// 动态触发系统在某个季节条件成立后会加锁，导致同一小人的所有季节判定被阻塞 1 游戏日。
        /// </summary>
        public override int CooldownTicks => 0;

        /// <summary>
        /// 结果缓存键（修复四季心情同时显示的问题）
        /// 基类默认实现仅使用 CheckerId（恒为 "PawnSeason"），
        /// 导致「春/夏/秋/冬」四个参数不同的检测共用同一缓存键：
        /// 同一 Tick 内第一个成立的季节把缓存写成 true，
        /// 其余季节命中缓存后同样返回 true，于是四季心情全部挂在同一小人身上。
        /// 这里将判定参数拼入缓存键，保证不同季节/温冷检测结果相互独立。
        /// </summary>
        public override string GetCacheKey()
        {
            // 温暖季节检测（春/夏）
            if (CheckWarmSeason)
                return "PawnSeason_Warm";

            // 寒冷季节检测（秋/冬）
            if (CheckColdSeason)
                return "PawnSeason_Cold";

            // 指定单一季节检测
            return RequiredSeason switch
            {
                Season.Spring => "PawnSeason_Spring",
                Season.Summer => "PawnSeason_Summer",
                Season.Fall => "PawnSeason_Fall",
                Season.Winter => "PawnSeason_Winter",
                Season.PermanentSummer => "PawnSeason_PermanentSummer",
                Season.PermanentWinter => "PawnSeason_PermanentWinter",
                _ => "PawnSeason_" + RequiredSeason
            };
        }

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn?.MapHeld == null)
                return false;

            Season currentSeason = GenLocalDate.Season(context.Pawn.MapHeld.Tile);

            // 检测温暖季节
            if (CheckWarmSeason)
            {
                if (currentSeason == Season.Spring || currentSeason == Season.Summer)
                {
                    return true;
                }
                return false;
            }

            // 检测寒冷季节
            if (CheckColdSeason)
            {
                if (currentSeason == Season.Fall || currentSeason == Season.Winter)
                {
                    return true;
                }
                return false;
            }

            // 检测特定季节
            if (currentSeason == RequiredSeason)
            {
                return true;
            }

            return false;
        }

        // 原 GetSeasonLabel(Season) 方法只返回中文字符串供 context.ResultDetail 使用，
        // 全项目已无任何调用方，且其消费者已被清理，故一并删除
    }
}

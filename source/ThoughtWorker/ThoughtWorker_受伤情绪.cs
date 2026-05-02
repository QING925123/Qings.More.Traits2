using QING_Traits.ConditionCheckers;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 受伤记忆心情工具类（事件驱动版）
    /// 不再继承 ThoughtWorker 进行轮询检测，
    /// 而是通过公共伤害事件库 PawnRecentlyDamagedChecker 在受伤时主动注入记忆
    /// 
    /// 使用方式：
    /// - 由 PawnRecentlyDamagedChecker.NotifyDamageTaken() 在受伤事件触发时自动调用
    /// - 也可被其他模块手动调用：InjuryMemoryUtility.TryGiveInjuryMemory(pawn)
    /// </summary>
    public static class InjuryMemoryUtility
    {
        /// <summary>
        /// 受伤记忆心情Def名称
        /// </private>
        private const string InjuryThoughtDefName = "QING_Thought_RecentlyInjured";

        /// <summary>
        /// 尝试给Pawn添加一条受伤记忆心情
        /// 由公共伤害事件库在 NotifyDamageTaken 时自动调用
        /// 也可被其他模块手动调用
        /// </summary>
        /// <param name="pawn">目标Pawn</param>
        public static void TryGiveInjuryMemory(Pawn pawn)
        {
            if (pawn == null || pawn.needs?.mood == null)
                return;

            // 死亡或被降落的角色不添加记忆
            if (pawn.Dead || pawn.Downed)
                return;

            // 获取记忆心情Def
            ThoughtDef thoughtDef = ThoughtDef.Named(InjuryThoughtDefName);
            if (thoughtDef == null)
                return;

            // 给Pawn的记忆槽中添加一条记忆
            // RimWorld原生的记忆系统会自动处理：
            /// - stackLimit: 同种记忆最多叠加几条
            /// - durationDays: 每条记忆持续多久后自动消失
            pawn.needs.mood.thoughts.memories.TryGainMemory(thoughtDef);
        }
    }
}

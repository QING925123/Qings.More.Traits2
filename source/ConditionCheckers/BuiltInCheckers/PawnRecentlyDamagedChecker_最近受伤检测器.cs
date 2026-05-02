using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// Pawn最近受伤检测器（公共事件库）
    /// 从事件计数器的伤害补丁逻辑迁移而来，作为公共的伤害事件检测入口
    /// 供事件计数器、条件检测系统等所有需要检测受伤事件的模块调用
    /// </summary>
    public class PawnRecentlyDamagedChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 静态字典：记录每个Pawn最后受到的伤害信息
        /// Key = Pawn.thingIDNumber, Value = (最后受伤tick, 伤害量)
        /// </summary>
        private static readonly Dictionary<int, (int tick, float damageAmount)> lastDamageRecords = [];

        /// <summary>
        /// 检测时间窗口（ticks），默认60刻≈1秒
        /// 超过此时间的伤害记录视为过期
        /// </summary>
        public int TimeWindowTicks { get; set; } = 60;

        /// <summary>
        /// 最小伤害阈值，默认0（任何非0伤害都记录）
        /// </summary>
        public float MinDamageAmount { get; set; } = 0f;

        /// <summary>
        /// 是否忽略0伤害，默认true
        /// </summary>
        public bool IgnoreZeroDamage { get; set; } = true;

        public override string CheckerId => "PawnRecentlyDamaged";

        public override string Label => "最近受伤检测";

        public override string Description => "检测Pawn在指定时间窗口内是否受到过伤害";

        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            int currentTick = Find.TickManager.TicksGame;

            if (!lastDamageRecords.TryGetValue(context.Pawn.thingIDNumber, out var record))
                return false;

            // 检查是否在时间窗口内
            if (currentTick - record.tick > TimeWindowTicks)
                return false;

            // 检查最小伤害阈值
            if (record.damageAmount < MinDamageAmount)
                return false;

            context.ResultDetail = $"最近受过伤: {record.damageAmount}点 ({currentTick - record.tick}刻前)";
            context.DamageInfo ??= new DamageInfo(DamageDefOf.Scratch, record.damageAmount);
            return true;
        }

        #region 公共事件通知方法

        /// <summary>
        /// 通知某Pawn受到了伤害（公共入口方法）
        /// 由Harmony补丁调用，统一处理所有伤害事件的分发逻辑
        /// 原逻辑来自 HediffComp_QING_EventCounter.PreApplyDamagePrefix
        /// </summary>
        /// <param name="pawn">受到伤害的Pawn</param>
        /// <param name="dinfo">伤害信息</param>
        public static void NotifyDamageTaken(Pawn pawn, DamageInfo dinfo)
        {
            if (pawn == null || pawn.health?.hediffSet == null)
                return;

            // 记录伤害信息到静态字典
            lastDamageRecords[pawn.thingIDNumber] = (Find.TickManager.TicksGame, dinfo.Amount);

            // 分发事件：遍历该Pawn身上所有健康状态，找到事件计数器组件并触发计数
            var hediffs = pawn.health.hediffSet.hediffs.ToList();
            foreach (var hediff in hediffs)
            {
                var counterComp = hediff.TryGetComp<HediffComp_QING_EventCounter>();
                if (counterComp != null && counterComp.Props.counterType == CounterType.Damage)
                {
                    counterComp.OnEventTriggered(dinfo.Amount);
                }
            }

            // 注入受伤记忆心情（事件驱动，不依赖ThoughtWorker轮询）
            InjuryMemoryUtility.TryGiveInjuryMemory(pawn);
        }

        /// <summary>
        /// 获取Pawn最后受伤时的伤害量
        /// 如果没有记录返回0
        /// </summary>
        public static float GetLastDamageAmount(Pawn pawn)
        {
            if (pawn == null || !lastDamageRecords.TryGetValue(pawn.thingIDNumber, out var record))
                return 0f;
            return record.damageAmount;
        }

        /// <summary>
        /// 获取Pawn最后受伤距离现在的ticks数
        /// 如果没有记录返回int.MaxValue
        /// </summary>
        public static int GetTicksSinceLastDamage(Pawn pawn)
        {
            if (pawn == null || !lastDamageRecords.TryGetValue(pawn.thingIDNumber, out var record))
                return int.MaxValue;
            return Find.TickManager.TicksGame - record.tick;
        }

        /// <summary>
        /// 清理指定Pawn的受伤记录
        /// </summary>
        public static void ClearDamageRecord(Pawn pawn)
        {
            if (pawn != null)
                lastDamageRecords.Remove(pawn.thingIDNumber);
        }

        /// <summary>
        /// 清理所有过期的受伤记录（定期调用防止内存泄漏）
        /// </summary>
        public static void CleanupExpiredRecords()
        {
            int currentTick = Find.TickManager.TicksGame;
            int maxAge = 3600000; // 最大保留1游戏年

            var expiredKeys = lastDamageRecords
                .Where(kv => currentTick - kv.Value.tick > maxAge)
                .Select(kv => kv.Key)
                .ToList();

            foreach (var key in expiredKeys)
            {
                lastDamageRecords.Remove(key);
            }
        }

        #endregion
    }
}

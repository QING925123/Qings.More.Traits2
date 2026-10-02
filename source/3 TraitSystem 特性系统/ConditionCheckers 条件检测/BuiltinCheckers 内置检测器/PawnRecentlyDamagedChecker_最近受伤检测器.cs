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
        /// 性能优化：
        /// 1. 缩短清理窗口至7游戏天，避免长时间运行后字典膨胀
        /// 2. 清理已死亡/销毁/离开地图的Pawn记录，防止内存泄漏
        /// </summary>
        public static void CleanupExpiredRecords()
        {
            if (lastDamageRecords.Count == 0)
                return;

            int currentTick = Find.TickManager.TicksGame;
            int maxAge = 600000; // 最大保留时间：7游戏天（原为1年，过长会导致内存膨胀）

            var invalidKeys = new List<int>();

            foreach (var kv in lastDamageRecords)
            {
                int pawnId = kv.Key;
                int lastTick = kv.Value.tick;

                // 条件1：记录超过最大保留时间
                bool isExpired = currentTick - lastTick > maxAge;

                // 条件2：Pawn已不在任何玩家地图上（可能已死亡/销毁/离开）
                bool isPawnGone = true;
                if (Current.Game != null && Find.Maps != null)
                {
                    foreach (var map in Find.Maps)
                    {
                        if (map.mapPawns?.AllPawns?.Any(p => p.thingIDNumber == pawnId) == true)
                        {
                            isPawnGone = false;
                            break;
                        }
                    }
                }

                if (isExpired || isPawnGone)
                {
                    invalidKeys.Add(pawnId);
                }
            }

            // 批量移除无效记录
            foreach (var key in invalidKeys)
            {
                lastDamageRecords.Remove(key);
            }
        }

        #endregion
    }
}

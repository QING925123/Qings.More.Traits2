using System.Collections.Generic;
using System.Linq;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem.EventSystem;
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
        /// 清理过期记录时的临时键缓冲区（复用，避免每次清理都分配新 List 产生垃圾）
        /// 本项目全程单线程，不存在并发访问
        /// </summary>
        private static readonly List<int> cleanupBuffer = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让受伤记录接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        ///
        /// 为什么必须清：
        ///   1. 键是 pawn.thingIDNumber，只在单个存档内唯一 —— 读档后别的 Pawn 可能复用它，
        ///      条件检测会读到上一个存档的「最近受伤」结论；
        ///   2. 读档后 TicksGame 回退，CleanupExpiredRecords 里的
        ///      `currentTick - 记录tick > maxAge` 长期为假，过期记录再也清理不掉。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "RecentlyDamagedRecord";

            public override int ItemCount => lastDamageRecords.Count;

            /// <summary>
            /// 作用域：GameState —— 记录的是本存档 Pawn 的受伤时刻
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：136 —— 纯记录字典，无依赖
            /// </summary>
            public override int ClearPriority => 136;

            /// <summary>
            /// 状态存储型缓存：只记录「最后受伤 tick / 伤害量」，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAllDamageRecords();
            }
        }

        #endregion

        /// <summary>
        /// 清空全部受伤记录
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// 命名刻意避开基类的 ClearAll：ConditionCheckerBase 也有一个同名的静态清理方法，
        /// 派生类里重名会触发 CS0108（隐藏基类成员）并造成调用歧义。
        /// </summary>
        public static void ClearAllDamageRecords()
        {
            lastDamageRecords.Clear();
        }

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

            // 分发事件：派发到语义事件总线，由 PawnCounterEventHandler 统一处理计数器递增。
            // 这里原先内联着「遍历 hediff 找 Damage 计数器」的一段逻辑，与 PatchManager_Event
            // 里另外 11 处逐句同形（本方法注释也自陈「原逻辑来自 PreApplyDamagePrefix」）。
            // 收拢到总线后，这份判定规则在全项目只存在一份实现。
            // 走的是 TriggerEventImmediately 语义：计数器绝不能被去重缓存吞掉，
            // 否则 600 tick 内的连续受击只会被记成一次，直接吃掉计数。
            Qing_EventDispatch.NotifyCounter(pawn, CounterType.Damage, dinfo.Amount);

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
        /// 清理所有过期的受伤记录（定期调用，防止字典无上限膨胀）
        ///
        /// 性能说明（本方法曾是一处 O(n×m) 热点）：
        /// 旧实现在遍历每条记录时，还会再遍历 Find.Maps 上每张地图的全部 Pawn，
        /// 用 LINQ Any 判断「这个 pawnId 是否还在地图上」，单次代价是 记录数 × 全图 Pawn 数；
        /// 后期存档（数百条记录 × 上百 Pawn × 多张地图）里每次调用都要做数万次比较。
        ///
        /// 现在只按 tick 过期判断，复杂度降为 O(n)，零 LINQ、零分配：
        /// - 记录里存的是 (tick, damageAmount)，**不持有任何 Pawn 引用**，
        ///   所以「Pawn 死亡后记录残留」不会造成内存泄漏，最多多占 16 字节；
        ///   真正的风险是字典无上限增长，这一点由「超过 maxAge 即删」完整覆盖；
        /// - 读档后 TicksGame 会回退，此时 currentTick - lastTick 变成负数，
        ///   仅靠 isExpired 判不出来，因此额外加一条「lastTick 落在未来」的兜底判定
        ///   （正常读档路径已由 RecentlyDamagedRecord 桥接整体清空，这里只是双保险）。
        /// </summary>
        public static void CleanupExpiredRecords()
        {
            if (lastDamageRecords.Count == 0)
                return;

            int currentTick = Find.TickManager.TicksGame;
            const int maxAge = 600000; // 最大保留时间：7 游戏天

            // 复用缓冲区，避免每次清理都 new List<int>() 产生垃圾
            cleanupBuffer.Clear();

            foreach (var kv in lastDamageRecords)
            {
                int lastTick = kv.Value.tick;

                // 记录过期，或记录的 tick 落在未来（读档回退导致），都视为无效
                if (currentTick - lastTick > maxAge || lastTick > currentTick)
                {
                    cleanupBuffer.Add(kv.Key);
                }
            }

            // 批量移除无效记录（先收集再删除，避免遍历中修改字典）
            for (int i = 0; i < cleanupBuffer.Count; i++)
            {
                lastDamageRecords.Remove(cleanupBuffer[i]);
            }

            cleanupBuffer.Clear();
        }

        #endregion
    }
}

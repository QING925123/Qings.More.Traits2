using System.Collections.Generic;
using Verse;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件触发状态管理器（GameComponent）
    ///
    /// 【职责】
    /// 保存事件触发框架的两类跨 Tick/跨存档状态：
    ///   1. 冷却记录：同一 Pawn + 同一事件在冷却期内不重复触发
    ///   2. 每人一次记录：oncePerPawn=true 的事件，每个 Pawn 只触发一次
    ///
    /// 【存储模式】
    /// 冷却采用"绝对到期 Tick"存储（参考 GameComponent_PeriodicEventCooldown），
    /// 查询时 O(1) 比较 currentTick >= expirationTick，无需每帧递减。
    /// 状态键统一为：{eventKey}|{pawnID}，保证同一 Pawn 同一事件粒度。
    /// </summary>
    public class GameComponent_EventTriggerState(Game game) : GameComponent
    {
        /// <summary>
        /// RimWorld 通过 Activator.CreateInstance(type, game) 反射实例化 GameComponent，
        /// (Game) 构造签名是框架硬性要求，不能移除。
        /// 该字段仅为满足构造契约保留（与 GameComponent_YQ_元气管理器 等既有写法一致）。
        /// </summary>
        private readonly Game game = game;

        /// <summary>
        /// 冷却到期 Tick 字典：Key = {eventKey}|{pawnID}, Value = 冷却到期的全局Tick数
        /// </summary>
        private Dictionary<string, int> cooldownDict = [];

        /// <summary>
        /// 每人一生一次记录集合：元素 = {eventKey}|{pawnID}
        /// </summary>
        private HashSet<string> onceTriggeredSet = [];

        #region 冷却接口

        /// <summary>
        /// 检查某个 Pawn 的某事件是否已过冷却期（无记录 = 可以触发）
        /// </summary>
        public bool CanTrigger(string eventKey, Pawn pawn)
        {
            if (pawn == null || string.IsNullOrEmpty(eventKey)) return true;

            string stateKey = BuildStateKey(eventKey, pawn);
            if (cooldownDict.TryGetValue(stateKey, out int expirationTick))
            {
                return GenTicks.TicksGame >= expirationTick;
            }
            return true;
        }

        /// <summary>
        /// 设置某个 Pawn 的某事件冷却（存储绝对到期 Tick）
        /// </summary>
        public void SetCooldown(string eventKey, Pawn pawn, int cooldownTicks)
        {
            if (pawn == null || string.IsNullOrEmpty(eventKey) || cooldownTicks <= 0) return;

            string stateKey = BuildStateKey(eventKey, pawn);
            cooldownDict[stateKey] = GenTicks.TicksGame + cooldownTicks;
        }

        #endregion

        #region 每人一次接口

        /// <summary>
        /// 检查某个 Pawn 是否已触发过某事件（每人一生一次）
        /// </summary>
        public bool HasTriggeredOnce(string eventKey, Pawn pawn)
        {
            if (pawn == null || string.IsNullOrEmpty(eventKey)) return false;

            string stateKey = BuildStateKey(eventKey, pawn);
            return onceTriggeredSet.Contains(stateKey);
        }

        /// <summary>
        /// 记录某个 Pawn 已触发过某事件
        /// </summary>
        public void RecordOnce(string eventKey, Pawn pawn)
        {
            if (pawn == null || string.IsNullOrEmpty(eventKey)) return;

            string stateKey = BuildStateKey(eventKey, pawn);
            onceTriggeredSet.Add(stateKey);
        }

        #endregion

        #region 内部工具

        /// <summary>
        /// 构建状态键：{eventKey}|{pawnID}
        /// 使用 pawn.thingIDNumber（全局唯一、跨存档稳定）
        /// </summary>
        public static string BuildStateKey(string eventKey, Pawn pawn)
        {
            return eventKey + "|" + pawn.thingIDNumber;
        }

        /// <summary>
        /// 用已构建好的状态键检查冷却（供 TryTrigger 复用同一键，省去重复拼接）
        /// </summary>
        public bool CanTriggerByKey(string stateKey)
        {
            return !cooldownDict.TryGetValue(stateKey, out int expirationTick)
                || GenTicks.TicksGame >= expirationTick;
        }

        /// <summary>
        /// 用已构建好的状态键设置冷却
        /// </summary>
        public void SetCooldownByKey(string stateKey, int cooldownTicks)
        {
            if (cooldownTicks <= 0) return;
            cooldownDict[stateKey] = GenTicks.TicksGame + cooldownTicks;
        }

        /// <summary>
        /// 用已构建好的状态键检查是否已触发过一次
        /// </summary>
        public bool HasTriggeredOnceByKey(string stateKey)
        {
            return onceTriggeredSet.Contains(stateKey);
        }

        /// <summary>
        /// 用已构建好的状态键记录已触发一次
        /// </summary>
        public void RecordOnceByKey(string stateKey)
        {
            onceTriggeredSet.Add(stateKey);
        }

        /// <summary>
        /// 清理已过期冷却记录（由 UnifiedTickScheduler 每60000t 调用，见 EventTriggerStateUtility）
        /// 每人一次记录永不清理（语义上就是"一生一次"）
        /// </summary>
        public void TriggerCleanup()
        {
            if (cooldownDict.Count == 0) return;
            PruneExpired();
        }

        private void PruneExpired()
        {

            int currentTick = GenTicks.TicksGame;
            // 过期超过1游戏天的记录才移除，留缓冲防止边界误删
            int expireThreshold = currentTick - 60000;
            var expiredKeys = new List<string>();

            foreach (var kv in cooldownDict)
            {
                if (kv.Value < expireThreshold)
                {
                    expiredKeys.Add(kv.Key);
                }
            }

            foreach (var key in expiredKeys)
            {
                cooldownDict.Remove(key);
            }
        }

        #endregion

        #region 序列化

        /// <summary>
        /// 存档保存：冷却与每人一次记录都需要跨存档保留
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref cooldownDict, "cooldownDict", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref onceTriggeredSet, "onceTriggeredSet", LookMode.Value);

            cooldownDict ??= [];
            onceTriggeredSet ??= [];
        }

        #endregion
    }

    /// <summary>
    /// 事件触发状态工具类（静态便捷入口）
    /// 事件触发中心与未来事件补丁通过它读写状态，无需直接持有组件实例
    /// </summary>
    internal static class EventTriggerStateUtility
    {
        /// <summary>
        /// 获取事件触发状态组件（null 安全）
        /// </summary>
        internal static GameComponent_EventTriggerState GetComponent()
        {
            return Current.Game?.GetComponent<GameComponent_EventTriggerState>();
        }

        /// <summary>
        /// 检查冷却是否已结束
        /// </summary>
        public static bool CanTrigger(string eventKey, Pawn pawn)
        {
            var component = GetComponent();
            if (component == null) return true; // 组件不可用时放行（保守策略）
            return component.CanTrigger(eventKey, pawn);
        }

        /// <summary>
        /// 设置冷却
        /// </summary>
        public static void SetCooldown(string eventKey, Pawn pawn, int cooldownTicks)
        {
            GetComponent()?.SetCooldown(eventKey, pawn, cooldownTicks);
        }

        /// <summary>
        /// 检查是否已触发过一次（每人一生一次）
        /// </summary>
        public static bool HasTriggeredOnce(string eventKey, Pawn pawn)
        {
            var component = GetComponent();
            if (component == null) return false;
            return component.HasTriggeredOnce(eventKey, pawn);
        }

        /// <summary>
        /// 记录已触发一次
        /// </summary>
        public static void RecordOnce(string eventKey, Pawn pawn)
        {
            GetComponent()?.RecordOnce(eventKey, pawn);
        }

        /// <summary>
        /// 清理过期冷却记录（由 UnifiedTickScheduler 的 60000t 桶调用）
        /// </summary>
        public static void CleanupExpiredCooldowns()
        {
            GetComponent()?.TriggerCleanup();
        }
    }
}

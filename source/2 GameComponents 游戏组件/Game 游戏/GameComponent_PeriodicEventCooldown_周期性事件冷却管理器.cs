using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 周期性事件冷却管理器
    ///
    /// 性能优化（v2 — 存储绝对到期Tick）：
    /// 原实现每 Tick 遍历字典递减冷却值（O(n)每帧），严重浪费。
    /// 现在改为存储到期 Tick（GenTicks.TicksGame + cooldownTicks），
    /// 查询时只需比较 currentTick >= expirationTick（O(1)），无需轮询。
    /// 过期条目清理挂到 UnifiedTickScheduler 的 60000t（1天）桶中。
    /// </summary>
    public class GameComponent_PeriodicEventCooldown : GameComponent
    {
        /// <summary>
        /// 事件冷却到期Tick字典
        /// Key = 事件标识名, Value = 冷却到期的全局Tick数
        /// </summary>
        private Dictionary<string, int> incidentCooldownDict = [];

        /// <summary>
        /// 任务冷却到期Tick字典
        /// </summary>
        private Dictionary<string, int> questCooldownDict = [];

        public GameComponent_PeriodicEventCooldown(Game game) { }

        #region 查询接口

        /// <summary>
        /// 检查事件是否已过冷却期
        /// O(1) 查询：比较当前Tick与到期Tick
        /// </summary>
        public bool CanTriggerIncident(string incidentDefName)
        {
            if (incidentCooldownDict.TryGetValue(incidentDefName, out int expirationTick))
            {
                return GenTicks.TicksGame >= expirationTick;
            }
            return true; // 无记录 = 可以触发
        }

        /// <summary>
        /// 设置事件冷却
        /// 存储绝对到期Tick而非剩余Tick，消除每帧递减需求
        /// </summary>
        public void SetIncidentCooldown(string incidentDefName, int cooldownTicks)
        {
            incidentCooldownDict[incidentDefName] = GenTicks.TicksGame + cooldownTicks;
        }

        /// <summary>
        /// 检查任务是否已过冷却期
        /// </summary>
        public bool CanTriggerQuest(string questType)
        {
            if (questCooldownDict.TryGetValue(questType, out int expirationTick))
            {
                return GenTicks.TicksGame >= expirationTick;
            }
            return true;
        }

        /// <summary>
        /// 设置任务冷却
        /// </summary>
        public void SetQuestCooldown(string questType, int cooldownTicks)
        {
            questCooldownDict[questType] = GenTicks.TicksGame + cooldownTicks;
        }

        #endregion

        #region 清理过期条目

        /// <summary>
        /// 清理已过期的冷却记录
        /// 由 UnifiedTickScheduler 每60000t（1游戏天）调用一次
        /// 比原来的每Tick清理开销降低了 60000 倍
        /// </summary>
        public static void CleanupExpiredEntries()
        {
            var component = Current.Game?.GetComponent<GameComponent_PeriodicEventCooldown>();
            component?.CleanupExpiredEntriesInternal();
        }

        private void CleanupExpiredEntriesInternal()
        {
            int currentTick = GenTicks.TicksGame;
            CleanupDict(incidentCooldownDict, currentTick);
            CleanupDict(questCooldownDict, currentTick);
        }

        private static void CleanupDict(Dictionary<string, int> dict, int currentTick)
        {
            if (dict.Count == 0) return;

            // 收集已过期的键（过期超过1游戏天，留一点缓冲防止边界情况）
            int expireThreshold = currentTick - 60000;
            var expiredKeys = new List<string>();

            foreach (var kv in dict)
            {
                if (kv.Value < expireThreshold)
                {
                    expiredKeys.Add(kv.Key);
                }
            }

            foreach (var key in expiredKeys)
            {
                dict.Remove(key);
            }
        }

        #endregion

        #region 序列化

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref incidentCooldownDict, "incidentCooldownDict", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref questCooldownDict, "questCooldownDict", LookMode.Value, LookMode.Value);

            incidentCooldownDict ??= [];
            questCooldownDict ??= [];
        }

        #endregion
    }

    /// <summary>
    /// 周期性事件冷却工具类（静态便捷方法）
    /// </summary>
    internal static class PeriodicEventCooldownUtility
    {
        private static GameComponent_PeriodicEventCooldown GetComponent()
        {
            return Current.Game?.GetComponent<GameComponent_PeriodicEventCooldown>();
        }

        /// <summary>
        /// 检查事件冷却是否已结束
        /// </summary>
        public static bool CanTriggerIncident(string incidentDefName)
        {
            var component = GetComponent();
            if (component == null) return true;
            return component.CanTriggerIncident(incidentDefName);
        }

        /// <summary>
        /// 设置事件冷却（默认600000t = 10游戏天）
        /// </summary>
        public static void SetIncidentCooldown(string incidentDefName, int cooldownTicks = 600000)
        {
            GetComponent()?.SetIncidentCooldown(incidentDefName, cooldownTicks);
        }

        /// <summary>
        /// 检查任务冷却是否已结束
        /// </summary>
        public static bool CanTriggerQuest(string questType = "Random")
        {
            var component = GetComponent();
            if (component == null) return true;
            return component.CanTriggerQuest(questType);
        }

        /// <summary>
        /// 设置任务冷却（默认600000t = 10游戏天）
        /// </summary>
        public static void SetQuestCooldown(string questType = "Random", int cooldownTicks = 600000)
        {
            GetComponent()?.SetQuestCooldown(questType, cooldownTicks);
        }

        /// <summary>
        /// 清理过期冷却记录（由 UnifiedTickScheduler 调用）
        /// </summary>
        public static void CleanupExpiredEntries()
        {
            GameComponent_PeriodicEventCooldown.CleanupExpiredEntries();
        }
    }
}

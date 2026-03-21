using System.Collections.Generic;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 苦难点事件监听器注册中心
    /// 管理所有事件监听器的注册和调用
    /// </summary>
    public static class SufferingEventListenerRegistry
    {
        private static readonly Dictionary<string, ISufferingEventListener> listeners =
            new Dictionary<string, ISufferingEventListener>();

        private static bool initialized = false;

        /// <summary>
        /// 注册事件监听器
        /// </summary>
        /// <param name="listener">要注册的监听器</param>
        public static void RegisterListener(ISufferingEventListener listener)
        {
            if (listener == null)
            {
                return;
            }

            listeners[listener.EventId] = listener;
        }

        /// <summary>
        /// 注销事件监听器
        /// </summary>
        /// <param name="eventId">事件ID</param>
        public static void UnregisterListener(string eventId)
        {
            listeners.Remove(eventId);
        }

        /// <summary>
        /// 获取事件监听器
        /// </summary>
        /// <param name="eventId">事件ID</param>
        /// <returns>对应的事件监听器，如果不存在则返回null</returns>
        public static ISufferingEventListener GetListener(string eventId)
        {
            return listeners.TryGetValue(eventId, out var listener) ? listener : null;
        }

        /// <summary>
        /// 触发事件
        /// </summary>
        /// <param name="eventId">事件ID</param>
        /// <param name="context">事件上下文</param>
        /// <returns>实际苦难点值（0表示不触发）</returns>
        public static int TriggerEvent(string eventId, SufferingEventContext context)
        {
            EnsureInitialized();
            
            var listener = GetListener(eventId);
            return listener?.HandleEvent(context) ?? 0;
        }

        /// <summary>
        /// 确保监听器已初始化
        /// </summary>
        private static void EnsureInitialized()
        {
            if (!initialized && Current.Game?.storyteller?.def?.defName == "QING_Storyteller_QingMing")
            {
                Initialize();
            }
        }

        /// <summary>
        /// 初始化所有监听器
        /// </summary>
        public static void Initialize()
        {
            if (initialized)
            {
                return;
            }

            listeners.Clear();

            RegisterListener(new InjuryEventListener());
            RegisterListener(new DeathEventListener());
            RegisterListener(new IllnessEventListener());
            RegisterListener(new AnimalDeathEventListener());
            RegisterListener(new AnimalSickEventListener());
            RegisterListener(new FamilyLossEventListener());
            RegisterListener(new RaidEventListener());
            RegisterListener(new MechClusterEventListener());
            RegisterListener(new AirstrikeEventListener());
            RegisterListener(new ThreatLevelIncreaseEventListener());
            RegisterListener(new RewardRefusedEventListener());
            RegisterListener(new RiskyGambleEventListener());

            initialized = true;
        }

        /// <summary>
        /// 获取所有已注册的监听器
        /// </summary>
        /// <returns>监听器字典</returns>
        public static Dictionary<string, ISufferingEventListener> GetAllListeners()
        {
            return new Dictionary<string, ISufferingEventListener>(listeners);
        }

        /// <summary>
        /// 检查是否支持指定的事件
        /// </summary>
        /// <param name="eventId">事件ID</param>
        /// <returns>是否支持</returns>
        public static bool IsEventSupported(string eventId)
        {
            return listeners.ContainsKey(eventId);
        }

        /// <summary>
        /// 获取所有支持的事件ID
        /// </summary>
        /// <returns>事件ID列表</returns>
        public static IEnumerable<string> GetSupportedEventIds()
        {
            return listeners.Keys;
        }
    }
}

using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.EventBus
{
    /// <summary>
    /// 事件管理中心 - 统一管理所有游戏事件
    /// </summary>
    public class Qing_EventManager : GameComponent
    {
        // 事件处理器映射
        public Dictionary<Type, List<IEventHandler>> eventHandlers = [];
        
        // 事件批处理器
        private readonly Qing_EventBatchProcessor batchProcessor = new();
        
        // 事件缓存管理器
        private readonly Qing_EventCacheManager cacheManager = new();
        
        // 单例实例
        public static Qing_EventManager Instance { get; private set; }
        
        /// <summary>
        /// 构造函数（带游戏实例参数）
        /// </summary>
        /// <param name="game">游戏实例</param>
        public Qing_EventManager(Game game)
        {
            if (game == null)
            {
                LogUtil.Warning("[Qing_EventManager] game 参数为 null");
                return;
            }
            Instance = this;
        }
        
        /// <summary>
        /// 注册事件处理器
        /// </summary>
        /// <typeparam name="T">事件类型</typeparam>
        /// <param name="handler">事件处理器</param>
        public void RegisterHandler<T>(IEventHandler handler) where T : IGameEvent
        {
            Type eventType = typeof(T);
            if (!eventHandlers.ContainsKey(eventType))
            {
                eventHandlers[eventType] = [];
            }
            eventHandlers[eventType].Add(handler);
        }
        
        /// <summary>
        /// 触发事件
        /// </summary>
        /// <typeparam name="T">事件类型</typeparam>
        /// <param name="gameEvent">事件实例</param>
        public void TriggerEvent<T>(T gameEvent) where T : IGameEvent
        {
            using var sample = PerfMonitor.Measure(PerfModule.Events);
            // 在去重和排队之前失效：暂停时增删灵压也必须立即反映到下一次思想查询。
            InvalidateIndexes(gameEvent);
            EventKey eventKey = gameEvent.GetDeduplicationKey();
            if (!cacheManager.ShouldProcessEvent(eventKey))
            {
                PerfMonitor.Add(PerfCounter.EventSkipped);
                return;
            }

            batchProcessor.AddEvent(gameEvent);
        }
        
        /// <summary>
        /// 统一 Tick 调度器入口 —— 批处理（由 GameComponent_UnifiedTickScheduler 的 30t 频段驱动）。
        ///
        /// 【改动理由】本类原本重写 GameComponentTick()，每 tick 都调用一次 ProcessBatch()，
        /// 而 ProcessBatch 内部自带 `batchInterval = 30` 的门控（差值不足 30 就直接 return）。
        /// 也就是说 29/30 次的调用是完全白跑的。
        /// 注册到 30t 频段后，「每 tick 调用 + 内部 30t 门控」与「每 30t 精确调用」语义完全等价，
        /// 但省掉了 tick 路径上的空调用。
        ///
        /// 注意：原方法里还混着 IsTickInterval(250) 的缓存清理，那是按全局 tick 取模判断的，
        /// 如果一起挪到 30t 频段，250t 会被拉长为 lcm(30,250)=750t 才命中一次，
        /// 所以这里拆成两个独立入口，各自保持原本的精确频率。
        /// </summary>
        public static void DoTick()
        {
            if (Current.Game == null) return;
            Current.Game.GetComponent<Qing_EventManager>()?.DoTickInternal();
        }

        /// <summary>
        /// 实际批处理逻辑（每 30t 调用一次）
        /// </summary>
        private void DoTickInternal()
        {
            batchProcessor.ProcessBatch();
        }

        /// <summary>
        /// 统一 Tick 调度器入口 —— 缓存清理（由 250t 频段驱动，约 4 秒一次）。
        ///
        /// 历史背景：CleanupCache() 曾是每帧执行、内部用 LINQ 全量扫描，是严重热点，
        /// 之前已被降频到 250t，这次随 GameComponentTick 一起收编进统一调度器。
        /// </summary>
        public static void DoCleanupCache()
        {
            if (Current.Game == null) return;
            Current.Game.GetComponent<Qing_EventManager>()?.DoCleanupCacheInternal();
        }

        /// <summary>
        /// 实际缓存清理逻辑（每 250t 调用一次）
        /// cacheManager 是 private readonly 字段，所以只能通过类内实例方法访问
        /// </summary>
        private void DoCleanupCacheInternal()
        {
            cacheManager.CleanupCache();
        }
        
        /// <summary>
        /// 触发事件（立即处理，不经过批处理）
        /// </summary>
        /// <typeparam name="T">事件类型</typeparam>
        /// <param name="gameEvent">事件实例</param>
        public void TriggerEventImmediately<T>(T gameEvent) where T : IGameEvent
        {
            using var sample = PerfMonitor.Measure(PerfModule.Events);
            InvalidateIndexes(gameEvent);
            Type eventType = typeof(T);
            if (eventHandlers.TryGetValue(eventType, out var handlers))
            {
                foreach (var handler in handlers)
                {
                    try
                    {
                        handler.HandleEvent(gameEvent);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"事件处理异常: {ex}");
                    }
                }
            }
            PerfMonitor.Add(PerfCounter.EventHandled);
        }

        // 两种派发入口共享；离图、死亡另有候选实时校验，不依赖事件能否取得旧地图。
        private static void InvalidateIndexes(IGameEvent gameEvent)
        {
            switch (gameEvent)
            {
                case TraitAddedEvent added:
                    MapTraitCache.Invalidate(added.Pawn?.Map);
                    PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(added.Pawn);
                    if (added.Trait?.def?.defName == ThoughtWorker_Reiatsu.TraitName)
                        ThoughtWorker_Reiatsu.Invalidate(added.Pawn?.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(added.Pawn);
                    break;
                case TraitRemovedEvent removed:
                    MapTraitCache.Invalidate(removed.Pawn?.Map);
                    PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches.InvalidateMoodTraits(removed.Pawn);
                    if (removed.Trait?.def?.defName == ThoughtWorker_Reiatsu.TraitName)
                        ThoughtWorker_Reiatsu.Invalidate(removed.Pawn?.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(removed.Pawn);
                    break;
                case PawnSpawnedEvent spawned:
                    ThoughtWorker_Reiatsu.Invalidate(spawned.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(spawned.Pawn);
                    break;
                case PawnKilledEvent:
                    MapTraitCache.RosterChanged();
                    break;
                case PawnResurrectedEvent revived:
                    MapTraitCache.RosterChanged();
                    ThoughtWorker_Reiatsu.Invalidate(revived.Pawn?.Map);
                    GameComponent_HediffExtension.MarkAbilityDirty(revived.Pawn);
                    break;
            }
        }

        /// <summary>
        /// 使指定事件键的缓存失效（公开代理方法）
        /// 用于特性移除时清除对应的添加事件缓存，确保重新添加时不会被去重机制拦截
        /// </summary>
        /// <param name="eventKey">需要失效的事件键</param>
        public void InvalidateEventCache(EventKey eventKey)
        {
            cacheManager.InvalidateEventCache(eventKey);
        }
        
        /// <summary>
        /// 游戏启动时初始化
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            Instance = this;

            if (Instance != null)
            {
                Instance.RegisterHandler<TraitAddedEvent>(new TraitAddedEventHandler());
                Instance.RegisterHandler<TraitRemovedEvent>(new TraitRemovedEventHandler());
                Instance.RegisterHandler<PawnKilledEvent>(new PawnKilledEventHandler());
                Instance.RegisterHandler<PawnResurrectedEvent>(new PawnResurrectedEventHandler());
                Instance.RegisterHandler<PawnSpawnedEvent>(new PawnSpawnedEventHandler());
                // 波次四新增：计数器事件 —— 进食/击杀/建造/交易等 16 类事件计数统一在此处理
                Instance.RegisterHandler<PawnCounterEvent>(new PawnCounterEventHandler());
            }
        }
        
        /// <summary>
        /// 新游戏开始时初始化
        /// </summary>
        public override void StartedNewGame()
        {
            base.StartedNewGame();
            Instance = this;
        }
        
        /// <summary>
        /// 游戏加载时初始化
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            Instance = this;
        }
        
        /// <summary>
        /// 保存数据
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            
            // 保存批处理器和缓存管理器的数据
            batchProcessor.ExposeData();
            cacheManager.ExposeData();
        }
    }
    
    /// <summary>
    /// 事件去重键（值类型，避免热路径字符串插值分配）
    /// 由「事件种类 + 两个标识串」构成，字符串按 Ordinal 比较；
    /// 键字符串直接引用 Pawn.ThingID / TraitDef.defName 等既有字符串，不再拼接新串。
    /// </summary>
    public readonly struct EventKey : IEquatable<EventKey>
    {
        public const byte KindTraitAdded = 1;
        public const byte KindTraitRemoved = 2;
        public const byte KindPawnKilled = 3;
        public const byte KindPawnResurrected = 4;
        public const byte KindPawnSpawned = 5;
        public const byte KindPawnCounter = 6;

        public readonly byte Kind;
        public readonly string A;
        public readonly string B;

        public EventKey(byte kind, string a, string b = null)
        {
            Kind = kind;
            A = a;
            B = b;
        }

        public bool Equals(EventKey other)
        {
            return Kind == other.Kind
                && string.Equals(A, other.A, StringComparison.Ordinal)
                && string.Equals(B, other.B, StringComparison.Ordinal);
        }

        public override bool Equals(object obj) => obj is EventKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Kind;
                hash = hash * 397 ^ (A != null ? A.GetHashCode() : 0);
                hash = hash * 397 ^ (B != null ? B.GetHashCode() : 0);
                return hash;
            }
        }

        public override string ToString() => $"{Kind}:{A}:{B}";
    }

    /// <summary>
    /// 游戏事件接口
    /// </summary>
    public interface IGameEvent
    {
        /// <summary>
        /// 获取事件的确定性去重键
        /// 用于防止同一事件在短时间内被重复处理
        /// </summary>
        EventKey GetDeduplicationKey();
    }
    
    /// <summary>
    /// 事件处理器接口
    /// </summary>
    public interface IEventHandler
    {
        void HandleEvent(IGameEvent gameEvent);
    }
    
    /// <summary>
    /// 事件批处理器
    /// </summary>
    public class Qing_EventBatchProcessor
    {
        // 待处理事件队列
        private readonly Queue<IGameEvent> eventQueue = new();
        
        // 批处理间隔（刻）
        private readonly int batchInterval = 30;
        
        // 上次批处理时间
        private int lastBatchTick = 0;
        
        /// <summary>
        /// 添加事件到批处理队列
        /// </summary>
        /// <param name="gameEvent">事件实例</param>
        public void AddEvent(IGameEvent gameEvent)
        {
            eventQueue.Enqueue(gameEvent);
            PerfMonitor.Add(PerfCounter.EventQueued);
        }
        
        /// <summary>
        /// 处理批处理队列
        /// </summary>
        public void ProcessBatch()
        {
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastBatchTick < batchInterval)
            {
                return;
            }
            
            lastBatchTick = currentTick;
            
            // 处理队列中的事件。
            // 显式把整批事件包进同一个健康状态刷新作用域：同一批里多条特性增删事件
            // （例如编辑器批量改特性、同一刻多个殖民者获得特性）只会在批末触发一次全量检查，
            // 避免每条事件都遍历一次全部 RuntimeInstances。
            using (GameComponent_HediffExtension.BeginFullCheckBatch())
            {
                while (eventQueue.Count > 0)
                {
                    var gameEvent = eventQueue.Dequeue();
                    PerfMonitor.Add(PerfCounter.EventHandled);
                    Type eventType = gameEvent.GetType();

                    if (Qing_EventManager.Instance != null &&
                        Qing_EventManager.Instance.eventHandlers.TryGetValue(eventType, out var handlers))
                    {
                        foreach (var handler in handlers)
                        {
                            try
                            {
                                handler.HandleEvent(gameEvent);
                            }
                            catch (Exception ex)
                            {
                                LogUtil.Error($"事件处理异常: {ex}");
                            }
                        }
                    }
                }
            }
        }
        
        /// <summary>
        /// 保存数据
        /// </summary>
        public void ExposeData()
        {
            // 事件队列不需要保存，因为事件是瞬时的
            Scribe_Values.Look(ref lastBatchTick, "lastBatchTick", 0);
        }
    }
    
    /// <summary>
    /// 事件缓存管理器
    /// 
    /// 去重语义：同一去重键在滚动 600 刻窗口内只放行一次（窗口按游戏刻算，不进存档）。
    /// 清理方式：写入时登记过期队列，每 250 刻从队头增量弹出（摊销 O(1)）；
    /// 既不全表扫描，也不限制单次删除条数 —— 旧实现的「单次最多删 8 条」会让过期项长期积压。
    /// </summary>
    public class Qing_EventCacheManager
    {
        // 事件缓存字典：去重键 → 上次处理时的游戏刻
        private readonly Dictionary<EventKey, int> eventCache = [];

        // 过期顺序队列：按“写入游戏刻”单调递增记录每一个缓存项。
        //
        // 【为什么需要它】去重窗口是滚动 600 刻，而清理是每 250 刻跑一次。
        // 只要队列头部那一条还没过期，后面所有条目一定也没过期（TicksGame 单调递增），
        // 所以清理只需要从队头开始弹出，摊销 O(1)，不必每次全表扫描。
        //
        // 【懒删除】同一个键在窗口过期后再次写入时，队列里会留下它的旧条目；
        // 弹出时用 (key, tick) 与字典里的当前值做一次比对，对不上就只丢队列项、不动字典。
        private readonly Queue<CacheEntry> _expiryQueue = new();

        // 缓存过期时间（刻）
        private readonly int cacheExpiry = 600;

        // 缓存条数监控阈值：**只用于告警，不再触发热路径清理**
        //
        // 历史实现是「条数 ≥ 128 时每条新事件都跑一次全表清理」，两个毛病：
        // ① 大型战斗里 600 刻内可能产生几百个不同去重键（近战键是「攻击者_目标」的组合），
        //    此时每来一条新事件就全表扫一遍，是 O(n²) 抖动；
        // ② 那次清理只删过期项、且每次最多删 8 条，战斗刚开始没有过期项，等于白扫。
        // 现在改为：清理完全由 250 刻的增量清理负责，阈值退化成日志探针。
        // 不淘汰「未过期」条目是刻意的——淘汰会让去重窗口缩短，导致同一次攻击被重复计数。
        private const int MaxCacheSize = 128;

        // 队列惰性残留的兜底上限倍数：队列长度超过「字典条数 × 该倍数 + 64」时重建一次队列
        private const int QueueRebuildFactor = 2;

        // 水位告警的「已布防」标志：越过阈值只报一条日志，回落到一半以下才重新布防，
        // 避免战斗密集期每 600 刻刷一次警告把 Player.log 泡软。
        private bool _limitWarned;

        /// <summary>
        /// 过期队列条目：写入时的键与游戏刻，用于判断队列项是否仍然有效。
        /// 用 readonly struct 是为了让 Queue 内部只搬值、不产生堆分配。
        /// </summary>
        private readonly struct CacheEntry(EventKey key, int tick)
        {
            public readonly EventKey Key = key;
            public readonly int Tick = tick;
        }
        
        /// <summary>
        /// 检查事件是否应该处理
        ///
        /// 同一特性的反向操作立即结束前一次去重窗口，保留同批次内的增删顺序。
        /// 变化只在清理方式——写入时顺手记进过期队列，清理改由 CleanupCache 增量完成；
        /// 条数超阈值时**不再**当场全表清理（那会在大型战斗里退化成 O(n²)），只留一条节流告警。
        /// </summary>
        /// <param name="eventKey">事件键</param>
        /// <returns>是否应该处理</returns>
        public bool ShouldProcessEvent(EventKey eventKey)
        {
            int currentTick = Find.TickManager.TicksGame;

            // 必须在入队前处理。批次执行时再清除会误删后续操作的去重记录。
            if (eventKey.Kind == EventKey.KindTraitAdded)
                eventCache.Remove(new EventKey(EventKey.KindTraitRemoved, eventKey.A, eventKey.B));
            else if (eventKey.Kind == EventKey.KindTraitRemoved)
                eventCache.Remove(new EventKey(EventKey.KindTraitAdded, eventKey.A, eventKey.B));
            if (eventCache.TryGetValue(eventKey, out int lastProcessTick))
            {
                if (currentTick - lastProcessTick < cacheExpiry)
                {
                    return false;
                }
            }

            // 更新缓存，并记下写入顺序供增量清理使用
            eventCache[eventKey] = currentTick;
            _expiryQueue.Enqueue(new CacheEntry(eventKey, currentTick));

            // 条数监控：越过阈值只报第一条，回落到一半以下才重新布防。
            // 战斗里 600 刻内出现几百个不同去重键是正常水位（近战键是「攻击者_目标」组合），
            // 不需要处理，真正的清理由 250 刻的 CleanupCache 全权负责。
            if (eventCache.Count >= MaxCacheSize)
            {
                if (!_limitWarned)
                {
                    _limitWarned = true;
                    LogUtil.Warning($"事件去重缓存越过 {MaxCacheSize} 条水位（当前 {eventCache.Count}），" +
                                    "属战斗密集期的正常现象，将由 250 刻增量清理回收。");
                }
            }

            return true;
        }
        
        /// <summary>
        /// 清理过期缓存（每 250 刻由统一调度器驱动）
        ///
        /// 与旧实现的两点差别：
        /// ① 旧实现每次都全表扫描，且单次最多只删 8 条 —— 清理速率被硬编码上限卡住，
        ///    战斗后攒下几百条过期项时要跑几十轮才清得干净；
        /// ② 新实现只从过期队列头部弹，队首没过期就立刻收敛，摊销 O(1)、一次清光。
        /// 去重语义完全没变：窗口仍是滚动的 600 刻。
        /// </summary>
        public void CleanupCache()
        {
            if (eventCache.Count == 0 && _expiryQueue.Count == 0) return;

            int currentTick = Find.TickManager.TicksGame;

            EvictExpired(currentTick);

            // 兜底：键被 InvalidateEventCache 反复失效、或过期后又被重新写入时，
            // 队列里会留下对不上号的历史条目（懒删除）。正常量级很小，
            // 一旦超过「字典条数 × 2 + 64」就重建一次队列，把残留彻底回收。
            if (_expiryQueue.Count > eventCache.Count * QueueRebuildFactor + 64)
            {
                RebuildQueue();
            }

            // 水位回落后解除告警布防，下次再冲高时会重新报一条
            if (_limitWarned && eventCache.Count < MaxCacheSize / 2)
            {
                _limitWarned = false;
            }
        }

        /// <summary>
        /// 从过期队列头部弹出所有已过期条目，并同步删掉字典里对应的键。
        ///
        /// 队列按写入刻单调递增排列（TicksGame 只增不减），
        /// 所以「队首还没过期」就等于「后面全都没过期」，可以立即停止。
        /// </summary>
        private void EvictExpired(int currentTick)
        {
            while (_expiryQueue.Count > 0)
            {
                CacheEntry entry = _expiryQueue.Peek();
                if (currentTick - entry.Tick < cacheExpiry)
                {
                    break;
                }

                _expiryQueue.Dequeue();

                // 懒删除校验：只有字典里记的还是这条写入才删得对。
                // 若该键在过期后被重新写入，字典里已是新刻，这里必须放过它。
                if (eventCache.TryGetValue(entry.Key, out int recordedTick) && recordedTick == entry.Tick)
                {
                    eventCache.Remove(entry.Key);
                }
            }
        }

        /// <summary>
        /// 重建过期队列：只保留「字典里仍然对得上号」的条目，按刻重新排序后装回。
        /// 只在队列异常膨胀时调用（罕见路径），允许这点分配。
        /// </summary>
        private void RebuildQueue()
        {
            List<CacheEntry> alive = [];
            while (_expiryQueue.Count > 0)
            {
                CacheEntry entry = _expiryQueue.Dequeue();
                if (eventCache.TryGetValue(entry.Key, out int recordedTick) && recordedTick == entry.Tick)
                {
                    alive.Add(entry);
                }
            }

            alive.Sort(static (a, b) => a.Tick.CompareTo(b.Tick));

            for (int i = 0; i < alive.Count; i++)
            {
                _expiryQueue.Enqueue(alive[i]);
            }
        }

        /// <summary>
        /// 使指定事件键的缓存失效（立即清除）
        /// 用于特性移除时清除对应的添加事件缓存，确保重新添加时不会被去重机制拦截
        ///
        /// 使用场景：
        /// - 特性被移除后短时间内再次添加，TraitAddedEvent 的去重键相同会被当作重复事件丢弃
        /// - 在 TraitRemovedEventHandler 中调用，主动清除对应 Pawn+TraitDef 的 TraitAdded 缓存
        /// </summary>
        /// <remarks>
        /// 只动字典、不动过期队列：队列里对应条目会在清理时因「刻对不上」被自动丢弃（懒删除），
        /// 所以这里不需要额外维护顺序；最坏情况只是队列比字典略长，由 CleanupCache 的兜底重建回收。
        /// </remarks>
        /// <param name="eventKey">需要失效的事件键</param>
        public void InvalidateEventCache(EventKey eventKey)
        {
            // Dictionary.Remove 不存在时返回 false，不必先 ContainsKey 再删（旧写法是两次查表）
            eventCache.Remove(eventKey);
        }
        
        /// <summary>
        /// 保存数据
        /// </summary>
        public void ExposeData()
        {
            // 缓存不需要保存，因为它是临时的
        }
    }
    
    #region 事件定义
    
    /// <summary>
    /// 特性添加事件
    /// </summary>
    public class TraitAddedEvent(Pawn pawn, global::RimWorld.Trait trait) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public global::RimWorld.Trait Trait { get; } = trait;

        public EventKey GetDeduplicationKey() => new(EventKey.KindTraitAdded, Pawn?.ThingID, Trait?.def?.defName);
    }

    /// <summary>
    /// 特性移除事件
    /// </summary>
    public class TraitRemovedEvent(Pawn pawn, RimWorld.Trait trait) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public global::RimWorld.Trait Trait { get; } = trait;

        public EventKey GetDeduplicationKey() => new(EventKey.KindTraitRemoved, Pawn?.ThingID, Trait?.def?.defName);
    }

    /// <summary>
    /// 殖民者死亡事件
    /// </summary>
    public class PawnKilledEvent(Pawn pawn, DamageInfo? damageInfo, Pawn killer) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public DamageInfo? DamageInfo { get; } = damageInfo;
        public Pawn Killer { get; } = killer;

        public EventKey GetDeduplicationKey() => new(EventKey.KindPawnKilled, Pawn?.ThingID);
    }

    /// <summary>
    /// 殖民者复活事件
    /// </summary>
    public class PawnResurrectedEvent(Pawn pawn) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;

        public EventKey GetDeduplicationKey() => new(EventKey.KindPawnResurrected, Pawn?.ThingID);
    }

    /// <summary>
    /// 殖民者生成事件
    /// </summary>
    public class PawnSpawnedEvent(Pawn pawn, Map map, bool respawningAfterLoad) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public Map Map { get; } = map;
        public bool RespawningAfterLoad { get; } = respawningAfterLoad;

        public EventKey GetDeduplicationKey() => new(EventKey.KindPawnSpawned, Pawn?.ThingID);
    }

    #endregion

    #region 事件处理器

    /// <summary>
    /// 特性添加事件处理器
    /// </summary>
    public class TraitAddedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is TraitAddedEvent e)
            {
                // 处理特性添加逻辑
                TraitAbilityUtility.OnTraitAdded(e.Pawn, e.Trait);
                TraitHediffUtility.OnTraitAdded(e.Pawn, e.Trait);
                Qing_MessagePatcher.OnTraitAdded(e.Pawn, e.Trait);
                TraitWorkerDispatch.OnTraitAdded(e.Pawn, e.Trait);
                // 新获得「嗜读者」时立即登记，不必等 600t 兜底扫描。
                GameComponent_SDZ_Habit.NotifyPawn(e.Pawn);
            }
        }
    }
    
    /// <summary>
    /// 特性移除事件处理器
    /// </summary>
    public class TraitRemovedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is TraitRemovedEvent e)
            {
                // 处理特性移除逻辑
                TraitAbilityUtility.OnTraitRemoved(e.Pawn, e.Trait);
                TraitHediffUtility.OnTraitRemoved(e.Pawn, e.Trait);
                TraitWorkerDispatch.OnTraitRemoved(e.Pawn, e.Trait);
            }
        }
    }
    
    /// <summary>
    /// 殖民者死亡事件处理器
    /// </summary>
    public class PawnKilledEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is PawnKilledEvent e)
            {
                // 处理击杀者获得健康状态的逻辑
                if (e.Killer != null && e.Killer != e.Pawn)
                {
                    GameComponent_HediffExtension.NotifyKill(e.Killer, e.Pawn);
                }
                
                // 处理被击杀者的死亡清理逻辑
                Qing_TraitManager.OnPawnDeath(e.Pawn);
            }
        }
    }
    
    /// <summary>
    /// 殖民者复活事件处理器
    /// </summary>
    public class PawnResurrectedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is PawnResurrectedEvent e)
            {
                // 处理复活逻辑
                Qing_TraitManager.OnPawnResurrected(e.Pawn);
            }
        }
    }
    
    /// <summary>
    /// 殖民者生成事件处理器
    /// </summary>
    public class PawnSpawnedEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is PawnSpawnedEvent e)
            {
                // 只处理非重生的情况（第一次出现）
                if (!e.RespawningAfterLoad && e.Pawn.Faction == Faction.OfPlayer)
                {
                    Qing_MessagePatcher.CheckTraitMessages(e.Pawn);
                }
                
                // 关键修复：只在游戏进入 Playing 状态后才处理健康状态
                if (e.Pawn == null || e.Pawn.Dead || e.Pawn.Destroyed)
                {
                    return;
                }
                
                // 只在游戏进入 Playing 状态后处理
                if (Current.ProgramState != ProgramState.Playing)
                {
                    return;
                }
                
                // 确保角色有基本的初始化（health、story等）
                if (e.Pawn.health == null || e.Pawn.story == null)
                {
                    return;
                }
                
                // 注册Pawn到健康状态管理器（PawnSpawnedEvent无Trait信息，使用全量注册）
                GameComponent_HediffExtension.RegisterPawn(e.Pawn);
                
                // 触发即时检查，确保健康状态立即应用
                var manager = GameComponent_HediffExtension.GetManager();
                if (manager != null && manager.RuntimeInstances != null)
                {
                    if (GameComponent_HediffExtension.TryGetInstancesForPawn(e.Pawn, out var instances))
                    {
                        foreach (var instance in instances)
                        {
                            instance?.Tick(true);
                        }
                    }
                }
                
                // 清理孤儿技能
                TraitAbilityUtility.CleanupOrphanedAbilities(e.Pawn);
                // 新殖民者加入或返回地图时立即检查是否需要登记阅读记录。
                GameComponent_SDZ_Habit.NotifyPawn(e.Pawn);
            }
        }
    }

    #endregion
}

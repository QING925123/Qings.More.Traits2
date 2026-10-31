using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.PatchSystem.EventSystem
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
            string eventKey = gameEvent.GetDeduplicationKey();
            if (!cacheManager.ShouldProcessEvent(eventKey))
                return;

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
                        LogUtil.Error($"[QING_Traits] 事件处理异常: {ex.Message}");
                    }
                }
            }
        }

        /// <summary>
        /// 使指定事件键的缓存失效（公开代理方法）
        /// 用于特性移除时清除对应的添加事件缓存，确保重新添加时不会被去重机制拦截
        /// </summary>
        /// <param name="eventKey">需要失效的事件键</param>
        public void InvalidateEventCache(string eventKey)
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
                Instance.RegisterHandler<MeleeAttackEvent>(new MeleeAttackEventHandler());
                Instance.RegisterHandler<RangedAttackEvent>(new RangedAttackEventHandler());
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
    /// 游戏事件接口
    /// </summary>
    public interface IGameEvent
    {
        /// <summary>
        /// 获取事件的确定性去重键
        /// 用于防止同一事件在短时间内被重复处理
        /// 格式：事件类型_PawnID_关键字段
        /// </summary>
        string GetDeduplicationKey();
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
            
            // 处理队列中的事件
            while (eventQueue.Count > 0)
            {
                var gameEvent = eventQueue.Dequeue();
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
                            LogUtil.Error($"[QING_Traits] 事件处理异常: {ex.Message}");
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
    /// 性能优化v2：
    /// - 添加容量保护机制，防止极端场景下缓存无限增长
    /// - 使用实例级复用数组替代 new List<>()，消除定期GC分配
    /// </summary>
    public class Qing_EventCacheManager
    {
        // 事件缓存字典
        private readonly Dictionary<string, int> eventCache = [];

        // 缓存过期时间（刻）
        private readonly int cacheExpiry = 600;

        // 缓存容量上限（超过此值时立即触发清理）
        // 防止大型战斗+多特性殖民者场景下 eventCache 膨胀到数百条目
        private const int MaxCacheSize = 128;

        // 清理缓冲区（实例级复用，避免每次 CleanupCache 都分配新 List<string> 对象）
        // 原问题：每250Tick分配一个小对象 → 长时间运行产生持续GC压力
        // 解决：预分配固定大小数组，整个生命周期只创建一次
        private readonly string[] _cleanupBuffer = new string[8];
        
        /// <summary>
        /// 检查事件是否应该处理
        /// 
        /// 性能优化v2：增加容量保护机制
        /// 当缓存条目超过 MaxCacheSize（128）时立即触发清理，
        /// 防止极端场景（大型战斗+多特性殖民者）导致缓存无限增长
        /// </summary>
        /// <param name="eventKey">事件键</param>
        /// <returns>是否应该处理</returns>
        public bool ShouldProcessEvent(string eventKey)
        {
            int currentTick = Find.TickManager.TicksGame;

            // 检查缓存
            if (eventCache.TryGetValue(eventKey, out int lastProcessTick))
            {
                if (currentTick - lastProcessTick < cacheExpiry)
                {
                    return false;
                }
            }

            // 更新缓存
            eventCache[eventKey] = currentTick;

            // 容量保护：当缓存条目超过阈值时立即触发强制清理
            // 触发条件：大型战斗（大量近战/远程攻击事件）+ 多特性殖民者
            if (eventCache.Count >= MaxCacheSize)
            {
                ForceCleanup(currentTick);
            }

            return true;
        }
        
        /// <summary>
        /// 清理过期缓存
        /// 
        /// 性能优化v2：使用实例级复用数组替代 new List<>()
        /// 原问题：每250Tick创建一个新 List<string> 对象 → 长时间运行产生持续GC压力
        /// 解决：使用预分配的 _cleanupBuffer 数组，整个生命周期只分配一次
        /// </summary>
        public void CleanupCache()
        {
            if (eventCache.Count == 0) return;

            int currentTick = Find.TickManager.TicksGame;

            // 使用实例级复用缓冲区（避免 GC 分配）
            int removeCount = 0;

            foreach (var kv in eventCache)
            {
                if (currentTick - kv.Value >= cacheExpiry && removeCount < _cleanupBuffer.Length)
                {
                    _cleanupBuffer[removeCount++] = kv.Key;
                }
            }

            // 批量移除过期的键
            for (int i = 0; i < removeCount; i++)
            {
                eventCache.Remove(_cleanupBuffer[i]);
            }
        }

        /// <summary>
        /// 强制清理过期缓存（内部使用）
        /// 
        /// 与 CleanupCache 的区别：
        /// - 此方法接受外部传入的 currentTick 参数，避免重复获取
        /// - 由 ShouldProcessEvent 在容量超限时调用
        /// 
        /// 使用场景：
        /// - eventCache 条目数超过 MaxCacheSize（128）时立即触发
        /// - 防止极端场景下缓存无限增长导致内存占用过高
        /// </summary>
        /// <param name="currentTick">当前游戏Tick（由调用方提供）</param>
        private void ForceCleanup(int currentTick)
        {
            int removeCount = 0;

            foreach (var kv in eventCache)
            {
                if (currentTick - kv.Value >= cacheExpiry && removeCount < _cleanupBuffer.Length)
                {
                    _cleanupBuffer[removeCount++] = kv.Key;
                }
            }

            for (int i = 0; i < removeCount; i++)
            {
                eventCache.Remove(_cleanupBuffer[i]);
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
        /// <param name="eventKey">需要失效的事件键</param>
        public void InvalidateEventCache(string eventKey)
        {
            if (eventKey != null && eventCache.ContainsKey(eventKey))
            {
                eventCache.Remove(eventKey);
            }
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

        public string GetDeduplicationKey() => $"TraitAdded_{Pawn?.ThingID ?? "null"}_{Trait?.def?.defName ?? "null"}";
    }

    /// <summary>
    /// 特性移除事件
    /// </summary>
    public class TraitRemovedEvent(Pawn pawn, RimWorld.Trait trait) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public global::RimWorld.Trait Trait { get; } = trait;

        public string GetDeduplicationKey() => $"TraitRemoved_{Pawn?.ThingID ?? "null"}_{Trait?.def?.defName ?? "null"}";
    }

    /// <summary>
    /// 殖民者死亡事件
    /// </summary>
    public class PawnKilledEvent(Pawn pawn, DamageInfo? damageInfo, Pawn killer) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public DamageInfo? DamageInfo { get; } = damageInfo;
        public Pawn Killer { get; } = killer;

        public string GetDeduplicationKey() => $"PawnKilled_{Pawn?.ThingID ?? "null"}";
    }

    /// <summary>
    /// 殖民者复活事件
    /// </summary>
    public class PawnResurrectedEvent(Pawn pawn) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;

        public string GetDeduplicationKey() => $"PawnResurrected_{Pawn?.ThingID ?? "null"}";
    }

    /// <summary>
    /// 近战攻击事件
    /// </summary>
    public class MeleeAttackEvent(Pawn instigator, Pawn target, DamageWorker.DamageResult damageResult) : IGameEvent
    {
        public Pawn Instigator { get; } = instigator;
        public Pawn Target { get; } = target;
        public DamageWorker.DamageResult DamageResult { get; } = damageResult;

        public string GetDeduplicationKey() => $"MeleeAttack_{Instigator?.ThingID ?? "null"}_{Target?.ThingID ?? "null"}";
    }

    /// <summary>
    /// 远程攻击事件
    /// </summary>
    public class RangedAttackEvent(Pawn instigator, Pawn target, DamageWorker.DamageResult damageResult) : IGameEvent
    {
        public Pawn Instigator { get; } = instigator;
        public Pawn Target { get; } = target;
        public DamageWorker.DamageResult DamageResult { get; } = damageResult;

        public string GetDeduplicationKey() => $"RangedAttack_{Instigator?.ThingID ?? "null"}_{Target?.ThingID ?? "null"}";
    }

    /// <summary>
    /// 殖民者生成事件
    /// </summary>
    public class PawnSpawnedEvent(Pawn pawn, Map map, bool respawningAfterLoad) : IGameEvent
    {
        public Pawn Pawn { get; } = pawn;
        public Map Map { get; } = map;
        public bool RespawningAfterLoad { get; } = respawningAfterLoad;

        public string GetDeduplicationKey() => $"PawnSpawned_{Pawn?.ThingID ?? "null"}";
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
                // 关键修复：清除对应 TraitAdded 事件的去重缓存
                // 问题根因：Qing_EventCacheManager 的去重机制会在600tick（10秒）内将相同键的事件视为重复
                // 当用户短时间内 移除→重新添加 同一特性时，TraitAddedEvent 的去重键完全相同
                // 导致第二次添加的事件被 ShouldProcessEvent 直接返回 false（当作重复事件丢弃）
                // 结果：健康状态、技能等都不会被赋予，必须存档载入后缓存清空才能恢复
                //
                // 修复方式：在移除特性时主动清除该 Pawn+TraitDef 组合的 TraitAdded 缓存记录
                string addedCacheKey = $"TraitAdded_{e.Pawn?.ThingID}_{e.Trait?.def?.defName}";
                Qing_EventManager.Instance?.InvalidateEventCache(addedCacheKey);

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
    /// 近战攻击事件处理器
    /// </summary>
    public class MeleeAttackEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is MeleeAttackEvent e)
            {
                // 处理近战攻击效果
                TryTriggerAttackEffect(e.Instigator, e.Target, true);
            }
        }
        
        /// <summary>
        /// 尝试触发攻击效果
        /// </summary>
        private void TryTriggerAttackEffect(Pawn instigator, Pawn target, bool isMeleeAttack)
        {
            if (instigator == null || target == null)
            {
                return;
            }
            
            // 检查攻击者是否有特性
            if (instigator.story?.traits == null)
            {
                return;
            }
            
            // 遍历所有特性
            foreach (global::RimWorld.Trait trait in instigator.story.traits.allTraits)
            {
                if (trait == null)
                {
                    continue;
                }
                
                // 获取特性的Def
                global::RimWorld.TraitDef traitDef = trait.def;
                if (traitDef == null)
                {
                    continue;
                }
                
                // 检查特性是否有CompProperties_TraitAttackEffect扩展
                CompProperties_TraitAttackEffect compProps = traitDef.GetModExtension<CompProperties_TraitAttackEffect>();
                if (compProps == null)
                {
                    continue;
                }
                
                // 创建临时组件实例来应用效果
                CompTraitAttackEffect tempComp = CompTraitAttackEffect.GetFor(compProps);
                
                // 尝试应用效果
                tempComp.TryApplyEffects(target, instigator, isMeleeAttack);
            }
        }
    }
    
    /// <summary>
    /// 远程攻击事件处理器
    /// </summary>
    public class RangedAttackEventHandler : IEventHandler
    {
        public void HandleEvent(IGameEvent gameEvent)
        {
            if (gameEvent is RangedAttackEvent e)
            {
                // 处理远程攻击效果
                TryTriggerAttackEffect(e.Instigator, e.Target, false);
            }
        }
        
        /// <summary>
        /// 尝试触发攻击效果
        /// </summary>
        private void TryTriggerAttackEffect(Pawn instigator, Pawn target, bool isMeleeAttack)
        {
            if (instigator == null || target == null)
            {
                return;
            }
            
            // 检查攻击者是否有特性
            if (instigator.story?.traits == null)
            {
                return;
            }
            
            // 遍历所有特性
            foreach (global::RimWorld.Trait trait in instigator.story.traits.allTraits)
            {
                if (trait == null)
                {
                    continue;
                }
                
                // 获取特性的Def
                global::RimWorld.TraitDef traitDef = trait.def;
                if (traitDef == null)
                {
                    continue;
                }
                
                // 检查特性是否有CompProperties_TraitAttackEffect扩展
                CompProperties_TraitAttackEffect compProps = traitDef.GetModExtension<CompProperties_TraitAttackEffect>();
                if (compProps == null)
                {
                    continue;
                }
                
                // 创建临时组件实例来应用效果
                CompTraitAttackEffect tempComp = CompTraitAttackEffect.GetFor(compProps);
                
                // 尝试应用效果
                tempComp.TryApplyEffects(target, instigator, isMeleeAttack);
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
            }
        }
    }

    #endregion
}
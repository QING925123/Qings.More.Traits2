using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 事件管理中心 - 统一管理所有游戏事件
    /// </summary>
    public class Qing_EventManager : GameComponent
    {
        // 事件处理器映射
        public Dictionary<Type, List<IEventHandler>> eventHandlers = new Dictionary<Type, List<IEventHandler>>();
        
        // 事件批处理器
        private Qing_EventBatchProcessor batchProcessor = new Qing_EventBatchProcessor();
        
        // 事件缓存管理器
        private Qing_EventCacheManager cacheManager = new Qing_EventCacheManager();
        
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
                Log.Warning("[Qing_EventManager] game 参数为 null");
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
                eventHandlers[eventType] = new List<IEventHandler>();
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
            // 检查缓存，避免重复处理
            string eventKey = $"{gameEvent.GetType().Name}_{gameEvent.GetHashCode()}";
            if (!cacheManager.ShouldProcessEvent(eventKey))
            {
                return;
            }
            
            // 添加到批处理队列
            batchProcessor.AddEvent(gameEvent);
        }
        
        /// <summary>
        /// 游戏更新
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();
            
            // 处理批处理队列
            batchProcessor.ProcessBatch();
            
            // 清理缓存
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
                        Log.Error($"[QING_Traits] 事件处理异常: {ex.Message}");
                    }
                }
            }
        }
        
        /// <summary>
        /// 游戏启动时初始化
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            Instance = this;
            
            // 注册所有事件处理器
            Qing_EventHandlerRegistrar.RegisterAllHandlers();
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
        private Queue<IGameEvent> eventQueue = new Queue<IGameEvent>();
        
        // 批处理间隔（刻）
        private int batchInterval = 100;
        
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
                            Log.Error($"[QING_Traits] 事件处理异常: {ex.Message}");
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
    /// </summary>
    public class Qing_EventCacheManager
    {
        // 事件缓存字典
        private Dictionary<string, int> eventCache = new Dictionary<string, int>();
        
        // 缓存过期时间（刻）
        private int cacheExpiry = 600;
        
        /// <summary>
        /// 检查事件是否应该处理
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
            return true;
        }
        
        /// <summary>
        /// 清理过期缓存
        /// </summary>
        public void CleanupCache()
        {
            int currentTick = Find.TickManager.TicksGame;
            var expiredKeys = eventCache.Where(kv => currentTick - kv.Value >= cacheExpiry).Select(kv => kv.Key).ToList();
            
            foreach (var key in expiredKeys)
            {
                eventCache.Remove(key);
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
    public class TraitAddedEvent : IGameEvent
    {
        public Pawn Pawn { get; }
        public Trait Trait { get; }
        
        public TraitAddedEvent(Pawn pawn, Trait trait)
        {
            Pawn = pawn;
            Trait = trait;
        }
    }
    
    /// <summary>
    /// 特性移除事件
    /// </summary>
    public class TraitRemovedEvent : IGameEvent
    {
        public Pawn Pawn { get; }
        public Trait Trait { get; }
        
        public TraitRemovedEvent(Pawn pawn, Trait trait)
        {
            Pawn = pawn;
            Trait = trait;
        }
    }
    
    /// <summary>
    /// 殖民者死亡事件
    /// </summary>
    public class PawnKilledEvent : IGameEvent
    {
        public Pawn Pawn { get; }
        public DamageInfo? DamageInfo { get; }
        public Pawn Killer { get; }
        
        public PawnKilledEvent(Pawn pawn, DamageInfo? damageInfo, Pawn killer)
        {
            Pawn = pawn;
            DamageInfo = damageInfo;
            Killer = killer;
        }
    }
    
    /// <summary>
    /// 殖民者复活事件
    /// </summary>
    public class PawnResurrectedEvent : IGameEvent
    {
        public Pawn Pawn { get; }
        
        public PawnResurrectedEvent(Pawn pawn)
        {
            Pawn = pawn;
        }
    }
    
    /// <summary>
    /// 近战攻击事件
    /// </summary>
    public class MeleeAttackEvent : IGameEvent
    {
        public Pawn Instigator { get; }
        public Pawn Target { get; }
        public DamageWorker.DamageResult DamageResult { get; }
        
        public MeleeAttackEvent(Pawn instigator, Pawn target, DamageWorker.DamageResult damageResult)
        {
            Instigator = instigator;
            Target = target;
            DamageResult = damageResult;
        }
    }
    
    /// <summary>
    /// 远程攻击事件
    /// </summary>
    public class RangedAttackEvent : IGameEvent
    {
        public Pawn Instigator { get; }
        public Pawn Target { get; }
        public DamageWorker.DamageResult DamageResult { get; }
        
        public RangedAttackEvent(Pawn instigator, Pawn target, DamageWorker.DamageResult damageResult)
        {
            Instigator = instigator;
            Target = target;
            DamageResult = damageResult;
        }
    }
    
    /// <summary>
    /// 殖民者生成事件
    /// </summary>
    public class PawnSpawnedEvent : IGameEvent
    {
        public Pawn Pawn { get; }
        public Map Map { get; }
        public bool RespawningAfterLoad { get; }
        
        public PawnSpawnedEvent(Pawn pawn, Map map, bool respawningAfterLoad)
        {
            Pawn = pawn;
            Map = map;
            RespawningAfterLoad = respawningAfterLoad;
        }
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
                Qing_TraitManager.OnPawnDeath(e.Pawn, e.DamageInfo);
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
            foreach (Trait trait in instigator.story.traits.allTraits)
            {
                if (trait == null)
                {
                    continue;
                }
                
                // 获取特性的Def
                TraitDef traitDef = trait.def;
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
                CompTraitAttackEffect tempComp = new(compProps);
                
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
            foreach (Trait trait in instigator.story.traits.allTraits)
            {
                if (trait == null)
                {
                    continue;
                }
                
                // 获取特性的Def
                TraitDef traitDef = trait.def;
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
                CompTraitAttackEffect tempComp = new(compProps);
                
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
                
                // 注册Pawn到健康状态管理器
                GameComponent_HediffExtension.RegisterPawn(e.Pawn);
                
                // 触发即时检查，确保健康状态立即应用
                var manager = GameComponent_HediffExtension.GetManager();
                if (manager != null && manager.RuntimeInstances != null)
                {
                    var instances = manager.RuntimeInstances.Where(ri => ri != null && ri.pawn == e.Pawn).ToList();
                    foreach (var instance in instances)
                    {
                        instance?.Tick(true);
                    }
                }
                
                // 清理孤儿技能
                TraitAbilityUtility.CleanupOrphanedAbilities(e.Pawn);
            }
        }
    }
    
    #endregion
    
    /// <summary>
    /// 事件处理器注册器
    /// </summary>
    public static class Qing_EventHandlerRegistrar
    {
        /// <summary>
        /// 注册所有事件处理器
        /// </summary>
        public static void RegisterAllHandlers()
        {
            // 注册事件处理器
            if (Qing_EventManager.Instance != null)
            {
                Qing_EventManager.Instance.RegisterHandler<TraitAddedEvent>(new TraitAddedEventHandler());
                Qing_EventManager.Instance.RegisterHandler<TraitRemovedEvent>(new TraitRemovedEventHandler());
                Qing_EventManager.Instance.RegisterHandler<PawnKilledEvent>(new PawnKilledEventHandler());
                Qing_EventManager.Instance.RegisterHandler<PawnResurrectedEvent>(new PawnResurrectedEventHandler());
                Qing_EventManager.Instance.RegisterHandler<MeleeAttackEvent>(new MeleeAttackEventHandler());
                Qing_EventManager.Instance.RegisterHandler<RangedAttackEvent>(new RangedAttackEventHandler());
                Qing_EventManager.Instance.RegisterHandler<PawnSpawnedEvent>(new PawnSpawnedEventHandler());
            }
        }
    }
}

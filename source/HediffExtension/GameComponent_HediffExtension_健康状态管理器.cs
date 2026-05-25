using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态扩展管理器（新框架）
    /// 完全独立于旧框架，通过 GameComponent 实现持续的条件检查
    /// </summary>
    public class GameComponent_HediffExtension : GameComponent
    {
        public GameComponent_HediffExtension()
        {
        }

        public GameComponent_HediffExtension(Game _)
        {
        }
        /// <summary>
        /// 全局单例访问
        /// </summary>
        public static GameComponent_HediffExtension Instance { get; private set; }

        /// <summary>
        /// 所有活跃的运行时实例
        /// </summary>
        private List<TraitHediffRuntimeInstance> runtimeInstances = [];

        /// <summary>
        /// 运行时实例快速索引：Pawn → 该Pawn的所有实例集合（V2.0优化版）
        /// 使用ConditionalWeakTable实现自动内存管理，当Pawn被GC时自动释放对应的索引
        /// 性能优化核心：将Any()查找从O(n)降为O(1)
        /// </summary>
        private ConditionalWeakTable<Pawn, HashSet<TraitHediffRuntimeInstance>> runtimeInstancesIndex = new();

        /// <summary>
        /// 公开访问所有活跃的运行时实例（只读）
        /// </summary>
        public List<TraitHediffRuntimeInstance> RuntimeInstances => runtimeInstances;

        /// <summary>
        /// 待注册的角色队列（用于游戏初始化阶段的延迟注册）
        /// </summary>
        private HashSet<Pawn> pendingPawns = [];

        /// <summary>
        /// 基础检查间隔（Tick）
        /// 性能优化v4：从60Tick(1秒) → 180Tick(3秒) → 240Tick(4秒)
        /// 健康状态检查不需要实时响应，4秒延迟完全可接受
        /// 预期效果：调用频率降低75%，CPU占用从2.13%降至0.9-1.1%
        /// </summary>
        private const int BaseCheckInterval = 240;

        /// <summary>
        /// 能力赋予全面扫描间隔（Tick）
        /// 从原来的每60Tick（1秒）降低到每600Tick（10秒）
        /// 因为这是最终保障机制，不需要频繁执行
        /// </summary>
        private const int AbilityScanInterval = 600;

        /// <summary>
        /// 上次能力扫描时间
        /// </summary>
        private int lastAbilityScanTick = 0;

        /// <summary>
        /// 游戏启动时初始化
        /// </summary>
        public override void FinalizeInit()
        {
            Instance = this;
            base.FinalizeInit();

            // 初始化缓存系统（统一性能优化核心）
            QING_TraitCache.ClearAllCaches();

            // 初始化条件检测器注册中心
            ConditionCheckerRegistry.Initialize();

            // 处理待注册的角色队列（快速开局场景）
            if (pendingPawns != null && pendingPawns.Count > 0)
            {
                foreach (var pawn in pendingPawns)
                {
                    if (pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Destroyed)
                    {
                        // 缓存健康状态
                        CachePawn(pawn);

                        // 触发即时检查（强制模式）确保健康状态立即附加
                        if (RuntimeInstances != null)
                        {
                            var instances = RuntimeInstances.Where(ri => ri?.pawn == pawn).ToList();
                            foreach (var inst in instances)
                            {
                                inst?.Tick(true);
                            }
                        }

                        // 重新赋予技能（因为之前 abilities 组件可能未初始化）
                        if (pawn.story?.traits != null)
                        {
                            var allTraits = pawn.story.traits.allTraits;
                            if (allTraits != null)
                            {
                                foreach (var trait in allTraits)
                                {
                                    if (trait == null || trait.Suppressed) continue;

                                    var ext = trait.def?.GetModExtension<TraitAbilityExtension>();
                                    if (ext != null && ext.abilities != null && pawn.abilities != null)
                                    {
                                        foreach (var abilityDef in ext.abilities)
                                        {
                                            // 检查是否已经拥有该技能
                                            if (pawn.abilities.GetAbility(abilityDef) == null)
                                            {
                                                // 增加引用计数
                                                Qing_TraitManager.IncrementAbilityRefCount(pawn, abilityDef);
                                                // 赋予技能
                                                pawn.abilities.GainAbility(abilityDef);
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        // 清理孤儿技能
                        TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
                    }
                }
                pendingPawns.Clear();
            }

            // 处理待处理能力赋予队列（关键修复：确保快速开始时所有特性能力都能正确赋予）
            TraitAbilityUtility.ProcessPendingAbilities();

            // 重新扫描所有角色
            RescanAllPawns();

            // 全面能力赋予扫描（关键修复：确保快速开始时所有特性能力都能正确赋予）
            // 由于快速开始时 ProgramState 尚未进入 Playing，GainTrait 补丁会跳过事件触发
            // 导致 TraitAbilityUtility.OnTraitAdded 从未被执行，pendingAbilityPawns 队列为空
            // 因此需要像 RescanAllPawns 一样直接扫描所有 Pawn 来赋予缺失的能力
            EnsureAllPawnAbilities();

            // 对所有实例触发即时检查，确保健康状态正确附加
            if (RuntimeInstances != null)
            {
                foreach (var instance in RuntimeInstances)
                {
                    instance?.Tick(true);
                }
            }
        }

        /// <summary>
        /// 新游戏开始时初始化
        /// </summary>
        public override void StartedNewGame()
        {
            Instance = this;
            base.StartedNewGame();

            // 清空缓存系统（新游戏开始）
            QING_TraitCache.ClearAllCaches();

            // 清空待处理能力队列（新游戏开始时重置）
            TraitAbilityUtility.ClearPendingAbilities();

            // 应用价格偏移设置
            Qing_Mod.Settings?.ApplyPriceSettings();
        }

        /// <summary>
        /// 游戏加载时初始化
        /// </summary>
        public override void LoadedGame()
        {
            Instance = this;
            base.LoadedGame();

            // 清空缓存系统（存档加载后重新开始）
            QING_TraitCache.ClearAllCaches();

            // 清空待处理能力队列（加载存档时重置，避免残留数据）
            TraitAbilityUtility.ClearPendingAbilities();

            // 应用价格偏移设置
            Qing_Mod.Settings?.ApplyPriceSettings();

            // 重新扫描所有角色
            RescanAllPawns();

            // 对所有实例触发即时检查，确保健康状态正确附加
            if (RuntimeInstances != null)
            {
                foreach (var instance in RuntimeInstances)
                {
                    instance?.Tick(true);
                }
            }

            // 存档加载后校验：清理不满足条件的共鸣/依赖类健康状态
            // 修复说明：Tick(true)是强制模式，只会添加不会移除
            // 这导致旧存档中曾经满足条件但现已失效的共鸣状态（如代谢共鸣、饕餮引擎等）会永久残留
            // 此处使用非强制模式重新检查，确保条件不满足的健康状态被正确移除
            ValidateAllConditionalHediffs();

            // 清理所有角色的孤儿技能
            if (Current.ProgramState == ProgramState.Playing)
            {
                var maps = Find.Maps;
                if (maps != null)
                {
                    foreach (var map in maps)
                    {
                        if (map?.mapPawns == null) continue;

                        var allPawns = map.mapPawns.AllPawnsSpawned;
                        if (allPawns == null) continue;

                        foreach (var pawn in allPawns)
                        {
                            if (pawn != null)
                            {
                                TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            // 序列化所有运行时实例
            Scribe_Collections.Look(ref runtimeInstances, "RuntimeInstances", LookMode.Deep);

            // 确保列表不为 null（加载存档后可能为 null）
            runtimeInstances ??= [];

            // 确保 pendingPawns 不为 null
            pendingPawns ??= [];
        }

        /// <summary>
        /// 每帧更新
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();

            // 使用间隔检查优化性能
            if (!GenTicks.IsTickInterval(BaseCheckInterval)) return;

            // 定期清理缓存中的无效数据（每60刻清理一次）
            QING_TraitCache.CleanupInvalidData();

            // ========== 关键修复：检测并注册新Spawn的Pawn ==========
            // 替代原来在SpawnSetup postfix中的health操作，避免与VTE等mod冲突
            DetectAndRegisterNewPawns();

            // 定期全面能力扫描（关键修复：确保快速开始时所有特性能力都能正确赋予）
            // 优化：从每60Tick（1秒）降低到每600Tick（10秒），减少不必要的全量遍历
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastAbilityScanTick >= AbilityScanInterval)
            {
                lastAbilityScanTick = currentTick;
                EnsureAllPawnAbilities();
            }

            // 确保 RuntimeInstances 不为 null
            if (RuntimeInstances == null)
            {
                runtimeInstances = [];
                return;
            }

            // 遍历所有运行实例执行检查
            for (int i = RuntimeInstances.Count - 1; i >= 0; i--)
            {
                var instance = RuntimeInstances[i];

                // 清理无效实例
                if (instance == null || instance?.pawn == null || instance.pawn.Dead || instance.pawn.Destroyed)
                {
                    RuntimeInstances.RemoveAt(i);
                    // ✅ V2.0优化：从ConditionalWeakTable索引中移除
                    if (instance?.pawn != null && runtimeInstancesIndex.TryGetValue(instance.pawn, out var instances))
                    {
                        instances.Remove(instance);
                        if (instances.Count == 0)
                        {
                            runtimeInstancesIndex.Remove(instance.pawn);
                        }
                    }
                    continue;
                }

                // 执行Tick检查（非强制模式）
                try
                {
                    instance.Tick(false);
                }
                catch (Exception ex)
                {
                    Log.Error($"[QING_Traits] GameComponentTick error for {instance?.pawn?.LabelShort ?? "null"}: {ex.Message}\n{ex.StackTrace}");
                    RuntimeInstances.RemoveAt(i);
                    // ✅ V2.0优化：从ConditionalWeakTable索引中移除
                    if (instance?.pawn != null && runtimeInstancesIndex.TryGetValue(instance.pawn, out var errorInstances))
                    {
                        errorInstances.Remove(instance);
                        if (errorInstances.Count == 0)
                        {
                            runtimeInstancesIndex.Remove(instance.pawn);
                        }
                    }
                }
            }

            // 处理待刷新队列：为即时Tick失败的Pawn提供延迟重试机会
            // 这解释了为什么"存档加载后会出现状态"——存档加载后GameComponentTick正常执行
        }

        /// <summary>
        /// 检测并注册新Spawn的Pawn（关键修复）
        /// 替代原来在SpawnSetup postfix中的所有操作（消息检查+健康状态）
        /// 
        /// 性能优化（v2）：
        /// - 使用 Dictionary 索引将 Any() 查找从 O(n) 降为 O(1)
        /// - 避免嵌套循环导致的 O(n²) 复杂度
        /// - 预期性能提升：5-10倍（取决于Pawn数量和实例数量）
        /// </summary>
        private void DetectAndRegisterNewPawns()
        {
            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps == null) return;

            foreach (var map in maps)
            {
                if (map?.mapPawns == null) continue;

                var allPawns = map.mapPawns.AllPawnsSpawned;
                if (allPawns == null) continue;

                foreach (var pawn in allPawns)
                {
                    // 跳过无效Pawn
                    if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.story?.traits == null)
                        continue;

                    // ✅ V2.0优化：使用ConditionalWeakTable索引查找，O(1)复杂度
                    // 原代码：RuntimeInstances?.Any(ri => ri?.pawn == pawn) → O(n)
                    bool alreadyRegistered = runtimeInstancesIndex.TryGetValue(pawn, out _);

                    if (!alreadyRegistered)
                    {
                        // ========== 新Pawn首次检测到的处理 ==========
                        
                        // 1. 特性消息检查（原SpawnSetup功能）
                        // 只对玩家阵营的Pawn显示消息
                        if (pawn.Faction == Faction.OfPlayer)
                        {
                            try
                            {
                                Qing_MessagePatcher.CheckTraitMessages(pawn);
                            }
                            catch (Exception ex)
                            {
                                Log.Error($"[QING_Traits] Message check error for {pawn.LabelShort}: {ex.Message}");
                            }
                        }
                        
                        // 2. 跳过没有特性的Pawn（如动物），不需要注册健康状态
                        if (pawn.story.traits.allTraits.Count == 0) continue;
                        
                        // 3. 注册新的Pawn并处理健康状态
                        CachePawn(pawn);

                        // 立即触发一次强制检查，确保健康状态快速附加
                        // ✅ 优化：直接从索引获取实例，避免Where()遍历
                        if (runtimeInstancesIndex.TryGetValue(pawn, out var newInstancesSet))
                        {
                            foreach (var inst in newInstancesSet)
                            {
                                inst?.Tick(true);
                            }
                        }

                        // 清理孤儿技能
                        TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
                    }
                }
            }

            // 补扫世界Pawn（覆盖caravan中不在任何地图上的角色）
            // 修复：血淬猎手等特性在出地图后RuntimeInstance丢失导致计数重置的问题
            if (Find.WorldPawns != null && Find.WorldPawns.AllPawnsAliveOrDead != null)
            {
                foreach (var worldPawn in Find.WorldPawns.AllPawnsAliveOrDead)
                {
                    if (worldPawn == null || worldPawn.Dead || worldPawn.Destroyed) continue;
                    if (worldPawn.Spawned) continue;
                    if (worldPawn.story?.traits == null) continue;

                    // ✅ V2.0优化：使用ConditionalWeakTable索引查找
                    bool alreadyRegistered = runtimeInstancesIndex.TryGetValue(worldPawn, out _);

                    if (!alreadyRegistered && worldPawn.story.traits.allTraits.Count > 0)
                    {
                        CachePawn(worldPawn);

                        // ✅ 优化：直接从索引获取实例
                        if (runtimeInstancesIndex.TryGetValue(worldPawn, out var newInstancesSet))
                        {
                            foreach (var inst in newInstancesSet)
                            {
                                inst?.Tick(true);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 重新扫描所有角色
        /// </summary>
        public void RescanAllPawns()
        {
            RuntimeInstances?.Clear();
            // ✅ V2.0优化：重新创建ConditionalWeakTable实例（CWT不支持Clear方法）
            runtimeInstancesIndex = new ConditionalWeakTable<Pawn, HashSet<TraitHediffRuntimeInstance>>();

            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps != null)
            {
                foreach (var map in maps)
                {
                    if (map?.mapPawns == null) continue;

                    var allPawns = map.mapPawns.AllPawnsSpawned;
                    if (allPawns == null) continue;

                    foreach (var pawn in allPawns)
                    {
                        CachePawn(pawn);
                    }
                }
            }

            // 扫描世界Pawn（覆盖caravan中不在任何地图上的角色）
            // 修复：血淬猎手等特性的计数数据在出地图后丢失的问题
            if (Find.WorldPawns != null && Find.WorldPawns.AllPawnsAliveOrDead != null)
            {
                foreach (var worldPawn in Find.WorldPawns.AllPawnsAliveOrDead)
                {
                    if (worldPawn == null || worldPawn.Dead || worldPawn.Destroyed) continue;
                    // 跳过已在地图上扫描过的Pawn，避免重复注册
                    if (worldPawn.Spawned) continue;
                    CachePawn(worldPawn);
                }
            }
        }

        /// <summary>
        /// 缓存单个角色的特性健康状态
        /// 
        /// 性能优化（v2）：
        /// - 使用 Dictionary 索引将重复检查从 O(n) 降为 O(1)
        /// - 同时维护 List（用于遍历）和 Dictionary（用于快速查找）
        /// </summary>
        public void CachePawn(Pawn pawn)
        {
            if (pawn?.story?.traits == null) return;

            var allTraits = pawn.story.traits.allTraits;
            if (allTraits == null) return;

            foreach (var trait in allTraits)
            {
                if (trait == null || trait.Suppressed) continue;

                var ext = trait.def?.GetModExtension<TraitHediffExtension>();
                if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0)
                    continue;

                // ✅ V2.0优化：使用ConditionalWeakTable索引进行O(1)查找
                bool alreadyExists = false;
                if (runtimeInstancesIndex.TryGetValue(pawn, out var existingInstances))
                {
                    foreach (var existing in existingInstances)
                    {
                        if (existing.traitDef == trait.def)
                        {
                            alreadyExists = true;
                            break;
                        }
                    }
                }

                if (!alreadyExists)
                {
                    var newInstance = new TraitHediffRuntimeInstance(pawn, trait.def, ext);

                    RuntimeInstances.Add(newInstance);

                    // ✅ V2.0优化：使用GetValue自动创建或获取现有HashSet
                    var pawnInstances = runtimeInstancesIndex.GetValue(pawn, _ => []);
                    pawnInstances.Add(newInstance);
                }
            }
        }

        /// <summary>
        /// 校验所有条件性健康状态（存档加载时调用）
        /// 使用非强制模式检查，确保不满足条件的健康状态被正确移除
        /// 
        /// 修复问题：Tick(true)强制模式只添加不移除，导致旧存档中的共鸣状态永久残留
        /// 例如：灵能代谢角色在曾经有亢进代谢角色的地图上获得了亢进代谢状态，
        ///       即使亢进代谢角色离开/死亡后，该状态仍会永久保留在存档中
        /// </summary>
        public void ValidateAllConditionalHediffs()
        {
            if (RuntimeInstances == null) return;

            int removedCount = 0;

            foreach (var instance in RuntimeInstances)
            {
                // 使用非强制模式校验，让条件不满足的状态被正确移除
                removedCount += instance.ValidateConditionalHediffs();
            }

        }

        /// <summary>
        /// 全面能力赋予扫描：扫描所有地图上的所有Pawn，确保拥有TraitAbilityExtension的特性都正确赋予了对应的能力
        /// 这是快速开始等场景的最终保障：由于GainTrait补丁在ProgramState非Playing时会跳过事件触发
        /// 导致OnTraitAdded从未被调用，pendingAbilityPawns队列为空，因此需要直接扫描来赋予缺失的能力
        /// 
        /// 修复说明：
        /// - 原版问题：每60tick调用一次时只检查技能是否存在就赋予，但不验证技能合法性
        /// - 修复后：增加对已存在技能的合法性验证，检测可能的孤儿技能并记录警告日志
        /// </summary>
        public void EnsureAllPawnAbilities()
        {
            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps == null) return;

            int totalGranted = 0;
            int totalOrphanDetected = 0;

            foreach (var map in maps)
            {
                if (map?.mapPawns == null) continue;

                var allPawns = map.mapPawns.AllPawnsSpawned;
                if (allPawns == null) continue;

                foreach (var pawn in allPawns)
                {
                    // 跳过无效Pawn
                    if (pawn == null || pawn.Dead || pawn.Destroyed) continue;
                    // 跳过克隆体，避免赋予能力
                    if (CompAbilityEffect_SelfClone.ClonePawnIDs.Contains(pawn.thingIDNumber)) continue;
                    // abilities组件必须已初始化
                    if (pawn.abilities == null) continue;
                    // 必须有特性
                    if (pawn.story?.traits?.allTraits == null) continue;

                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        if (trait == null || trait.Suppressed) continue;

                        var ext = trait.def?.GetModExtension<TraitAbilityExtension>();
                        if (ext == null || ext.abilities == null) continue;

                        foreach (var abilityDef in ext.abilities)
                        {
                            if (abilityDef == null) continue;

                            // 检查是否已经拥有该技能
                            var existingAbility = pawn.abilities.GetAbility(abilityDef);
                            if (existingAbility == null)
                            {
                                // 技能不存在 → 赋予技能并增加引用计数
                                Qing_TraitManager.IncrementAbilityRefCount(pawn, abilityDef);
                                // 赋予技能
                                pawn.abilities.GainAbility(abilityDef);
                                totalGranted++;
                            }
                            else
                            {
                                // 技能已存在 → 验证该技能是否仍然合法（来源特性是否真实存在且未抑制）
                                bool traitStillExists = pawn.story?.traits?.allTraits?.Any(t =>
                                    t != null && !t.Suppressed && t.def == trait.def) ?? false;

                                if (!traitStillExists)
                                {
                                    totalOrphanDetected++;
                                    
                                    // 记录警告：发现可能的孤儿技能（不在这里处理，交给CleanupOrphanedAbilities统一清理）
                                    if (Qing_Mod.Settings?.ShowDebugLog == true)
                                        Log.Warning($"[HediffExtension.EnsureAbilities] 检测到孤儿技能: {pawn.LabelShort} 拥有 {abilityDef.defName}，但来源特性 {trait.def.defName} 已不存在或被抑制");
                                }
                            }
                        }
                    }

                    // 清理孤儿技能（关键修复：每次扫描后都执行清理）
                    TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
                }
            }
            
            if (totalOrphanDetected > 0 && Qing_Mod.Settings?.ShowDebugLog == true)
                Log.Warning($"[HediffExtension.EnsureAbilities] 检测到 {totalOrphanDetected} 个孤儿技能（将由CleanupOrphanedAbilities清理）");
        }

        /// <summary>
        /// 更新角色的特性健康状态（添加特性时调用）
        /// 修复说明：必须传入traitDef参数，避免无差别清理该pawn的所有RuntimeInstance
        /// 原bug：不传traitDef时RemovePawn会移除该pawn的所有实例（包括其他特性的），
        ///       导致其他特性的Hediff被连锁清理
        /// </summary>
        public void UpdatePawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (pawn == null) return;

            RemovePawn(pawn, traitDef);
            CachePawn(pawn);

            if (RuntimeInstances != null)
            {
                var instances = RuntimeInstances.Where(ri => ri?.pawn == pawn).ToList();
                foreach (var inst in instances)
                {
                    inst?.Tick(true);
                }
            }
        }

        /// <summary>
        /// 移除角色的所有运行时实例（移除特性时调用）
        /// </summary>
        public void RemovePawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (RuntimeInstances == null) return;

            for (int i = RuntimeInstances.Count - 1; i >= 0; i--)
            {
                var inst = RuntimeInstances[i];
                if (inst?.pawn == pawn && (traitDef == null || inst.traitDef == traitDef))
                {
                    CleanupInstance(inst);
                    RuntimeInstances.RemoveAt(i);

                    // ✅ V2.0优化：从ConditionalWeakTable索引中移除
                    if (runtimeInstancesIndex.TryGetValue(pawn, out var instances))
                    {
                        instances.Remove(inst);
                        if (instances.Count == 0)
                            runtimeInstancesIndex.Remove(pawn);
                    }
                }
            }
        }

        /// <summary>
        /// 清理运行时实例产生的所有健康状态
        /// 修复说明：改为无条件移除，不再依赖sourceComp来源匹配
        /// 原因：某些边缘情况下sourcePawn可能为null或引用丢失，
        ///       导致旧的条件过滤无法匹配到需要清理的Hediff
        /// </summary>
        private void CleanupInstance(TraitHediffRuntimeInstance instance)
        {
            if (instance?.extension?.hediffApplications == null) return;

            foreach (var config in instance.extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                if (config.affectSelf && instance.pawn?.health?.hediffSet != null)
                {
                    var hediffsToRemove = instance.pawn.health.hediffSet.hediffs
                        .Where(h => h.def == config.hediffDef)
                        .ToList();

                    foreach (var hediff in hediffsToRemove)
                    {
                        instance.pawn.health.RemoveHediff(hediff);
                    }
                }

                if (config.effectRadius > 0 || config.affectWholeMap)
                {
                    CleanupRadiusEffectsUnconditional(instance.pawn, config);
                }
            }
        }

        /// <summary>
        /// 清理范围效果
        /// </summary>
        private void CleanupRadiusEffects(Pawn source, HediffApplicationConfig config)
        {
            if (source?.Map == null) return;

            var mapPawns = source.Map.mapPawns;
            if (mapPawns == null) return;

            var allPawns = mapPawns.AllPawnsSpawned;
            if (allPawns == null) return;

            foreach (var target in allPawns)
            {
                if (target == source) continue;

                var hediff = target.health?.hediffSet?.GetFirstHediffOfDef(config.hediffDef);
                if (hediff?.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == source)
                {
                    target.health.RemoveHediff(hediff);
                }
            }
        }

        /// <summary>
        /// 无条件清理范围效果（不检查sourceComp来源标记）
        /// 用于CleanupInstance中确保彻底清理所有残留的Hediff
        ///
        /// 使用场景：当sourceComp.sourcePawn为null或引用丢失时，
        /// 原有的CleanupRadiusEffects无法匹配到需要清理的Hediff
        /// </summary>
        private void CleanupRadiusEffectsUnconditional(Pawn source, HediffApplicationConfig config)
        {
            if (source?.Map == null) return;

            var mapPawns = source.Map.mapPawns;
            if (mapPawns == null) return;

            var allPawns = mapPawns.AllPawnsSpawned;
            if (allPawns == null) return;

            foreach (var target in allPawns)
            {
                if (target == source) continue;

                // 无条件按defName移除所有匹配的Hediff，不验证来源标记
                var hediffsToRemove = target.health?.hediffSet?.hediffs?
                    .Where(h => h.def == config.hediffDef)
                    .ToList();

                if (hediffsToRemove != null)
                {
                    foreach (var hediff in hediffsToRemove)
                    {
                        target.health.RemoveHediff(hediff);
                    }
                }
            }
        }

        #region 静态访问方法

        /// <summary>
        /// 获取管理器实例
        /// </summary>
        public static GameComponent_HediffExtension GetManager()
        {
            if (Instance == null && Current.Game != null)
            {
                Instance = Current.Game.GetComponent<GameComponent_HediffExtension>();
            }
            return Instance;
        }

        /// <summary>
        /// 注册角色（特性添加时调用）
        /// 修复说明：增加traitDef参数用于精确更新，避免无差别清理其他特性的实例
        /// </summary>
        public static void RegisterPawn(Pawn pawn, TraitDef traitDef = null)
        {
            if (pawn == null || pawn.story?.traits == null) return;

            var manager = GetManager();

            // 处理健康状态
            if (manager != null)
            {
                // 通过管理器处理（传入traitDef实现精确更新）
                manager.UpdatePawn(pawn, traitDef);

                // 如果游戏还未进入 Playing 状态，仍然加入待注册队列
                // 确保游戏开始后再次检查
                if (Current.ProgramState != ProgramState.Playing)
                {
                    manager.pendingPawns?.Add(pawn);
                }
            }
            else
            {
                // 没有管理器时，直接处理健康状态
                // 这在角色创建页面很常见，因为Game还未初始化
                ProcessPawnHealthStates(pawn);
            }
        }

        /// <summary>
        /// 直接处理角色的健康状态
        /// 用于游戏初始化前的场景，如角色创建页面
        /// </summary>
        private static void ProcessPawnHealthStates(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null) return;

            // 在剧本编辑器场景中，完全跳过健康状态处理
            // 因为此时游戏还没有开始，角色也没有完全初始化
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            var allTraits = pawn.story.traits.allTraits;
            if (allTraits == null) return;

            foreach (var trait in allTraits)
            {
                if (trait == null || trait.Suppressed) continue;

                var ext = trait.def?.GetModExtension<TraitHediffExtension>();
                if (ext == null || ext.hediffApplications == null || ext.hediffApplications.Count == 0) continue;

                // 创建临时实例处理健康状态
                var tempInstance = new TraitHediffRuntimeInstance(pawn, trait.def, ext);
                tempInstance.Tick(true); // 强制模式，立即应用
            }
        }

        /// <summary>
        /// 注销角色（特性移除时调用）
        /// </summary>
        public static void UnregisterPawn(Pawn pawn, TraitDef traitDef = null)
        {
            GetManager()?.RemovePawn(pawn, traitDef);
        }

        /// <summary>
        /// 通知击杀事件
        /// </summary>
        public static void NotifyKill(Pawn killer, Pawn victim)
        {
            var manager = GetManager();
            if (manager == null || manager.RuntimeInstances == null || manager.RuntimeInstances.Count == 0) return;

            try
            {
                // 确保killer不为null
                if (killer == null) return;

                var instances = manager.RuntimeInstances.Where(ri => ri != null && ri.pawn != null && ri.pawn == killer).ToList();
                foreach (var inst in instances)
                {
                    if (inst != null)
                    {
                        inst.NotifyKilled(victim);
                        inst.Tick(true); // 立即触发检查（强制模式）
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] NotifyKill error: {ex.Message}\n{ex.StackTrace}");
            }
        }

        /// <summary>
        /// 通知角色死亡
        /// </summary>
        public static void NotifyPawnDeath(Pawn pawn)
        {
            var manager = GetManager();
            if (manager?.RuntimeInstances == null) return;

            var instances = manager.RuntimeInstances.Where(ri => ri?.pawn == pawn).ToList();
            foreach (var inst in instances)
            {
                inst?.OnPawnDeath();
            }
        }

        /// <summary>
        /// 通知角色离开地图
        /// </summary>
        public static void NotifyPawnLeftMap(Pawn pawn)
        {
            var manager = GetManager();
            if (manager?.RuntimeInstances == null) return;

            var instances = manager.RuntimeInstances.Where(ri => ri?.pawn == pawn).ToList();
            foreach (var inst in instances)
            {
                inst?.OnLeftMap();
            }
        }

        #endregion
    }
}

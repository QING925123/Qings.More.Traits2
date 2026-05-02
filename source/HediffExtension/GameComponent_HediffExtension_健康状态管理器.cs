using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态扩展管理器（新框架）
    /// 完全独立于旧框架，通过 GameComponent 实现持续的条件检查
    /// </summary>
    /// <remarks>
    /// 构造函数
    /// </remarks>
    public class GameComponent_HediffExtension : GameComponent
    {
        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="game">游戏实例</param>
        public GameComponent_HediffExtension(Game game)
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
        /// 公开访问所有活跃的运行时实例（只读）
        /// </summary>
        public List<TraitHediffRuntimeInstance> RuntimeInstances => runtimeInstances;

        /// <summary>
        /// 待注册的角色队列（用于游戏初始化阶段的延迟注册）
        /// </summary>
        private HashSet<Pawn> pendingPawns = [];

        /// <summary>
        /// 基础检查间隔（Tick）
        /// </summary>
        private const int BaseCheckInterval = 60;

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

                                                if (Qing_Mod.Settings?.ShowDebugLog == true)
                                                    Log.Message($"[HediffExtension] 为 {pawn.LabelShort} 赋予技能: {abilityDef.defName}");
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

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                    Log.Message($"[HediffExtension] 处理了待注册角色队列");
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

            if (RuntimeInstances != null && Qing_Mod.Settings?.ShowDebugLog == true)
                Log.Message($"[HediffExtension] 初始化完成，当前运行实例数: {RuntimeInstances.Count}");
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

            if (Qing_Mod.Settings?.ShowDebugLog == true)
                Log.Message("[HediffExtension] 新游戏开始，已应用价格偏移设置");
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

            if (RuntimeInstances != null && Qing_Mod.Settings?.ShowDebugLog == true)
                Log.Message($"[HediffExtension] 存档加载完成，当前运行实例数: {RuntimeInstances.Count}");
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
            EnsureAllPawnAbilities();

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
                }
            }
        }

        /// <summary>
        /// 检测并注册新Spawn的Pawn（关键修复）
        /// 替代原来在SpawnSetup postfix中的所有操作（消息检查+健康状态）
        /// 优势：
        /// 1. 完全不patch SpawnSetup方法，从堆栈中彻底消失
        /// 2. 通过Tick定期检测，即使SpawnSetup时序异常也能捕获新Pawn
        /// 3. 解决快速开始时健康状态不附加的问题
        /// 4. 解决袭击无法生成的问题（不再触发Collection modified异常）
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

                    // 检查是否已经注册过
                    bool alreadyRegistered = RuntimeInstances?.Any(ri => ri?.pawn == pawn) ?? false;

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
                        var newInstances = RuntimeInstances?.Where(ri => ri?.pawn == pawn).ToList();
                        if (newInstances != null)
                        {
                            foreach (var inst in newInstances)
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

                    bool alreadyRegistered = RuntimeInstances?.Any(ri => ri?.pawn == worldPawn) ?? false;

                    if (!alreadyRegistered && worldPawn.story.traits.allTraits.Count > 0)
                    {
                        CachePawn(worldPawn);

                        var newInstances = RuntimeInstances?.Where(ri => ri?.pawn == worldPawn).ToList();
                        if (newInstances != null)
                        {
                            foreach (var inst in newInstances)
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

                // 检查是否已存在相同实例
                if (RuntimeInstances == null || !RuntimeInstances.Any(ri => ri.pawn == pawn && ri.traitDef == trait.def))
                {
                    RuntimeInstances.Add(new TraitHediffRuntimeInstance(pawn, trait.def, ext));
                }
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

                                if (Qing_Mod.Settings?.ShowDebugLog == true)
                                    Log.Message($"[HediffExtension.EnsureAbilities] 为 {pawn.LabelShort} 赋予技能: {abilityDef.defName} (来源特性: {trait.def.defName})");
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

            if (totalGranted > 0 && Qing_Mod.Settings?.ShowDebugLog == true)
                Log.Message($"[HediffExtension.EnsureAbilities] 全面扫描完成: 共赋予 {totalGranted} 个缺失的能力");
            
            if (totalOrphanDetected > 0 && Qing_Mod.Settings?.ShowDebugLog == true)
                Log.Warning($"[HediffExtension.EnsureAbilities] 检测到 {totalOrphanDetected} 个孤儿技能（将由CleanupOrphanedAbilities清理）");
        }

        /// <summary>
        /// 更新角色的特性健康状态（添加特性时调用）
        /// </summary>
        public void UpdatePawn(Pawn pawn)
        {
            if (pawn == null) return;

            // 先移除旧实例
            RemovePawn(pawn);

            // 重新缓存
            CachePawn(pawn);

            // 触发即时检查（强制模式）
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
                    // 清理该实例产生的所有健康状态
                    CleanupInstance(inst);
                    RuntimeInstances.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 清理运行时实例产生的所有健康状态
        /// </summary>
        private void CleanupInstance(TraitHediffRuntimeInstance instance)
        {
            if (instance?.extension?.hediffApplications == null) return;

            foreach (var config in instance.extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;

                // 清理自身
                if (config.affectSelf && instance.pawn?.health?.hediffSet != null)
                {
                    var hediff = instance.pawn.health.hediffSet.GetFirstHediffOfDef(config.hediffDef);
                    // 只移除由特性产生的健康状态（有 HediffComp_TraitSource 组件）
                    if (hediff?.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == instance.pawn)
                    {
                        instance.pawn.health.RemoveHediff(hediff);
                    }
                }

                // 清理辐射给其他人的状态
                if (config.effectRadius > 0 || config.affectWholeMap)
                {
                    CleanupRadiusEffects(instance.pawn, config);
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
        /// </summary>
        public static void RegisterPawn(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null) return;

            var manager = GetManager();
            
            // 处理健康状态
            if (manager != null)
            {
                // 通过管理器处理
                manager.UpdatePawn(pawn);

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

using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        /// <summary>
        /// 游戏启动时初始化
        /// </summary>
        public override void FinalizeInit()
        {
            Instance = this;
            base.FinalizeInit();

            // 初始化缓存注册中心（自动发现所有 ICacheManager 实现并注册）
            CacheRegistry.EnsureInitialized();

            // 清空所有缓存（统一生命周期管理）
            CacheRegistry.ClearAllCaches();

            // 清空攻击效果组件的静态运行时状态
            // 原因：thingIDNumber 在新存档中会重用，旧存档残留的命中计数/冷却会串味
            CompTraitAttackEffect.ResetRuntimeState();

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
                            if (runtimeInstancesIndex.TryGetValue(pawn, out var instances))
                            {
                                foreach (var inst in instances)
                                {
                                    inst?.Tick(true);
                                }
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

            // 重新扫描所有角色（内部会调用RebuildEventBuckets重建事件桶）
            // 修复：新游戏开始时 FinalizeInit 阶段 ProgramState 尚未进入 Playing，
            // RescanAllPawns 会因 ProgramState 检查而提前返回，导致 eventBuckets 未初始化。
            // 此处补充调用 RebuildEventBuckets 确保事件桶正确填充，使 Continuous/Draft 等桶能正常轮询。
            RescanAllPawns();
            RebuildEventBuckets();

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

            // 输出缓存统计信息（调试用）
            CacheRegistry.LogCacheStatistics();
        }

        /// <summary>
        /// 新游戏开始时初始化
        /// </summary>
        public override void StartedNewGame()
        {
            Instance = this;
            base.StartedNewGame();

            // 确保缓存注册中心已初始化
            CacheRegistry.EnsureInitialized();

            // 清空所有缓存（新游戏开始，统一生命周期管理）
            CacheRegistry.ClearAllCaches();

            // 清空攻击效果组件的静态运行时状态
            // 原因：thingIDNumber 在新存档中会重用，旧存档残留的命中计数/冷却会串味
            CompTraitAttackEffect.ResetRuntimeState();

            // 清空待处理能力队列（新游戏开始时重置）
            TraitAbilityUtility.ClearPendingAbilities();
            ClearDirtyAbilityPawns();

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

            // 确保缓存注册中心已初始化
            CacheRegistry.EnsureInitialized();

            // 清空所有缓存（存档加载后重新开始，统一生命周期管理）
            CacheRegistry.ClearAllCaches();

            // 清空攻击效果组件的静态运行时状态
            // 原因：thingIDNumber 在新存档中会重用，旧存档残留的命中计数/冷却会串味
            CompTraitAttackEffect.ResetRuntimeState();

            // 清空待处理能力队列（加载存档时重置，避免残留数据）
            TraitAbilityUtility.ClearPendingAbilities();
            ClearDirtyAbilityPawns();

            // 应用价格偏移设置
            Qing_Mod.Settings?.ApplyPriceSettings();

            // 重新扫描所有角色（内部会调用RebuildEventBuckets重建事件桶）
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
    }
}

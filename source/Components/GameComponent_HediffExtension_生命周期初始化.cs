using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.ConditionCheckers;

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

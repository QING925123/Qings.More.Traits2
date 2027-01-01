using System.Collections.Generic;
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
            // 结束加载后回到主线程，释放上个存档的特效网格。不会预建下一批资源。
            LongEventHandler.ExecuteWhenFinished(AbilityFxRenderer.Release);

            // 清空攻击效果组件的静态运行时状态
            // 原因：thingIDNumber 在新存档中会重用，旧存档残留的命中计数/冷却会串味
            CompTraitAttackEffect.ResetRuntimeState();

            // 初始化条件检测器注册中心
            ConditionCheckerRegistry.Initialize();
        }

        public override void StartedNewGame()
        {
            base.StartedNewGame();
            InitializePlayingState();
        }

        public override void LoadedGame()
        {
            base.LoadedGame();
            UniqueCopyMigration.Run();
            // 在特性重扫前绑定存档中的个人记录，避免刷新称号时新建空进度。
            GameComponent_QuestTracker.GetTracker()?.InitializeAdventurers();
            InitializePlayingState();
            ValidateAllConditionalHediffs();
            RemoveUnclaimedRangeEffects();
        }

        // 原版在 FinalizeInit 返回后才进入 Playing，此时交叉引用和地图都已就绪。
        private void InitializePlayingState()
        {
            Instance = this;
            ClearDirtyAbilityPawns();
            Qing_Mod.Settings?.ApplyPriceSettings();

            // 首次认领光环前，太空和天气条件必须可用。
            UpdateEnvironmentCache();
            lastEnvironmentCacheUpdateTick = GenTicks.TicksGame;
            RescanAllPawns();
            TraitAbilityUtility.ProcessPendingAbilities();
            EnsureAllPawnAbilities();
            foreach (var instance in RuntimeInstances)
                instance.Tick(true);
        }

        // 旧存档的动态来源组件不会由原版反序列化。所有有效范围来源认领后，
        // 只清理本模组专属、随来源失效的范围状态，保留原版及其他模组的同类效果。
        private static void RemoveUnclaimedRangeEffects()
        {
            HashSet<HediffDef> rangeDefs = [];
            foreach (var trait in DefDatabase<TraitDef>.AllDefsListForReading)
            {
                var configs = trait.GetModExtension<TraitHediffExtension>()?.hediffApplications;
                if (configs == null || trait.modContentPack == null ||
                    !trait.defName.StartsWith("QING_", System.StringComparison.Ordinal)) continue;

                foreach (var config in configs)
                {
                    if (config?.hediffDef != null && config.IsRadiusEffect && config.removeAfterDeath &&
                        config.hediffDef.modContentPack == trait.modContentPack)
                        rangeDefs.Add(config.hediffDef);
                }
            }

            if (rangeDefs.Count == 0) return;
            List<Hediff> unclaimed = [];
            foreach (var map in Find.Maps)
            {
                var spawned = map.mapPawns.AllPawnsSpawned;
                for (int i = 0; i < spawned.Count; i++)
                {
                    var hediffs = spawned[i].health?.hediffSet?.hediffs;
                    if (hediffs == null) continue;
                    foreach (var hediff in hediffs)
                    {
                        if (hediff is HediffWithComps && rangeDefs.Contains(hediff.def) &&
                            hediff.TryGetComp<HediffComp_TraitSource>()?.sourcePawn == null)
                            unclaimed.Add(hediff);
                    }
                }
            }

            foreach (var hediff in unclaimed)
                hediff.pawn.health.RemoveHediff(hediff);
        }
    }
}

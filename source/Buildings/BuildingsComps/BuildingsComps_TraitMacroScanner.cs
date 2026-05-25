using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性宏扫描站组件
    /// 每日统计所有殖民者的特性总量，每15特性产出1份高级数据记录
    /// 多个扫描站同时存在时，只有一个会工作
    /// </summary>
    public class Comp_TraitMacroScanner : ThingComp
    {
        #region 常量定义

        /// <summary> 产出间隔：1游戏天 = 60000 Tick </summary>
        private const int OutputIntervalTicks = 60000;

        /// <summary> 每N个特性产出1份高级数据记录 </summary>
        private const int TraitsPerOutput = 15;

        /// <summary> 内部计时器间隔：60000 Tick（1天，与产出周期同步）</summary>
        private const int InternalCheckInterval = 60000;

        #endregion

        #region 持久化字段

        /// <summary> 上次产出时的Tick </summary>
        private int lastOutputTick = -1;

        /// <summary> 缓存的殖民地特性总量 </summary>
        private int cachedTraitCount;

        /// <summary> 缓存的自由殖民者特性数量（用于检视面板分类展示） </summary>
        private int cachedColonistTraitCount;

        /// <summary> 缓存的奴隶+囚犯特性数量（用于检视面板分类展示） </summary>
        private int cachedCaptiveTraitCount;

        /// <summary> 下次更新缓存的时间Tick </summary>
        private int nextCacheUpdateTick = -1;

        /// <summary> 下次内部检查的时间Tick（5000 tick间隔）</summary>
        private int nextInternalCheckTick = -1;

        /// <summary> 此扫描站是否为当前活跃的工作站 </summary>
        private bool isActive;

        #endregion

        #region 属性

        private CompProperties_TraitMacroScanner Props => (CompProperties_TraitMacroScanner)props;

        /// <summary> 是否正在活跃工作 </summary>
        public bool IsActive => isActive;

        /// <summary> 缓存的特性总量 </summary>
        public int CachedTraitCount => cachedTraitCount;

        /// <summary> 每日产出数量 </summary>
        public int DailyOutputCount => cachedTraitCount / TraitsPerOutput;

        /// <summary> 距离下次产出的剩余Tick </summary>
        public int TicksUntilNextOutput
        {
            get
            {
                if (lastOutputTick < 0) return OutputIntervalTicks;
                int elapsed = Find.TickManager.TicksGame - lastOutputTick;
                int remaining = OutputIntervalTicks - elapsed;
                return remaining > 0 ? remaining : 0;
            }
        }

        #endregion

        #region 生命周期

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            // 尝试成为活跃扫描站
            TryBecomeActive();
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            // 如果被拆除的是活跃扫描站，通知其他扫描站重新竞选
            if (isActive && previousMap != null)
            {
                NotifyOthersToReelect(previousMap);
            }
            base.PostDestroy(mode, previousMap);
        }

        /// <summary>
        /// CompTickLong - 适配Building的tickerType=Long
        /// 每2000tick调用一次（约33秒），内部使用60000 tick精确计时器（1天一次）
        /// 极致性能优化：实际业务逻辑每天仅执行1-2次
        /// </summary>
        public override void CompTickLong()
        {
            base.CompTickLong();

            if (!isActive) return;

            // 电力检查：没电不工作
            CompPowerTrader power = parent.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn) return;

            int currentTick = Find.TickManager.TicksGame;

            // 初始化时间戳
            if (lastOutputTick < 0)
            {
                lastOutputTick = currentTick;
            }
            if (nextCacheUpdateTick < 0)
            {
                nextCacheUpdateTick = currentTick;
            }
            if (nextInternalCheckTick < 0)
            {
                nextInternalCheckTick = currentTick;
            }

            // 60000 tick精确计时器（1天一次）：还没到检查时间就提前返回
            if (currentTick < nextInternalCheckTick) return;

            // 更新下次检查时间（60000 ticks后，即1天后）
            nextInternalCheckTick = currentTick + InternalCheckInterval;

            // 每日更新特性总量缓存（60000 ticks间隔）
            if (currentTick >= nextCacheUpdateTick)
            {
                UpdateTraitCache();
                nextCacheUpdateTick = currentTick + OutputIntervalTicks;
            }

            // 检查是否到了产出时间（60000 ticks间隔）
            if (currentTick - lastOutputTick >= OutputIntervalTicks)
            {
                ProduceOutput();
                lastOutputTick = currentTick;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref lastOutputTick, "lastOutputTick", -1);
            Scribe_Values.Look(ref cachedTraitCount, "cachedTraitCount", 0);
            Scribe_Values.Look(ref cachedColonistTraitCount, "cachedColonistTraitCount", 0);
            Scribe_Values.Look(ref cachedCaptiveTraitCount, "cachedCaptiveTraitCount", 0);
            Scribe_Values.Look(ref nextCacheUpdateTick, "nextCacheUpdateTick", -1);
            Scribe_Values.Look(ref nextInternalCheckTick, "nextInternalCheckTick", -1);
            Scribe_Values.Look(ref isActive, "isActive", false);
        }

        #endregion

        #region 活跃竞选机制

        /// <summary>
        /// 尝试成为活跃扫描站
        /// 遍历地图上所有同类型建筑，确保只有一个活跃
        /// </summary>
        private void TryBecomeActive()
        {
            if (parent?.Map == null) return;

            List<Thing> allScanners = parent.Map.listerThings.ThingsOfDef(parent.def);
            if (allScanners == null) return;

            foreach (Thing scanner in allScanners)
            {
                if (scanner == parent) continue;
                Comp_TraitMacroScanner otherComp = scanner.TryGetComp<Comp_TraitMacroScanner>();
                if (otherComp != null && otherComp.isActive)
                {
                    // 已有活跃的扫描站，本机待机
                    isActive = false;
                    return;
                }
            }

            // 没有其他活跃扫描站，本机成为活跃站
            isActive = true;
        }

        /// <summary>
        /// 通知地图上其他扫描站重新竞选活跃站
        /// 在当前活跃站被拆除时调用
        /// </summary>
        private void NotifyOthersToReelect(Map map)
        {
            if (map == null) return;

            List<Thing> allScanners = map.listerThings.ThingsOfDef(parent.def);
            if (allScanners == null) return;

            foreach (Thing scanner in allScanners)
            {
                if (scanner == parent) continue;
                Comp_TraitMacroScanner otherComp = scanner.TryGetComp<Comp_TraitMacroScanner>();
                if (otherComp != null && !otherComp.isActive)
                {
                    otherComp.TryBecomeActive();
                    if (otherComp.isActive) break; // 只需要一个活跃站
                }
            }
        }

        #endregion

        #region 核心业务逻辑

        /// <summary>
        /// 更新殖民地特性总量缓存
        /// 分类统计三类Pawn的特性数量：纯殖民者 / 奴隶 / 囚犯
        /// 三组完全互斥，避免重复统计：
        ///   - 纯殖民者：PawnsInFaction过滤掉奴隶和囚犯（FreeColonistsSpawned会包含奴隶）
        ///   - 奴隶：SlavesOfColonySpawned
        ///   - 囚犯：PrisonersOfColonySpawned
        /// </summary>
        private void UpdateTraitCache()
        {
            cachedTraitCount = 0;
            cachedColonistTraitCount = 0;
            cachedCaptiveTraitCount = 0;
            if (parent?.Map == null) return;

            // 统计纯殖民者的特性数量（PawnsInFaction包含奴隶，必须手动排除）
            foreach (Pawn pawn in parent.Map.mapPawns.PawnsInFaction(Faction.OfPlayer))
            {
                if (pawn?.story?.traits?.allTraits == null) continue;
                if (pawn.IsSlave || pawn.IsPrisoner) continue; // 排除奴隶和囚犯
                int count = pawn.story.traits.allTraits.Count;
                cachedColonistTraitCount += count;
                cachedTraitCount += count;
            }

            // 统计奴隶的特性数量
            foreach (Pawn pawn in parent.Map.mapPawns.SlavesOfColonySpawned)
            {
                if (pawn?.story?.traits?.allTraits == null) continue;
                int count = pawn.story.traits.allTraits.Count;
                cachedCaptiveTraitCount += count;
                cachedTraitCount += count;
            }

            // 统计囚犯的特性数量
            foreach (Pawn pawn in parent.Map.mapPawns.PrisonersOfColonySpawned)
            {
                if (pawn?.story?.traits?.allTraits == null) continue;
                int count = pawn.story.traits.allTraits.Count;
                cachedCaptiveTraitCount += count;
                cachedTraitCount += count;
            }
        }

        /// <summary>
        /// 执行产出逻辑
        /// 根据缓存的特性总量计算产出数量并生成物品
        /// </summary>
        private void ProduceOutput()
        {
            int outputCount = cachedTraitCount / TraitsPerOutput;
            if (outputCount <= 0) return;

            ThingDef outputDef = ThingDef.Named("QING_AdvancedDataLogging");
            if (outputDef == null) return;

            Thing output = ThingMaker.MakeThing(outputDef);
            output.stackCount = outputCount;
            GenPlace.TryPlaceThing(output, parent.Position, parent.Map, ThingPlaceMode.Near);
        }

        #endregion

        #region 检视面板信息

        public override string CompInspectStringExtra()
        {
            StringBuilder sb = new();

            if (!isActive)
            {
                sb.Append("QING_TraitMacroScanner_Inactive".Translate());
                return sb.ToString().TrimEnd();
            }

            // 显示分类特性数量：总量（殖民者 | 奴隶/囚犯）
            sb.Append("QING_TraitMacroScanner_TraitBreakdown".Translate(cachedTraitCount, cachedColonistTraitCount, cachedCaptiveTraitCount));

            // 显示每日产出
            int outputCount = cachedTraitCount / TraitsPerOutput;
            sb.Append("\n");
            sb.Append("QING_TraitMacroScanner_DailyOutput".Translate(outputCount));

            // 显示下次产出时间
            int remaining = TicksUntilNextOutput;
            if (remaining > 0)
            {
                float remainingHours = remaining / 2500f;
                sb.Append("\n");
                sb.Append("QING_TraitMacroScanner_NextOutput".Translate(remainingHours.ToString("F1")));
            }
            else
            {
                sb.Append("\n");
                sb.Append("QING_TraitMacroScanner_Ready".Translate());
            }

            return sb.ToString().TrimEnd();
        }

        #endregion
    }

    /// <summary>
    /// 特性宏扫描站组件属性定义
    /// </summary>
    public class CompProperties_TraitMacroScanner : CompProperties
    {
        public CompProperties_TraitMacroScanner()
        {
            compClass = typeof(Comp_TraitMacroScanner);
        }
    }
}

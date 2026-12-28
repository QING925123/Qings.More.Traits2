using System.Collections.Generic;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// 「水面行走」运行期组件
    ///
    /// 职责：
    ///   1. 向 Harmony 补丁（<see cref="Patches.Patch_水面行走"/>) 暴露只读的生效参数
    ///   2. 对非法配置（waterCellCost &lt;= 0）做一次性回退与警告
    ///
    /// 寻路代价即时读取，宿主状态移除后立即恢复正常寻路。
    /// </summary>
    public class HediffComp_QING_WaterStriding : HediffComp
    {
        /// <summary>组件属性（快捷访问）</summary>
        public HediffCompProperties_QING_WaterStriding Props =>
            (HediffCompProperties_QING_WaterStriding)props;

        /// <summary>
        /// 生效的水格移动代价
        /// 保证 &gt;= 1：原版 PathGrid.CalculatedCostAt 对 0 / 负数有特殊语义
        /// （costWater &lt;= 0 时会额外叠加感知代价），故此处做下限保护
        /// </summary>
        public int WaterCellCost => Mathf.Max(1, Props.waterCellCost);

        /// <summary>水域生效范围</summary>
        public WaterDepthFilter WaterDepthFilter => Props.waterDepthFilter;

        /// <summary>是否免疫「湿身」心情</summary>
        public bool IgnoreSoakingWet => Props.ignoreSoakingWet;

        /// <summary>
        /// 是否走原版 Pawn.WaterCellCost 通道
        ///
        /// 原版 Pawn.WaterCellCost 是 **Pawn 级**属性（不分格子），
        /// 因此只有「任意水域生效」的组件才能安全注入该通道；
        /// 需要区分深浅水的配置改由逐格补丁处理。
        /// </summary>
        public bool UsesVanillaWaterCellCostChannel =>
            Props.waterDepthFilter == WaterDepthFilter.AnyWater;

        /// <summary>
        /// 组件挂载到 Hediff 后检查配置合法性
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);

            QING_WaterStridingRegistry.Rebuild(Pawn);

            if (Props.waterCellCost <= 0)
            {
                LogUtil.Warning(
                    "水面行走",
                    $"waterCellCost 配置为 {Props.waterCellCost}（无效值），已自动回退为 1。" +
                    $"请检查 XML 配置。宿主：{Pawn?.LabelShort ?? "未知"}");
            }
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            QING_WaterStridingRegistry.Rebuild(Pawn);
        }

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            QING_WaterStridingRegistry.Remove(Pawn);
        }

        public override void Notify_PawnKilled()
        {
            base.Notify_PawnKilled();
            QING_WaterStridingRegistry.Remove(Pawn);
        }

        public override void Notify_Spawned()
        {
            base.Notify_Spawned();
            QING_WaterStridingRegistry.Rebuild(Pawn);
        }

        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            base.CompPostTickInterval(ref severityAdjustment, delta);

            if (!Pawn.IsHashIntervalTick(250, delta))
                return;

            QING_WaterStridingRegistry.Rebuild(Pawn);
        }
    }

    /// <summary>
    /// 水面行走注册表（性能门控）：Pawn → 聚合后的水格代价/湿身免疫配置。
    /// 查询只在主线程未命中时扫描 hediffs。组件生命周期回调主动刷新快照。
    /// </summary>
    internal static class QING_WaterStridingRegistry
    {
        private struct Entry
        {
            public int anyCost;      // int.MaxValue 表示无 AnyWater 组件
            public int shallowCost;  // int.MaxValue 表示无浅水组件
            public int deepCost;     // int.MaxValue 表示无深水组件
            public bool anyIgnore;
            public bool shallowIgnore;
            public bool deepIgnore;
        }

        private static readonly object syncRoot = new();
        private static readonly Dictionary<Pawn, Entry> entries = new Dictionary<Pawn, Entry>();
        private static readonly List<Pawn> staleBuffer = new List<Pawn>();
        private const int NoCost = int.MaxValue;
        // 普通角色也会频繁查询寻路代价。弱键保留空结果，又不会延长离场角色的生命周期。
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Pawn, object> emptyEntries = new();
        private static readonly object emptyMarker = new();
        private static readonly Entry emptyEntry = new() { anyCost = NoCost, shallowCost = NoCost, deepCost = NoCost };

        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "WaterStridingRegistry";

            // 只统计需要定期清理的强引用条目。
            public override int ItemCount
            {
                get { lock (syncRoot) return entries.Count; }
            }

            public override CacheScope Scope => CacheScope.GameState;

            public override int ClearPriority => 149;

            public override void Clear()
            {
                ClearAll();
            }
        }

        public static void ClearAll()
        {
            lock (syncRoot)
            {
                entries.Clear();
                emptyEntries.Clear();
                staleBuffer.Clear();
            }
        }

        private static bool TryGetEntry(Pawn pawn, out Entry entry)
        {
            lock (syncRoot)
            {
                // 值类型快照在锁内复制，避免后台查询读到更新了一半的字段。
                if (entries.TryGetValue(pawn, out entry))
                    return true;

                if (emptyEntries.TryGetValue(pawn, out _))
                {
                    entry = emptyEntry;
                    return true;
                }

                // 注册表的锁无法保护游戏自己的 hediffs / comps 列表。
                if (!UnityData.IsInMainThread)
                    return false;

                return RebuildLocked(pawn, out entry);
            }
        }

        public static bool TryGetCellCost(Pawn pawn, TerrainDef terrain, out int? cost)
        {
            cost = null;
            if (pawn == null || !TryGetEntry(pawn, out Entry e))
                return false;

            if (terrain == null)
            {
                if (e.anyCost != NoCost)
                    cost = e.anyCost;
                return true;
            }

            bool deep = terrain.passability == Traversability.Impassable;
            int best = e.anyCost;
            int filterCost = deep ? e.deepCost : e.shallowCost;
            if (filterCost < best)
                best = filterCost;

            if (best != NoCost)
                cost = best;
            return true;
        }

        public static bool TryShouldIgnoreSoakingWet(Pawn pawn, TerrainDef terrain, out bool result)
        {
            result = false;
            if (pawn == null || terrain == null || !TryGetEntry(pawn, out Entry e))
                return false;

            result = terrain.passability == Traversability.Impassable
                ? (e.anyIgnore || e.deepIgnore)
                : (e.anyIgnore || e.shallowIgnore);
            return true;
        }

        public static void Rebuild(Pawn pawn)
        {
            if (pawn == null)
                return;

            lock (syncRoot)
                RebuildLocked(pawn, out _);
        }

        private static bool RebuildLocked(Pawn pawn, out Entry e)
        {
            e = emptyEntry;
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                entries.Remove(pawn);
                emptyEntries.Remove(pawn);
                return false;
            }

            bool found = false;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is not HediffWithComps hediff || TraitSilence.Suppresses(hediff))
                    continue;

                var comps = hediff.comps;
                if (comps == null)
                    continue;

                for (int j = 0; j < comps.Count; j++)
                {
                    if (comps[j] is not HediffComp_QING_WaterStriding striding)
                        continue;

                    found = true;
                    int cost = striding.WaterCellCost;
                    bool ignore = striding.IgnoreSoakingWet;

                    switch (striding.WaterDepthFilter)
                    {
                        case WaterDepthFilter.ShallowOnly:
                            if (cost < e.shallowCost) e.shallowCost = cost;
                            if (ignore) e.shallowIgnore = true;
                            break;
                        case WaterDepthFilter.DeepOnly:
                            if (cost < e.deepCost) e.deepCost = cost;
                            if (ignore) e.deepIgnore = true;
                            break;
                        default:
                            if (cost < e.anyCost) e.anyCost = cost;
                            if (ignore) e.anyIgnore = true;
                            break;
                    }
                }
            }

            // 添加、移除或静默切换后，正负快照必须互斥。
            if (found)
            {
                emptyEntries.Remove(pawn);
                entries[pawn] = e;
            }
            else
            {
                entries.Remove(pawn);
                emptyEntries.AddOrUpdate(pawn, emptyMarker);
            }
            return true;
        }

        public static void Remove(Pawn pawn)
        {
            if (pawn == null)
                return;

            lock (syncRoot)
            {
                entries.Remove(pawn);
                emptyEntries.Remove(pawn);
            }
        }

        public static void PruneStaleEntries()
        {
            lock (syncRoot)
            {
                if (entries.Count == 0)
                    return;

                staleBuffer.Clear();
                foreach (KeyValuePair<Pawn, Entry> pair in entries)
                {
                    Pawn pawn = pair.Key;
                    if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.health == null)
                        staleBuffer.Add(pawn);
                }

                for (int i = 0; i < staleBuffer.Count; i++)
                    entries.Remove(staleBuffer[i]);
                staleBuffer.Clear();
            }
        }
    }
}

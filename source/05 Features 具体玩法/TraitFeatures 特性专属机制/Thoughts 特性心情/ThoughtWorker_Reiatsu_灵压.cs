using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace QING_Traits
{
    public class ThoughtWorker_Reiatsu : ThoughtWorker
    {
        internal const string TraitName = "QING_LY";

        // 弱键避免静态索引将旧地图及其角色保留到下一局；同一地图复用列表容量。
        private static readonly ConditionalWeakTable<Map, MapIndex> indices = new();

        private const int CacheIntervalTicks = 60;

        private sealed class MapIndex
        {
            internal readonly List<Pawn> Candidates = [];
            internal int Tick = -1;
            internal bool Dirty;
            internal bool VanillaHostility;
        }

        // 事件可能先于下一个游戏刻到达（尤其是暂停时）。仅标脏，不在事件处理期间扫描地图。
        internal static void Invalidate(Map map)
        {
            if (map == null) return;
            emptyMap.Clear();
            if (indices.TryGetValue(map, out var index))
            {
                index.Dirty = true;
                PerfMonitor.Add(PerfCounter.ReiatsuDirty);
            }
        }

        private static TraitDef reiatsuDef;

        private static readonly System.Reflection.MethodInfo hostilityMethod =
            ((System.Func<Thing, Thing, bool>)GenHostility.HostileTo).Method;

        private static MapIndex GetIndex(Map map)
        {
            using var sample = PerfMonitor.Measure(PerfModule.ReiatsuIndex);
            var index = indices.GetValue(map, static _ => new MapIndex());
            int tick = GenTicks.TicksGame;
            // 正常由特性/生成事件立即标脏；60t 到期兜底其他模组绕过事件系统的修改。
            if (!index.Dirty && index.Tick >= 0 && tick >= index.Tick && tick - index.Tick < CacheIntervalTicks)
            {
                PerfMonitor.Add(PerfCounter.ReiatsuHits);
                return index;
            }

            var pawns = map.mapPawns.AllPawnsSpawned;
            index.Dirty = false;
            index.Candidates.Clear();
            for (int i = 0; i < pawns.Count; i++)
            {
                var other = pawns[i];
                var traits = other?.story?.traits?.allTraits;
                if (traits == null || other.RaceProps?.Humanlike != true) continue;

                // 所有派系均参与。保留被抑制的特性，查询时再判断是否有效，
                // 避免同一刻解除抑制后因不在索引中而漏判；同一角色最多加入一次。
                for (int t = 0; t < traits.Count; t++)
                {
                    if (traits[t] is not { } trait || trait.def?.defName != TraitName) continue;
                    reiatsuDef = trait.def;
                    index.Candidates.Add(other);
                    break;
                }
            }
            index.Tick = tick;
            if (index.Candidates.Count == 0) emptyMap.Remember(map, tick, MapTraitCache.RosterRevision);
            PerfMonitor.Add(PerfCounter.ReiatsuRebuilds);
            // 随索引刷新检查补丁。其他模组可能实现单向敌对，此时保留原双向检查。
            index.VanillaHostility = index.Candidates.Count != 0 &&
                HarmonyLib.Harmony.GetPatchInfo(hostilityMethod) == null;
            return index;
        }

        private static MapTraitCache.EmptyMap emptyMap;

        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 灵压增删由 Invalidate 显式唤醒，其他特性变动无需反复访问弱键表。
            if (emptyMap.Skip(p?.Map, MapTraitCache.RosterRevision)) return ThoughtState.Inactive;
            using var sample = QING_Traits.PerfMonitor.Measure(QING_Traits.PerfModule.Reiatsu);
            if (p == null || !p.Spawned || p.Dead || p.needs?.mood == null)
                return ThoughtState.Inactive;

            var map = p.MapHeld;
            if (map?.mapPawns == null) return ThoughtState.Inactive;

            int enemyReiatsuCount = 0;
            int allyReiatsuCount = 0;
            var index = GetIndex(map);
            var candidates = index.Candidates;
            if (candidates.Count == 0)
            {
                PerfMonitor.Add(PerfCounter.AbsentTrait);
                return ThoughtState.Inactive;
            }
            int visited = 0;
            for (; visited < candidates.Count; visited++)
            {
                var other = candidates[visited];
                // 离图、死亡、特性有效性和双向敌对关系均实时判断，不缓存思想结果。
                if (other == null || other == p || other.Dead || !other.Spawned || other.Map != map ||
                    other.story?.traits?.HasTrait(reiatsuDef) != true) continue;

                if (other.HostileTo(p))
                    enemyReiatsuCount++;
                // 原版对同阵营普通角色的判定已检查双方的精神状态、捕食、越狱和叛乱。
                // 只在第一次判定为非敌对后省略对称调用，不缓存结果。异变尸保留方向性。
                else if ((!index.VanillaHostility || p.Faction == null || p.Faction != other.Faction ||
                          p.IsShambler || other.IsShambler) && p.HostileTo(other))
                    allyReiatsuCount++;

                // 任一方向达到三层，后续候选不可能改变最终阶段。计入本次检查后提前退出。
                if (enemyReiatsuCount >= 3 || allyReiatsuCount >= 3)
                {
                    QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.ReiatsuCandidates, visited + 1);
                    return ThoughtState.ActiveAtStage(2);
                }
            }
            QING_Traits.PerfMonitor.Add(QING_Traits.PerfCounter.ReiatsuCandidates, visited);

            // 取最大值确定最终效果阶段
            int finalStage = System.Math.Max(enemyReiatsuCount, allyReiatsuCount) - 1;
            return finalStage >= 0 ?
                ThoughtState.ActiveAtStage(finalStage) :
                ThoughtState.Inactive;
        }
    }
}

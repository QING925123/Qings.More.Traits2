using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>按原有来源顺序授予元气记忆，仅合并当前地图本轮已经成功的刷新。</summary>
    public class GameComponent_YQ_元气管理器 : GameComponent
    {
        private const float AURA_RANGE = 5f;
        private ThoughtDef vitalityAuraDef;
        private readonly List<Pawn> relevantPawnsBuffer = [];
        private bool bufferInUse;
        private bool canMerge;

        public GameComponent_YQ_元气管理器(Game game) { }

        /// <summary>每局初始化时核对记忆回调。未知补丁可能依赖每个来源，检测失败也保留逐次授予。</summary>
        public override void FinalizeInit()
        {
            canMerge = false;
            try
            {
                canMerge = HasKnownMemoryPipeline();
            }
            catch (Exception ex)
            {
                LogUtil.ErrorOnce($"元气光环兼容检查失败，已保留逐来源授予：{ex}", 987654322);
            }
        }

        private static bool HasKnownMemoryPipeline()
        {
            MethodBase[] methods =
            [
                AccessTools.Method(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory), [typeof(ThoughtDef), typeof(Pawn), typeof(Precept)]),
                AccessTools.Method(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.TryGainMemory), [typeof(Thought_Memory), typeof(Pawn)]),
                AccessTools.Method(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.GetFirstMemoryOfDef)),
                AccessTools.Method(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.NumMemoriesInGroup)),
                AccessTools.Method(typeof(MemoryThoughtHandler), nameof(MemoryThoughtHandler.OldestMemoryInGroup)),
                AccessTools.Method(typeof(ThoughtMaker), nameof(ThoughtMaker.MakeThought), [typeof(ThoughtDef), typeof(Precept)]),
                AccessTools.Method(typeof(ThoughtUtility), nameof(ThoughtUtility.CanGetThought)),
                AccessTools.Method(typeof(Thought), nameof(Thought.GroupsWith)),
                AccessTools.Method(typeof(Thought_Memory), nameof(Thought_Memory.GroupsWith)),
                AccessTools.PropertyGetter(typeof(Thought_Memory), nameof(Thought_Memory.LabelCap)),
                AccessTools.Method(typeof(Thought_Memory), nameof(Thought_Memory.TryMergeWithExistingMemory)),
                AccessTools.Method(typeof(Thought_Memory), nameof(Thought_Memory.Renew)),
                AccessTools.Method(typeof(Thought_Memory), nameof(Thought_Memory.Notify_NewThoughtInGroupAdded))
            ];
            foreach (var method in methods)
            {
                if (method == null) return false;
                var info = Harmony.GetPatchInfo(method);
                if (info == null) continue;
                if (info.Transpilers.Count + info.Finalizers.Count + info.InnerPrefixes.Count +
                    info.InnerPostfixes.Count + info.InnerFinalizers.Count != 0) return false;
                foreach (var patch in info.Prefixes)
                    if (patch.PatchMethod.DeclaringType != typeof(Patches.Patch_特性心情统一修正.MemoryThoughtHandler_TryGainMemory_ImmunityPatch))
                        return false;
                foreach (var patch in info.Postfixes)
                    if (patch.PatchMethod.DeclaringType != typeof(Patches.Patch_特性心情统一修正.MemoryThoughtHandler_TryGainMemory_DurationPatch) &&
                        patch.PatchMethod.DeclaringType != typeof(EventSystem.PatchManager_EventTriggerNodes.NodePatch_MechThreatDefeated))
                        return false;
            }
            return true;
        }

        // 不同来源能合并的前提是标签固定、普通单层记忆且无连带效果。每轮复核当前 Def。
        private static bool IsSimpleAura(ThoughtDef def) =>
            def.ThoughtClass == typeof(Thought_Memory) && def.workerClass == null &&
            def.stackLimit == 1 && def.stackLimitForSameOtherPawn < 0 && !def.stagesStack &&
            def.thoughtToMake == null && def.nextThought == null && def.replaceThoughts == null &&
            def.stages is [{ label: { Length: > 0 } label }] && !label.Contains('{') && !label.Contains('}');

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每250tick调用
        /// 替代原来的 GameComponentTick
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_YQ_元气管理器>()?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑
        /// </summary>
        private void DoTickInternal()
        {
            if (Current.Game == null || Find.TickManager == null)
                return;

            if (!PeriodicHolders.HasVitality()) return;
            if (vitalityAuraDef == null)
            {
                vitalityAuraDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("QING_YQ_VitalityAura");
                if (vitalityAuraDef == null)
                    return;
            }

            CheckAllMapsForVitalityAura();
        }

        #region 核心逻辑

        private void CheckAllMapsForVitalityAura()
        {
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map == null) continue;

                CheckMapForVitalityAura(map);
            }
        }

        private void CheckMapForVitalityAura(Map map)
        {
            // 两批来源共用本轮快照。嵌套回调不得清空或修改外层的目标名单。
            bool nested = bufferInUse;
            var targets = nested ? new List<Pawn>() : relevantPawnsBuffer;
            bufferInUse = true;
            try
            {
                bool merge = !nested && canMerge && IsSimpleAura(vitalityAuraDef);
                // 只暂存首个来源，找到第二个时仍由首个先授予。单来源无需查询授予前后的记忆。
                Pawn pending = null;
                ApplySources(map.mapPawns.FreeColonistsSpawned, map, targets, merge, ref pending);
                ApplySources(map.mapPawns.PrisonersOfColonySpawned, map, targets, merge, ref pending);
                if (pending != null)
                    ApplyVitalityAuraToNearbyPawns(pending, targets, false);
            }
            finally
            {
                targets.Clear();
                bufferInUse = nested;
            }
        }

        private void ApplySources(IReadOnlyList<Pawn> sources, Map map, List<Pawn> targets, bool merge, ref Pawn pending)
        {
            if (sources == null) return;
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                if (source == null || source.Dead || !source.Spawned || !QING_TraitCache.HasTrait(source, "QING_YQ")) continue;
                // 首个有效来源才填充。已成功的目标置空，不影响原版来源名单及 Count。
                if (targets.Count == 0)
                {
                    Collect(map.mapPawns.FreeColonistsSpawned, targets);
                    Collect(map.mapPawns.PrisonersOfColonySpawned, targets);
                    if (merge)
                    {
                        pending = source;
                        continue;
                    }
                }
                if (pending != null)
                {
                    ApplyVitalityAuraToNearbyPawns(pending, targets, true);
                    pending = null;
                }
                ApplyVitalityAuraToNearbyPawns(source, targets, merge);
            }
        }

        private static void Collect(IReadOnlyList<Pawn> pawns, List<Pawn> targets)
        {
            if (pawns == null) return;
            for (int i = 0; i < pawns.Count; i++)
                targets.Add(pawns[i]);
        }

        private void ApplyVitalityAuraToNearbyPawns(Pawn source, List<Pawn> relevantPawns, bool merge)
        {
            IntVec3 centerPos = source.Position;
            float rangeSquared = AURA_RANGE * AURA_RANGE;

            for (int i = 0; i < relevantPawns.Count; i++)
            {
                Pawn otherPawn = relevantPawns[i];

                if (otherPawn == null || otherPawn == source)
                    continue;

                if (otherPawn.Dead || !otherPawn.Spawned)
                    continue;

                if ((otherPawn.Position - centerPos).LengthHorizontalSquared > rangeSquared)
                    continue;

                if (TryGiveOrRefreshVitalityMemory(otherPawn, source, merge))
                    relevantPawns[i] = null;
            }
        }

        private bool TryGiveOrRefreshVitalityMemory(Pawn target, Pawn source, bool merge)
        {
            try
            {
                var memories = target.needs?.mood?.thoughts?.memories;
                if (memories == null) return false;
                if (!merge)
                {
                    memories.TryGainMemory(vitalityAuraDef, source);
                    return false;
                }
                var before = memories.GetFirstMemoryOfDef(vitalityAuraDef);
                var previousSource = before?.otherPawn;
                int age = before?.age ?? 0;
                // 保留原版免疫、时长修正及气泡。TryGainMemory 没有成功返回值。
                memories.TryGainMemory(vitalityAuraDef, source);
                var after = memories.GetFirstMemoryOfDef(vitalityAuraDef);
                if (after == null || after.age != 0) return false;
                // 续期只重置年龄，保留首次授予者。原本已为零或无法确认成功时允许下一来源重试。
                return before == null ? after.otherPawn == source :
                    age > 0 && after == before && previousSource != null && after.otherPawn == previousSource;
            }
            catch (Exception ex)
            {
                LogUtil.ErrorOnce($"元气光环应用失败: {ex}", 987654321);
                return false;
            }
        }

        #endregion
    }

    // 无持有者时共享休眠判断。只判断特性存在，不缓存阵营、压制或存活状态。
    internal static class PeriodicHolders
    {
        private static int version, scannedAt;
        private static bool ready, vitality, trauma;
        internal static void Reset() => ready = false;
        internal static bool HasVitality() { Refresh(); return vitality; }
        internal static bool HasTrauma() { Refresh(); return trauma; }

        private static void Refresh()
        {
            int now = GenTicks.TicksGame;
            if (ready && version == MapTraitCache.TraitRevision && (uint)(now - scannedAt) < 2000u) return;
            bool yq = false, panic = false;
            foreach (var map in Find.Maps)
            {
                var pawns = map.mapPawns.AllPawnsSpawned;
                // 大型袭击直接走原有的小范围名单，避免为两个低频任务遍历整波敌人。
                if (pawns.Count > 128) { yq = panic = true; break; }
                for (int i = 0; i < pawns.Count && !(yq && panic); i++)
                {
                    var traits = pawns[i].story?.traits?.allTraits;
                    if (traits == null) continue;
                    for (int j = 0; j < traits.Count; j++)
                    {
                        string id = traits[j]?.def?.defName;
                        if (id == "QING_YQ") yq = true;
                        else if (id == "QING_CSYJ") panic = true;
                    }
                }
            }
            vitality = yq;
            trauma = panic;
            scannedAt = now;
            version = MapTraitCache.TraitRevision;
            ready = true;
        }
    }
}

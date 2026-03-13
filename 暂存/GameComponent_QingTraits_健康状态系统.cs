using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits;

/// <summary>
/// 游戏组件：负责全局特性的逻辑调度、运行时实例管理以及数据持久化
/// </summary>
public class GameComponent_QingTraits : GameComponent
{
    public GameComponent_QingTraits(Game _)
    {
    }
    private List<Pawn> pawns = []; // 记录所有拥有 Qing 特性的小人
    public List<TraitRuntimeInstance> RuntimeInstances { get; set; } = []; // 当前活跃的特性运行实例

    // 引用计数与缓存
    private Dictionary<int, Dictionary<string, int>> traitAbilityCounts = [];

    /// <summary>
    /// 倒计时存储：PawnID -> (状态DefName -> 剩余Ticks)
    /// 用于保证读档后倒计时进度不丢失
    /// </summary>
    public Dictionary<int, Dictionary<string, int>> nextTriggerTicks = [];

    /// <summary>
    /// 击杀记录存储：PawnID -> (状态DefName -> 击杀时的游戏Tick)
    /// </summary>
    public Dictionary<int, Dictionary<string, int>> lastKillTicks = [];

    // 各种心情与地图状态缓存
    private readonly Dictionary<int, int> cachedQXFZStages = [];
    private readonly Dictionary<int, string> cachedQXFZNamer = [];
    private readonly Dictionary<int, bool> cachedLoneWolfStatus = [];

    #region 击杀记录管理
    public int GetLastKillTick(Pawn pawn, HediffDef hediff)
    {
        if (pawn != null && hediff != null && lastKillTicks.TryGetValue(pawn.thingIDNumber, out var dict))
        {
            if (dict.TryGetValue(hediff.defName, out int tick)) return tick;
        }
        return -1;
    }

    public void SetLastKillTick(Pawn pawn, HediffDef hediff, int tick)
    {
        if (pawn == null || hediff == null) return;
        if (!lastKillTicks.TryGetValue(pawn.thingIDNumber, out var dict))
            lastKillTicks[pawn.thingIDNumber] = dict = [];
        dict[hediff.defName] = tick;
    }
    #endregion

    #region 计时器管理接口

    public int GetRemainingTicks(Pawn pawn, HediffDef hediff)
    {
        if (pawn != null && hediff != null && nextTriggerTicks.TryGetValue(pawn.thingIDNumber, out var dict))
        {
            if (dict.TryGetValue(hediff.defName, out int ticks)) return ticks;
        }
        return -1;
    }

    public void SetRemainingTicks(Pawn pawn, HediffDef hediff, int ticks)
    {
        if (pawn == null || hediff == null) return;
        if (!nextTriggerTicks.TryGetValue(pawn.thingIDNumber, out var dict))
            nextTriggerTicks[pawn.thingIDNumber] = dict = [];
        dict[hediff.defName] = ticks;
    }

    public void ClearRemainingTicks(Pawn pawn, HediffDef hediff)
    {
        if (pawn != null && hediff != null && nextTriggerTicks.TryGetValue(pawn.thingIDNumber, out var dict))
            dict.Remove(hediff.defName);
    }
    #endregion

    #region 技能引用计数
    public int IncrementAbilityRefCount(Pawn pawn, AbilityDef ability)
    {
        if (pawn == null || ability == null) return 0;
        if (!traitAbilityCounts.TryGetValue(pawn.thingIDNumber, out var counts))
            traitAbilityCounts[pawn.thingIDNumber] = counts = [];
        counts.TryGetValue(ability.defName, out int current);
        return counts[ability.defName] = current + 1;
    }

    public int DecrementAbilityRefCount(Pawn pawn, AbilityDef ability)
    {
        if (pawn != null && ability != null && traitAbilityCounts.TryGetValue(pawn.thingIDNumber, out var counts) && counts.TryGetValue(ability.defName, out int current))
        {
            int newVal = Math.Max(0, current - 1);
            if (newVal <= 0) counts.Remove(ability.defName); else counts[ability.defName] = newVal;
            if (counts.Count == 0) traitAbilityCounts.Remove(pawn.thingIDNumber);
            return newVal;
        }
        return 0;
    }

    public int GetAbilityRefCount(Pawn pawn, AbilityDef ability) => (pawn != null && ability != null && traitAbilityCounts.TryGetValue(pawn.thingIDNumber, out var counts) && counts.TryGetValue(ability.defName, out int current)) ? current : 0;

    public void ResetAbilityRefCount(Pawn pawn, AbilityDef ability)
    {
        if (pawn != null && ability != null && traitAbilityCounts.TryGetValue(pawn.thingIDNumber, out var counts))
        {
            counts.Remove(ability.defName);
            if (counts.Count == 0) traitAbilityCounts.Remove(pawn.thingIDNumber);
        }
    }
    #endregion

    /// <summary>
    /// 获取情绪辐振阶段（基于地图内最低心情的小人）
    /// </summary>
    public int GetQXFZStage(Map map) => (map != null && cachedQXFZStages.TryGetValue(map.uniqueID, out int stage)) ? stage : -1;
    public string GetQXFZNamer(Map map) => (map != null && cachedQXFZNamer.TryGetValue(map.uniqueID, out string name)) ? name : "Someone";

    /// <summary>
    /// 检查独狼状态
    /// </summary>
    public bool IsPawnAlone(Pawn pawn) => cachedLoneWolfStatus.TryGetValue(pawn.thingIDNumber, out bool alone) && alone;

    public override void GameComponentTick()
    {
        int ticks = GenTicks.TicksGame;
        // 每 3 秒（180刻）处理一次特性健康状态逻辑
        if (ticks % 600 == 0) UpdateHediffLogic();
        // 每 4 秒处理一次心情缓存更新
        if (ticks % 360 == 0) { UpdateQXFZCache(); UpdateLoneWolfCache(); }
    }

    /// <summary>
    /// 更新所有运行中的特性逻辑
    /// </summary>
    private void UpdateHediffLogic()
    {
        for (int i = RuntimeInstances.Count - 1; i >= 0; i--)
        {
            var inst = RuntimeInstances[i];
            // 清理已失效或死亡的小人实例
            if (inst.p == null || inst.p.Destroyed || inst.p.Dead)
            {
                if (inst.p != null) inst.OnPawnDeath();
                RuntimeInstances.RemoveAt(i);
                continue;
            }
            // 仅在小人位于地图上时执行状态赋予逻辑
            if (inst.p.Map != null)
            {
                inst.CheckHediffGive(180);
            }
            else
            {
                // 小人不在地图上（如远行队、被放逐等），清理其施加的光环效果
                // 但保留实例，以便小人返回地图时重新应用效果
                inst.CleanupRadiusEffects();
            }
        }
    }

    public void UpdateQXFZCache()
    {
        cachedQXFZStages.Clear(); cachedQXFZNamer.Clear();
        foreach (var map in Find.Maps)
        {
            var radiatingPawns = map.mapPawns.FreeColonists.Where(c => !c.Dead && !c.Downed && c.story?.traits?.HasTrait(TraitDef.Named("QING_QXFZ")) == true).ToList();
            if (radiatingPawns.Any())
            {
                var lowest = radiatingPawns.OrderBy(p => p.needs?.mood?.CurLevelPercentage ?? 0.5f).First();
                cachedQXFZStages[map.uniqueID] = lowest.InMentalState ? 4 : GetMoodStageIndex(lowest.needs?.mood?.CurLevelPercentage ?? 0.5f);
                cachedQXFZNamer[map.uniqueID] = lowest.LabelShort;
            }
        }
    }

    public void UpdateLoneWolfCache()
    {
        cachedLoneWolfStatus.Clear();
        foreach (var inst in RuntimeInstances)
        {
            if (inst.p == null || inst.p.Dead || inst.p.Map == null || !inst.p.story.traits.HasTrait(TraitDef.Named("QING_DL"))) continue;
            // 判断 15 格范围内是否有其他人类
            bool isAlone = !inst.p.Map.mapPawns.AllPawnsSpawned.Any(other => other != inst.p && other.RaceProps.Humanlike && inst.p.Position.DistanceToSquared(other.Position) <= 225f);
            cachedLoneWolfStatus[inst.p.thingIDNumber] = isAlone;
        }
    }

    private int GetMoodStageIndex(float moodPercent) => moodPercent >= 0.8f ? 0 : moodPercent >= 0.5f ? 1 : moodPercent >= 0.2f ? 2 : 3;

    /// <summary>
    /// 辅助类：用于序列化 Pawn 的倒计时数据
    /// </summary>
    public class PawnTickData : IExposable
    {
        public int pawnId;
        public Dictionary<string, int> ticks = [];

        public void ExposeData()
        {
            Scribe_Values.Look(ref pawnId, "pawnId");
            Scribe_Collections.Look(ref ticks, "ticks", LookMode.Value, LookMode.Value);
        }
    }

    /// <summary>
    /// 辅助类：用于序列化 Pawn 的技能计数数据
    /// </summary>
    public class PawnAbilityCountData : IExposable
    {
        public int pawnId;
        public Dictionary<string, int> counts = [];

        public void ExposeData()
        {
            Scribe_Values.Look(ref pawnId, "pawnId");
            Scribe_Collections.Look(ref counts, "counts", LookMode.Value, LookMode.Value);
        }
    }

    /// <summary>
    /// 数据存读档逻辑
    /// </summary>
    public override void ExposeData()
    {
        base.ExposeData();
        // 保存 Pawn 引用
        Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);

        // 使用 Wrapper 列表来保存复杂字典数据 (修复直接保存 Dictionary 导致的报错)
        List<PawnTickData> tickDataList = null;
        List<PawnAbilityCountData> abilityDataList = null;
        List<PawnTickData> killTickDataList = null;

        if (Scribe.mode == LoadSaveMode.Saving)
        {
            tickDataList = [];
            foreach (var kvp in nextTriggerTicks)
                tickDataList.Add(new PawnTickData { pawnId = kvp.Key, ticks = kvp.Value });

            abilityDataList = [];
            foreach (var kvp in traitAbilityCounts)
                abilityDataList.Add(new PawnAbilityCountData { pawnId = kvp.Key, counts = kvp.Value });

            killTickDataList = [];
            foreach (var kvp in lastKillTicks)
                killTickDataList.Add(new PawnTickData { pawnId = kvp.Key, ticks = kvp.Value });
        }

        Scribe_Collections.Look(ref tickDataList, "nextTriggerTicksData", LookMode.Deep);
        Scribe_Collections.Look(ref abilityDataList, "traitAbilityCountsData", LookMode.Deep);
        Scribe_Collections.Look(ref killTickDataList, "lastKillTicksData", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            nextTriggerTicks ??= [];
            if (tickDataList != null)
            {
                nextTriggerTicks.Clear();
                foreach (var data in tickDataList) nextTriggerTicks[data.pawnId] = data.ticks;
            }

            traitAbilityCounts ??= [];
            if (abilityDataList != null)
            {
                traitAbilityCounts.Clear();
                foreach (var data in abilityDataList) traitAbilityCounts[data.pawnId] = data.counts;
            }

            lastKillTicks ??= [];
            if (killTickDataList != null)
            {
                lastKillTicks.Clear();
                foreach (var data in killTickDataList) lastKillTicks[data.pawnId] = data.ticks;
            }

            // 清理并重新缓存运行时实例
            pawns.RemoveAll(x => x == null || x.Dead || x.Destroyed);
            RuntimeInstances.Clear();
            foreach (var pawn in pawns) CacheQingData(pawn);
        }
    }

    /// <summary>
    /// 将拥有特性的 Pawn 注册并创建运行实例
    /// </summary>
    public void CacheQingData(Pawn pawn)
    {
        if (pawn?.story?.traits == null) return;
        foreach (var trait in pawn.story.traits.allTraits)
        {
            if (!trait.Suppressed && trait.CurrentData is TraitDegreeData_Qing data)
            {
                if (!RuntimeInstances.Any(ri => ri.p == pawn && ri.data == data))
                    RuntimeInstances.Add(new TraitRuntimeInstance(pawn, data));
            }
        }
    }

    /// <summary>
    /// 外部接口：通知组件更新某个 Pawn 的特性数据
    /// </summary>
    public void UpdateQingData(Pawn pawn)
    {
        if (pawn != null && !pawn.Dead && !pawn.Destroyed)
        {
            if (!pawns.Contains(pawn)) pawns.Add(pawn);
            CacheQingData(pawn);
        }
    }

    /// <summary>
    /// 外部接口：通知组件移除某个 Pawn 的特性数据并触发清理
    /// </summary>
    public void RemoveQingData(Pawn pawn, TraitDegreeData_Qing traitData)
    {
        var inst = RuntimeInstances.FirstOrDefault(ri => ri.p == pawn && ri.data == traitData);
        if (inst != null)
        {
            inst.OnPawnDeath();
            RuntimeInstances.Remove(inst);
        }
        if (!RuntimeInstances.Any(ri => ri.p == pawn)) pawns.Remove(pawn);
    }

    /// <summary>
    /// 强制移除某个 Pawn 的所有运行时实例和健康状态（用于角色编辑器）
    /// </summary>
    public void ForceRemoveAllData(Pawn pawn)
    {
        if (pawn == null) return;

        // 移除所有运行时实例
        var instances = RuntimeInstances.Where(ri => ri.p == pawn).ToList();
        foreach (var inst in instances)
        {
            // 强制执行清理（无论是否死亡）
            if (inst.data?.hediffApplications != null)
            {
                foreach (var app in inst.data.hediffApplications)
                {
                    inst.RemoveAllHediffsForApplication(app);
                }
            }
            RuntimeInstances.Remove(inst);
        }

        // 从pawns列表中移除
        pawns.Remove(pawn);
    }
}
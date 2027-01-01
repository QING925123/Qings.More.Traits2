using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 任务记录结构体
    /// 记录单个任务的结果和剩余有效时间
    /// </summary>
    public struct QuestRecord(QuestEndOutcome outcome, int ticksRemaining, string questDefName = "", int moodModifier = 0) : IExposable
    {
        /// <summary>
        /// 任务结果（成功/失败）
        /// </summary>
        public QuestEndOutcome outcome = outcome;

        /// <summary>
        /// 剩余有效时间（Tick数）
        /// </summary>
        public int ticksRemaining = ticksRemaining;

        /// <summary>
        /// 任务定义名称（用于调试和日志）
        /// </summary>
        public string questDefName = questDefName;

        /// <summary>
        /// 心情修正值（正数为奖励，负数为惩罚）
        /// </summary>
        public int moodModifier = moodModifier;

        public void ExposeData()
        {
            Scribe_Values.Look(ref outcome, "outcome");
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", 0);
            Scribe_Values.Look(ref questDefName, "questDefName");
            Scribe_Values.Look(ref moodModifier, "moodModifier", 0);
        }
    }

    /// <summary>只在任务结算时分发。世界拥有个人记录，跨档不缓存静态角色引用。</summary>
    public class GameComponent_QuestTracker(World world) : WorldComponent(world)
    {
        private int totalSuccessCount;
        public int TotalSuccessCount => totalSuccessCount;
        public static GameComponent_QuestTracker GetTracker() => Find.World?.GetComponent<GameComponent_QuestTracker>();
        private List<AdventurerProgress> records = [];
        private readonly Dictionary<Pawn, AdventurerProgress> index = [];
        private List<QuestRecord> legacy;
        internal bool Ready { get; private set; }

        internal AdventurerProgress For(Pawn pawn, int oldWins = 0)
        {
            if (index.TryGetValue(pawn, out var data)) return data;
            data = new AdventurerProgress { owner = pawn, wins = oldWins, legacyWins = oldWins };
            records.Add(data);
            index.Add(pawn, data);
            return data;
        }

        internal void Forget(Pawn pawn)
        {
            if (index.Remove(pawn, out var data)) records.Remove(data);
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            // 读档时 World.FinalizeInit 早于角色交叉引用解析，此时不能按 owner 清理记录。
            if (!fromLoad) InitializeAdventurers();
        }

        internal void InitializeAdventurers()
        {
            index.Clear();
            records.RemoveAll(r => r?.owner == null || r.owner.Destroyed ||
                !AdventurerUtility.Owns(r.owner) || !index.TryAdd(r.owner, r));
            Ready = true;
            foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
                AdventurerUtility.Component(pawn)?.Refresh(this);
        }

        internal void RecordQuest(QuestEndOutcome outcome, string name)
        {
            if (outcome is not (QuestEndOutcome.Success or QuestEndOutcome.Fail)) return;
            bool success = outcome == QuestEndOutcome.Success;
            var thought = DefDatabase<ThoughtDef>.GetNamedSilentFail(success
                ? "QING_Thought_QuestSuccess" : "QING_Thought_QuestFailure");
            var config = AdventurerUtility.Config;
            // 在增加全局计数前迁移旧档，避免本次任务被算两次。
            var seen = new HashSet<Pawn>();
            foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
            {
                if (!seen.Add(pawn) || !AdventurerUtility.Active(pawn)) continue;
                try
                {
                    if (config?.Journal == true)
                    {
                        var comp = AdventurerUtility.Component(pawn);
                        var data = comp?.Progress(this) ?? For(pawn);
                        var promotion = data.Record(config, name, success, Find.TickManager.TicksAbs);
                        comp?.Refresh(this);
                        if (promotion != null && config.showMessage)
                            AdventurerUtility.Announce(pawn, promotion, config);
                    }
                    if (thought != null) pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(thought);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QuestTracker] {pawn}: {ex}");
                }
            }
            if (success) totalSuccessCount++;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref totalSuccessCount, "totalSuccessCount");
            // 仅兼容旧存档。迁移后不再保存不断增长的全局倒计时列表。
            if (Scribe.mode != LoadSaveMode.Saving)
            {
                Scribe_Collections.Look(ref legacy, "questRecords", LookMode.Deep);
                if (Scribe.mode == LoadSaveMode.PostLoadInit)
                {
                    totalSuccessCount = Math.Max(totalSuccessCount,
                        legacy?.Count(r => r.outcome == QuestEndOutcome.Success) ?? 0);
                    legacy = null;
                }
            }
            else
            {
                for (int i = records.Count - 1; i >= 0; i--)
                {
                    var r = records[i];
                    if (r.owner == null || r.owner.Destroyed || !AdventurerUtility.Owns(r.owner))
                    {
                        if (r.owner != null) index.Remove(r.owner);
                        records.RemoveAt(i);
                    }
                }
            }
            Scribe_Collections.Look(ref records, "adventurers", LookMode.Deep);
            records ??= [];
        }
    }
}

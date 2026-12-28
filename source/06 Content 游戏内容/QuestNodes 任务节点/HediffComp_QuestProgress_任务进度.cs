using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>称号状态只投影个人记录。保留旧计数字段以读取旧档和驱动荣耀之路演示。</summary>
public class HediffComp_QuestProgress : HediffComp
{
    private static readonly CachedTexture JournalIcon = new("UI/Commands/AdventurerJournal");

    public HediffCompProperties_QuestProgress Props => (HediffCompProperties_QuestProgress)props;
    private int completedQuestsCount, baselineQuestCount = -1, currentStageIndex = -1;
    private int lastCheckTick = -1;
    private List<AbilityDef> managed = [];
    internal AdventurerProgress Data { get; private set; }
    internal AdventurerStage Current => Props.Journal && Data != null ? Props.Ranks[Props.RankFor(Data.wins)] : null;
    internal bool Available => Props.Journal && Data != null && AdventurerUtility.Active(Pawn) &&
        AdventurerUtility.Component(Pawn) == this;

    internal AdventurerProgress Progress(GameComponent_QuestTracker tracker)
    {
        // 只迁移旧档一次。新角色从零开始，不能从全局历史推算。
        int oldWins = Math.Max(0, completedQuestsCount);
        if (baselineQuestCount >= 0) oldWins = Math.Max(oldWins, tracker.TotalSuccessCount - baselineQuestCount);
        Data = tracker.For(Pawn, oldWins);
        completedQuestsCount = 0;
        baselineQuestCount = -1;
        return Data;
    }

    internal void Refresh(GameComponent_QuestTracker tracker)
    {
        if (!Props.Journal || tracker?.Ready != true || Pawn == null) return;
        if (AdventurerUtility.Owns(Pawn)) Progress(tracker);
        else Data = null;
        if (!AdventurerUtility.Active(Pawn))
        {
            AdventurerAbilityUtility.Sync(Pawn, managed, null);
            parent.Severity = 0.0001f;
            return;
        }
        if (Data == null) return;
        Data.Trim(Props.historyLimit);
        var stage = Current;
        // 严重度为零会被原版移除。第一阶之前使用无属性的第零阶段。
        float severity = Math.Max(0.0001f, stage.minSeverity);
        if (parent.Severity != severity) parent.Severity = severity;
        AdventurerAbilityUtility.Sync(Pawn, managed, stage);
    }

    public override void CompPostPostAdd(DamageInfo? dinfo)
    {
        base.CompPostPostAdd(dinfo);
        if (Props.Journal) Refresh(GameComponent_QuestTracker.GetTracker());
        else UpdateDemo();
    }

    public override void CompPostPostRemoved()
    {
        if (Props.Journal) AdventurerAbilityUtility.Sync(Pawn, managed, null);
        base.CompPostPostRemoved();
    }

    public override void CompPostTick(ref float severityAdjustment)
    {
        if (Props.Journal)
        {
            // 仅处理离图读档后首次恢复，正常升级由任务事件触发。
            if (Data == null && Pawn.IsHashIntervalTick(250) && AdventurerUtility.Active(Pawn))
                Refresh(GameComponent_QuestTracker.GetTracker());
            return;
        }
        if (lastCheckTick < 0 || Find.TickManager.TicksGame - lastCheckTick >= Props.checkIntervalTicks)
            UpdateDemo();
    }

    private void UpdateDemo()
    {
        var tracker = GameComponent_QuestTracker.GetTracker();
        if (tracker == null || Props.stages.Count == 0) return;
        lastCheckTick = Find.TickManager.TicksGame;
        if (baselineQuestCount < 0) baselineQuestCount = Math.Max(0, tracker.TotalSuccessCount - completedQuestsCount);
        completedQuestsCount = Math.Max(0, tracker.TotalSuccessCount - baselineQuestCount);
        int index = Props.stages.FindLastIndex(s => s.minQuests <= completedQuestsCount);
        parent.Severity = index < 0 ? 0.01f : Props.stages[index].severity;
        if (index > currentStageIndex && Props.showMessage)
            Messages.Message(Props.stages[index].message, Pawn, MessageTypeDefOf.PositiveEvent);
        currentStageIndex = index;
    }

    private int Count => Data?.wins ?? completedQuestsCount;
    private int Goal => Props.Journal ? Props.Ranks[^1].threshold : Props.totalQuests;
    public override string CompLabelInBracketsExtra => $"{Math.Min(Count, Goal)}/{Goal}";

    public override string CompTipStringExtra
    {
        get
        {
            string tip = "QING.QuestProgress.CurrentProgress".Translate(Math.Min(Count, Goal), Goal).ToString();
            int next = Props.Journal ? Props.RankFor(Count) + 1 : currentStageIndex + 1;
            if (next < (Props.Journal ? Props.Ranks.Count : Props.stages.Count))
            {
                int target = Props.Journal ? Props.Ranks[next].threshold : Props.stages[next].minQuests;
                tip += "\n" + "QING.QuestProgress.NeededForNextStage".Translate(target - Count).ToString();
            }
            return tip;
        }
    }

    public override IEnumerable<Gizmo> CompGetGizmos()
    {
        if (Find.Selector.SingleSelectedThing != Pawn || !Available) yield break;
        yield return new Command_Action
        {
            defaultLabel = "QING_Adventurer_Journal".Translate(),
            defaultDesc = "QING_Adventurer_Open".Translate(),
            icon = JournalIcon.Texture,
            action = () => Find.WindowStack.Add(new Window_AdventurerJournal(this))
        };
    }

    public override void CompExposeData()
    {
        base.CompExposeData();
        Scribe_Values.Look(ref completedQuestsCount, "completedQuestsCount");
        Scribe_Values.Look(ref baselineQuestCount, "baselineQuestCount", -1);
        Scribe_Values.Look(ref currentStageIndex, "currentStageIndex", -1);
        Scribe_Collections.Look(ref managed, "rankAbilities", LookMode.Def);
        managed ??= [];
    }
}

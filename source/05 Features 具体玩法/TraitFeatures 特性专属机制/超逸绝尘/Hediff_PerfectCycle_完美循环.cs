using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits;

[DefOf]
public static class CycleDefs
{
    public static TraitDef QING_CYJC, QING_KB_UR;
    public static HediffDef QING_PerfectCycle, QING_WholePerson, QING_CycleProtection;
    public static LetterDef QING_CycleLetter;
    static CycleDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(CycleDefs));
}

// 完美循环由 TraitHediffExtension 管理。完整的人独立持有最终奖励，不参与来源清理。
public sealed class Hediff_PerfectCycle : HediffWithComps
{
    private static readonly string[] Modules = ["Food", "Rest", "Comfort", "Outdoors", "Indoors", "Joy", "Beauty"];
    private CycleProgress progress = new();
    internal List<CycleRound> Rounds => progress.Rounds;
    private HediffStage rewards;
    private bool Complete => def != null && def == CycleDefs.QING_WholePerson;
    private bool Active => pawn?.story?.traits?.HasTrait(CycleDefs.QING_CYJC) == true &&
        !pawn.health.hediffSet.HasHediff(CycleDefs.QING_WholePerson);
    public override bool Visible => Complete || Active;
    public override string LabelInBrackets => Complete ? null : $"{Modules.Length - Rounds.Count}/7";
    public override HediffStage CurStage => Complete ? rewards ??= CycleReward.Build(Rounds) : base.CurStage;

    internal static Hediff_PerfectCycle Get(Pawn p) =>
        p?.health?.hediffSet?.GetFirstHediffOfDef(CycleDefs.QING_PerfectCycle) as Hediff_PerfectCycle;

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        if (Complete) return;
        BindProgress();
        pawn.needs?.AddOrRemoveNeedsAsAppropriate();
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        if (!Complete && !pawn.Dead) pawn.needs?.AddOrRemoveNeedsAsAppropriate();
    }

    public override void Notify_Resurrected()
    {
        base.Notify_Resurrected();
        if (!Complete) BindProgress();
    }

    private void BindProgress()
    {
        if (pawn == null || Current.Game?.GetComponent<CycleQueue>() is not { } queue) return;
        progress = queue.Bind(pawn, progress);
        // 加载及重新挂载时不在状态遍历中增删特性。
        if (Rounds.Count == 7) queue.Enqueue(pawn);
    }

    internal static bool Disables(Pawn p, NeedDef need)
    {
        if (need == null || System.Array.IndexOf(Modules, need.defName) < 0 ||
            p?.story?.traits?.HasTrait(CycleDefs.QING_CYJC) != true) return false;
        var state = Get(p);
        if (state == null || !state.Active) return false;
        foreach (var round in state.Rounds)
            if (round.Module == need.defName) return false;
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        // 旧版把记录内嵌在 Hediff。仍可读入，但新档只由组件保存，最终状态继续独立存储。
        if (Complete || Scribe.mode != LoadSaveMode.Saving) progress.ExposeFields();
        if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
        rewards = null;
        if (Complete) return;
        // 旧档没有挂载来源，仅认领该特性专用的状态，供框架以后撤销。
        if (pawn != null) this.TryGetComp<HediffComp_TraitSource>()?.AddSource(pawn, CycleDefs.QING_CYJC);
        BindProgress();
    }

    internal static string ModuleName(string key) => DefDatabase<NeedDef>.GetNamed(key).LabelCap.ToString();

    public override string TipStringExtra
    {
        get
        {
            var text = new StringBuilder();
            if (!Complete)
            {
                foreach (string key in Modules)
                    text.AppendLine((Rounds.Any(x => x.Module == key) ? "× " : "✓ ") + ModuleName(key));
                int left = progress.ReadyTick - Find.TickManager.TicksGame;
                if (left > 0 && Rounds.Count < 7)
                    text.AppendLine("QING_Cycle_Cooldown".Translate(left.ToStringTicksToPeriod()).ToString());
                text.AppendLine("QING_Cycle_Pending".Translate(Rounds.Count(x => x.Choice != null)).ToString());
            }
            foreach (var (reward, count) in CycleReward.Totals(Rounds))
                text.AppendLine(reward.Describe(count));
            return text.ToString().TrimEnd();
        }
    }

    public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
    {
        base.Notify_PawnDied(dinfo, culprit);
        if (Complete || !Active || Rounds.Count >= 7 || Find.TickManager.TicksGame < progress.ReadyTick ||
            pawn.health.hediffSet.HasHediff(StarDefs.QING_StarAvatar)) return;
        Current.Game.GetComponent<CycleQueue>().Enqueue(pawn);
    }

    internal void Rebuild()
    {
        if (!pawn.Dead || !Active || pawn.Discarded || Rounds.Count >= 7 ||
            progress.ReadyTick > Find.TickManager.TicksGame || pawn.Corpse is not { Destroyed: false } corpse) return;
        var caravan = corpse.GetCaravan();
        if (!corpse.SpawnedOrAnyParentSpawned && caravan == null) return;
        if (!ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams {
            restoreMissingParts = true, removeDiedThoughts = true }) || pawn.Dead) return;

        progress.ReadyTick = Find.TickManager.TicksGame + 5 * GenDate.TicksPerDay;
        BindProgress();
        if (caravan != null && !pawn.Spawned && !caravan.Destroyed && !caravan.ContainsPawn(pawn))
            caravan.AddPawn(pawn, true);
        pawn.health.AddHediff(CycleDefs.QING_CycleProtection);
        var round = new CycleRound {
            Module = Modules.Where(m => Rounds.All(r => r.Module != m)).RandomElement(),
            Options = CycleReward.Roll(Rounds, Utilities.ModDetectionUtility.IsVSELoaded)
        };
        Rounds.Add(round);
        pawn.needs.AddOrRemoveNeedsAsAppropriate();
        var restored = pawn.needs.TryGetNeed(DefDatabase<NeedDef>.GetNamed(round.Module));
        if (restored != null) restored.CurLevelPercentage = 1f;
        if (pawn.Faction == Faction.OfPlayer)
            CycleLetter.Send(this, Rounds.Count - 1);
        else
            Choose(Rounds.Count - 1, round.Options.RandomElement());
    }

    internal bool Choose(int index, string key)
    {
        if (Complete || Get(pawn) != this || !progress.Choose(index, key)) return false;
        TryFinish();
        return true;
    }

    private bool finishing;
    internal void TryFinish()
    {
        if (finishing || Complete || pawn.Dead || !Active || Rounds.Count != 7 ||
            Rounds.Any(x => x.Choice == null)) return;
        finishing = true;
        try
        {
            var traits = pawn.story.traits;
            var original = traits.GetTrait(CycleDefs.QING_CYJC);
            if (original == null) return;
            if (!traits.HasTrait(CycleDefs.QING_KB_UR))
                traits.GainTrait(new Trait(CycleDefs.QING_KB_UR));
            if (!traits.HasTrait(CycleDefs.QING_KB_UR)) return;
            var final = (Hediff_PerfectCycle)HediffMaker.MakeHediff(CycleDefs.QING_WholePerson, pawn);
            final.progress = progress;
            final.rewards = CycleReward.Build(Rounds);
            pawn.health.AddHediff(final);
            traits.RemoveTrait(original, true);
            if (Get(pawn) == this) pawn.health.RemoveHediff(this);
            Current.Game.GetComponent<CycleQueue>().Forget(pawn);
            pawn.needs?.AddOrRemoveNeedsAsAppropriate();
        }
        finally { finishing = false; }
    }
}

// 角色引用随存档解析，不依赖姓名、列表顺序或静态缓存。无重构记录时无需单独存档。
internal sealed class CycleProgress : IExposable
{
    internal Pawn Owner;
    internal List<CycleRound> Rounds = [];
    internal int ReadyTick;

    public void ExposeData()
    {
        Scribe_References.Look(ref Owner, "cycleOwner");
        ExposeFields();
    }

    internal void ExposeFields()
    {
        Scribe_Collections.Look(ref Rounds, "cycleRounds", LookMode.Deep);
        Scribe_Values.Look(ref ReadyTick, "cycleReadyTick");
        Rounds ??= [];
    }

    internal bool Choose(int index, string key)
    {
        if (index < 0 || index >= Rounds.Count) return false;
        var round = Rounds[index];
        if (round.Choice != null || !round.Options.Contains(key)) return false;
        round.Choice = key;
        return true;
    }
}

// 死亡通知在生成尸体前后仍有其他回调。等到下一次游戏组件更新再复活，避免在 Kill 栈内销毁尸体。
internal sealed class CycleQueue : GameComponent
{
    private List<Pawn> pending = [];
    private List<CycleProgress> histories = [];

    internal CycleProgress FindHistory(Pawn owner) =>
        owner == null ? null : histories.Find(x => x?.Owner == owner);

    internal CycleProgress Bind(Pawn owner, CycleProgress candidate)
    {
        var saved = FindHistory(owner);
        if (saved != null) return saved;
        if (candidate.Rounds.Count != 0 || candidate.ReadyTick != 0)
        {
            candidate.Owner = owner;
            histories.Add(candidate);
        }
        return candidate;
    }

    internal void Forget(Pawn owner) => histories.RemoveAll(x => x.Owner == owner);

    public CycleQueue(Game game) { }
    internal void Enqueue(Pawn p)
    {
        if (!pending.Contains(p)) pending.Add(p);
    }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref pending, "pendingCycles", LookMode.Reference);
        pending ??= [];
        if (Scribe.mode == LoadSaveMode.Saving)
            histories.RemoveAll(x => x?.Owner == null || x.Owner.Discarded);
        Scribe_Collections.Look(ref histories, "cycleHistories", LookMode.Deep);
        histories ??= [];
    }

    public override void GameComponentTick()
    {
        for (int i = pending.Count - 1; i >= 0; --i)
        {
            var p = pending[i];
            pending.RemoveAt(i);
            if (p == null || p.Discarded) continue;
            var state = Hediff_PerfectCycle.Get(p);
            if (p.Dead) state?.Rebuild();
            else state?.TryFinish();
        }
    }
}

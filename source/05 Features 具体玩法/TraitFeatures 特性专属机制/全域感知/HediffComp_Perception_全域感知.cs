using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits;

public sealed class HediffCompProperties_Perception : HediffCompProperties
{
    public int drainPerSecond = 3, rangedCost = 15, meleeCost = 25;
    public int recoveryDelay = 180, recoveryPercent = 5, cooldownTicks = 15000;
    public HediffCompProperties_Perception() => compClass = typeof(HediffComp_Perception);
}

public sealed class HediffComp_Perception : HediffComp
{
    internal readonly PerceptionReserve Reserve = new();
    internal HediffCompProperties_Perception Config => (HediffCompProperties_Perception)props;
    private Gizmo_Perception panel;
    private int lastFlash = -100;

    private bool HasTrait => Pawn.story?.traits?.HasTrait(PerceptionDefs.Trait) == true;
    internal bool Available => Pawn.Spawned && !Pawn.Dead && !Pawn.Downed && Pawn.Awake()
        && Pawn.IsColonistPlayerControlled && HasTrait;

    public override void CompExposeData()
    {
        Scribe_Values.Look(ref Reserve.charge, "qingPerceptionCharge", -1);
        Scribe_Values.Look(ref Reserve.lastTick, "qingPerceptionTick", -1);
        Scribe_Values.Look(ref Reserve.recoverAt, "qingPerceptionRecover");
        Scribe_Values.Look(ref Reserve.unlockAt, "qingPerceptionUnlock");
        Scribe_Values.Look(ref Reserve.active, "qingPerceptionActive");
    }

    public override IEnumerable<Gizmo> CompGetGizmos()
    {
        if (Pawn.IsColonistPlayerControlled && HasTrait && Find.Selector.SingleSelectedThing == Pawn)
            yield return panel ??= new Gizmo_Perception(this);
    }

    public override void CompPostTick(ref float severityAdjustment)
    {
        if (Reserve.active) Sync();
    }

    public override void CompPostTickInterval(ref float severityAdjustment, int delta)
    {
        if (Reserve.lastTick != Find.TickManager.TicksGame) Sync();
    }

    public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
    {
        if (Reserve.active) Stop(Find.TickManager.TicksGame);
    }

    private void Stop(int now)
    {
        Reserve.Stop(now, Config.recoveryDelay);
        parent.Severity = 1f;
    }

    // 在点击和命中前也结算到当前刻，避免同一刻多发子弹重复扣除维持费。
    private void Sync()
    {
        int now = Find.TickManager.TicksGame;
        if (Reserve.active && !Available) Stop(now);
        float level = Pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness);
        int max = (int)Math.Clamp(Math.Round(level * 100d), 0, int.MaxValue / PerceptionReserve.Units);
        var p = Config;
        if (Reserve.Advance(now, max, p.drainPerSecond, p.recoveryPercent, p.recoveryDelay, p.cooldownTicks))
            Exhaust();
        else if (!Reserve.active && parent.CurStageIndex > 0)
            parent.Severity = 1f;
    }

    internal void Toggle()
    {
        Sync();
        int now = Find.TickManager.TicksGame;
        if (Reserve.active) Stop(now);
        else if (Available && Reserve.charge > 0 && !Reserve.Locked(now))
        {
            Reserve.active = true;
            parent.Severity = 2f;
            Flash(1.4f);
        }
    }

    internal bool Dodge(bool melee)
    {
        if (!Reserve.active) return false;
        Sync();
        if (!Reserve.active) return false;
        int now = Find.TickManager.TicksGame;
        int cost = melee ? Config.meleeCost : Config.rangedCost;
        if (Reserve.Spend(now, cost * PerceptionReserve.Units, Config.recoveryDelay, Config.cooldownTicks))
            Exhaust();
        else if (now - lastFlash >= 8)
            Flash(melee ? 0.85f : 0.55f);
        return true;
    }

    private void Flash(float size)
    {
        lastFlash = Find.TickManager.TicksGame;
        if (Pawn.Spawned && !Pawn.Position.Fogged(Pawn.Map) && !Pawn.IsPsychologicallyInvisible())
            FleckMaker.Static(Pawn.DrawPos, Pawn.Map, PerceptionDefs.Spark, size);
    }

    private void Exhaust()
    {
        parent.Severity = 1f;
        var weak = Pawn.health.hediffSet.GetFirstHediffOfDef(PerceptionDefs.Weak);
        if (weak == null)
        {
            weak = HediffMaker.MakeHediff(PerceptionDefs.Weak, Pawn);
            weak.TryGetComp<HediffComp_Disappears>().ticksToDisappear = Config.cooldownTicks;
            Pawn.health.AddHediff(weak);
        }
        else if (weak.TryGetComp<HediffComp_Disappears>() is { } timer)
            timer.ticksToDisappear = Math.Max(timer.ticksToDisappear, Config.cooldownTicks);
        Flash(1.8f);
    }
}

[StaticConstructorOnStartup]
internal static class PerceptionDefs
{
    internal static readonly TraitDef Trait = DefDatabase<TraitDef>.GetNamed("QING_QYGZ");
    internal static readonly HediffDef Base = DefDatabase<HediffDef>.GetNamed("Global_Perception");
    internal static readonly HediffDef Weak = DefDatabase<HediffDef>.GetNamed("QING_Hediff_Weak");
    internal static readonly FleckDef Spark = DefDatabase<FleckDef>.GetNamed("QING_Fleck_StarDust");
}

using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>使用共鸣中的人格取代原版对永久绑定武器的查询。</summary>
public sealed class ThoughtWorker_SoulWhisper : ThoughtWorker
{
    protected override ThoughtState CurrentStateInternal(Pawn p) =>
        SoulforgerUtility.Current(p)?.Entry?.Persona.bondedThought != null;
}

public sealed class Thought_SoulWhisper : Thought_Situational
{
    private Hediff_SoulResonance Resonance => SoulforgerUtility.Current(pawn);
    protected override float BaseMoodOffset => Resonance?.Entry?.Persona.bondedThought?.stages[0].baseMoodEffect ?? 0f;
    public override string LabelCap => Resonance is { Weapon: { } weapon, Entry: { } entry }
        ? "QING_Soulforger_Whisper".Translate(weapon.LabelCap, entry.Persona.LabelCap).ToString()
        : base.LabelCap;
    public override string Description => Resonance?.Entry?.Persona.description ?? base.Description;
}

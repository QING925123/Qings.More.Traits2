using RimWorld;
using Verse;

namespace QING_Traits;

public sealed class HediffCompProperties_FatalAvoidance : HediffCompProperties
{
    public HediffCompProperties_FatalAvoidance() => compClass = typeof(HediffComp_FatalAvoidance);
}

// 存档只靠状态是否存在表示一次机会。consumed 仅防止嵌套伤害重复使用同一实例。
public sealed class HediffComp_FatalAvoidance : HediffComp
{
    private bool consumed;

    internal static HediffComp_FatalAvoidance Capture(Pawn pawn)
    {
        var effect = pawn?.health?.hediffSet?.GetFirstHediffOfDef(QING_TraitsDefOf.Hediff_Electronic_FatalAvoidance);
        return effect == null || TraitSilence.Suppresses(effect)
            ? null : effect.TryGetComp<HediffComp_FatalAvoidance>();
    }

    internal void TryAbsorb(Pawn pawn, ref DamageInfo dinfo, ref bool absorbed)
    {
        if (consumed || absorbed || dinfo.Amount <= 0f || !float.IsFinite(dinfo.Amount) ||
            dinfo.Def == null || dinfo.Def == DamageDefOf.SurgicalCut ||
            !dinfo.Def.harmsHealth || !dinfo.Def.ExternalViolenceFor(pawn)) return;

        var current = Capture(pawn);
        if (current == null) return;
        consumed = true;
        dinfo.SetAmount(0f);
        absorbed = true;
        // 刃舞或星屑可能在本击中替换状态，只移除进入结算时持有的那一次。
        if (current == this) pawn.health.RemoveHediff(parent);
    }
}

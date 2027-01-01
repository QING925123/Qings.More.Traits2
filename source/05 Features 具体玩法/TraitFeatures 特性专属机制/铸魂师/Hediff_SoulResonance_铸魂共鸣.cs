using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>武器和人格只保存在本次共鸣上，读档后按实际装备重建，不序列化外部模组的 Def。</summary>
public sealed class Hediff_SoulResonance : Hediff
{
    internal ThingWithComps Weapon;
    internal SoulforgerPersonaPool.Entry Entry;

    // 只在加载交叉引用完成后重建阶段。覆盖未登记到地图或世界角色集合的容器内角色。
    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.PostLoadInit && ModsConfig.RoyaltyActive &&
            pawn?.equipment?.Primary is { } primary && primary.def.IsMeleeWeapon &&
            pawn.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamedSilentFail("QING_ZHS")) == true)
        {
            Weapon = primary;
            Entry = SoulforgerPersonaPool.Choose(pawn, primary);
            pawn.health.hediffSet.DirtyCache();
        }
    }

    public override HediffStage CurStage => Entry?.Stage ?? base.CurStage;
    public override string LabelBase => Entry == null ? base.LabelBase :
        "QING_Soulforger_Label".Translate(base.LabelBase, Entry.Persona.LabelCap).ToString();

    public override string TipStringExtra
    {
        get
        {
            if (Entry == null || Weapon == null) return base.TipStringExtra;
            var d = Entry.Persona;
            string effect = d.description;
            if (d.defName == "HungerMaker") effect = "QING_Soulforger_Hunger".Translate().ToString();
            else if (d.bondedThought != null)
                effect = "QING_Soulforger_Mood".Translate(d.bondedThought.stages[0].baseMoodEffect.ToString("+0.##;-0.##;0")).ToString();
            return "QING_Soulforger_Tip".Translate(Weapon.LabelCap, d.LabelCap, effect).ToString();
        }
    }

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        DirtyMood();
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        DirtyMood();
    }

    private void DirtyMood() => pawn.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();

    // 只响应当前武器的致命伤。已获得的精神力和原版击杀记忆沿用原有寿命。
    public override void Notify_KilledPawn(Pawn victim, DamageInfo? dinfo)
    {
        base.Notify_KilledPawn(victim, dinfo);
        if (Entry == null || Weapon == null || pawn.equipment?.Primary != Weapon ||
            dinfo is not { } hit || hit.Instigator != pawn || hit.Weapon != Weapon.def) return;
        var d = Entry.Persona;
        if (d.killThought != null || d.workerClass == typeof(WeaponTraitWorker_PsyfocusOnKill))
            d.Worker.Notify_KilledPawn(pawn);
    }
}

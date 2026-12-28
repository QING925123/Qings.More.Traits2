using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

public sealed class Ability_ToggleMode : Ability
{
    public Ability_ToggleMode() { }
    public Ability_ToggleMode(Pawn pawn) : base(pawn) { }
    public Ability_ToggleMode(Pawn pawn, AbilityDef def) : base(pawn, def) { }

    private bool IsDrill => def == QING_TraitsDefOf.QING_HighPressureDrill;
    private bool HasTrait => pawn.story?.traits?.HasTrait(
        IsDrill ? QING_TraitsDefOf.QING_GYYJ : QING_TraitsDefOf.QING_PCC) == true;

    // 钻掘状态随健康系统存档，冲击波只需要一个开关。两者的冷却均由原版 Ability 保存。
    private bool shockwave;
    private Hediff MiningEffect => pawn.health.hediffSet.GetFirstHediffOfDef(QING_TraitsDefOf.QING_HighPressureMining);
    private bool Enabled => IsDrill ? MiningEffect != null : shockwave;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref shockwave, "qingShockwave", false);
    }

    // 原版 GetAbility 会解引用列表里的空项，旧存档修复前也要允许普通攻击和采矿。
    internal static Ability_ToggleMode FindMode(Pawn pawn, AbilityDef mode)
    {
        var abilities = pawn.abilities?.abilities;
        if (abilities == null) return null;
        foreach (var ability in abilities)
            if (ability is Ability_ToggleMode toggle && toggle.def == mode)
                return toggle;
        return null;
    }

    internal static bool IsActive(Pawn pawn, AbilityDef mode) =>
        FindMode(pawn, mode) is { HasTrait: true, Enabled: true };

    public override IEnumerable<Command> GetGizmos()
    {
        if (!pawn.Spawned || pawn.DeadOrDowned || !HasTrait) yield break;
        var command = new Command_Toggle
        {
            defaultLabel = def.LabelCap.ToString(),
            defaultDesc = def.description,
            icon = def.uiIcon,
            Order = def.uiOrder,
            isActive = () => Enabled,
            toggleAction = Toggle
        };
        if (!Enabled && CooldownTicksRemaining > 0)
            command.Disable("AbilityOnCooldown".Translate(CooldownTicksRemaining.ToStringTicksToPeriod()).ToString());
        yield return command;
    }

    private void Toggle()
    {
        if (!HasTrait || pawn.DeadOrDowned || !pawn.Spawned) return;
        bool closing = Enabled;
        if (!closing && CooldownTicksRemaining > 0) return;

        if (!IsDrill)
            shockwave = !closing;
        else if (closing)
            pawn.health.RemoveHediff(MiningEffect);
        else
            pawn.health.AddHediff(QING_TraitsDefOf.QING_HighPressureMining);

        if (closing) StartCooldown(def.cooldownTicksRange.min);
        if (Enabled != closing) AbilityAudio.Play(this, pawn, !closing);
    }
}

// 移除或压制特性、丢失技能后，清除不再有来源的采矿倍率。
public sealed class Hediff_HighPressureMining : Hediff
{
    public override bool ShouldRemove => base.ShouldRemove
        || pawn.story?.traits?.HasTrait(QING_TraitsDefOf.QING_GYYJ) != true
        || Ability_ToggleMode.FindMode(pawn, QING_TraitsDefOf.QING_HighPressureDrill) == null;
}

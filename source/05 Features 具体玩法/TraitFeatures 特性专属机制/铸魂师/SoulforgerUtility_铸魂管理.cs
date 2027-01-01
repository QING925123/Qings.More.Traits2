#nullable enable
using RimWorld;
using Verse;

namespace QING_Traits;

internal static class SoulforgerUtility
{
    private static readonly TraitDef? Trait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_ZHS");
    private static readonly HediffDef? Resonance = DefDatabase<HediffDef>.GetNamedSilentFail("QING_SoulResonance");

    internal static Hediff_SoulResonance? Current(Pawn pawn) =>
        Resonance == null ? null : pawn.health?.hediffSet.GetFirstHediffOfDef(Resonance) as Hediff_SoulResonance;

    // 加载期间装备引用尚不完整，由进入游戏后的既有角色登记流程校验。
    internal static void Refresh(Pawn pawn)
    {
        if (!ModsConfig.RoyaltyActive || Trait == null || Resonance == null || pawn?.health == null ||
            pawn.Destroyed || Scribe.mode != LoadSaveMode.Inactive) return;
        var current = Current(pawn);
        var weapon = pawn.equipment?.Primary;
        if (weapon == null || weapon.Destroyed || !weapon.def.IsMeleeWeapon || pawn.Dead ||
            pawn.story?.traits?.HasTrait(Trait) != true || TraitSilence.Covers(pawn))
        {
            if (current != null) pawn.health.RemoveHediff(current);
            return;
        }

        if (current?.Weapon == weapon && current.Entry != null) return;
        var entry = SoulforgerPersonaPool.Choose(pawn, weapon);
        // 读档时状态已存在，先原位恢复阶段再刷新健康缓存。先移除再添加会短暂失去
        // 无痛，导致本应能站立的角色在读档时因疼痛休克丢下武器。
        if (current != null && entry != null)
        {
            current.Weapon = weapon;
            current.Entry = entry;
            pawn.health.Notify_HediffChanged(current);
            pawn.needs?.mood?.thoughts?.situational?.Notify_SituationalThoughtsDirty();
            return;
        }
        if (current != null) pawn.health.RemoveHediff(current);
        if (entry == null || pawn.Dead || pawn.equipment?.Primary != weapon || Current(pawn) != null) return;
        var effect = (Hediff_SoulResonance)HediffMaker.MakeHediff(Resonance, pawn);
        effect.Weapon = weapon;
        effect.Entry = entry;
        pawn.health.AddHediff(effect);
    }
}

using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

public sealed class Ability_Crawl : Ability
{
    private bool enabled;

    public Ability_Crawl() { }
    public Ability_Crawl(Pawn pawn) : base(pawn) { }
    public Ability_Crawl(Pawn pawn, AbilityDef def) : base(pawn, def) { }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref enabled, "qingCrawlEnabled", false);
    }

    // 开关只记录意愿。倒地、卧床、游泳或被搬运期间由原版接管。
    internal static bool Active(Pawn pawn)
    {
        // 并行绘制只读常驻技能列表，跳过旧档修复前可能存在的空项。
        var abilities = pawn.abilities?.abilities;
        if (abilities == null) return false;
        for (int i = 0; i < abilities.Count; i++)
        {
            if (abilities[i] is Ability_Crawl { enabled: true })
                return pawn.Spawned && !pawn.DeadOrDowned && !pawn.Swimming
                    && pawn.GetPosture() == PawnPosture.Standing
                    && pawn.story?.traits?.HasTrait(QING_TraitsDefOf.QING_XXYW) == true;
        }
        return false;
    }

    public override IEnumerable<Command> GetGizmos()
    {
        if (!pawn.Spawned || pawn.DeadOrDowned ||
            pawn.story?.traits?.HasTrait(QING_TraitsDefOf.QING_XXYW) != true)
            yield break;

        // 直接切换，不创建施法任务，也不打断当前工作。
        yield return new Command_Toggle
        {
            defaultLabel = def.LabelCap.ToString(),
            defaultDesc = def.description,
            icon = def.uiIcon,
            Order = def.uiOrder,
            isActive = () => enabled,
            toggleAction = () =>
            {
                enabled = !enabled;
                AbilityAudio.Play(this, pawn, enabled);
            }
        };
    }
}

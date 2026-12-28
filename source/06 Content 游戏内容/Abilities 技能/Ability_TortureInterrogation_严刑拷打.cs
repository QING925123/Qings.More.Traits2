using RimWorld;
using Verse;

namespace QING_Traits
{
    public class CompAbilityEffect_TortureInterrogation : CompAbilityEffect
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn prisoner = target.Pawn;
            if (prisoner == null)
            {
                parent.ResetCooldown();
                return;
            }
            if (CanApplyOn(target, dest))
            {
                prisoner.guest.Recruitable = true;
                if (!prisoner.guest.Recruitable)
                {
                    parent.ResetCooldown();
                    return;
                }
                AbilityAudio.Play(parent, target);
                Messages.Message(
                    "TortureInterrogation.Success".Translate(prisoner.LabelShort),
                    prisoner,
                    MessageTypeDefOf.PositiveEvent
                );
            }
            else
            {
                parent.ResetCooldown();
                Messages.Message(
                    "TortureInterrogation.NotWontRecruit".Translate(prisoner.LabelShort),
                    prisoner,
                    MessageTypeDefOf.NeutralEvent
                );
            }
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            if (!base.CanApplyOn(target, dest)) return false;

            Pawn prisoner = target.Pawn;
            if (prisoner == null || prisoner.Dead || !prisoner.Spawned) return false;
            if (!prisoner.IsPrisonerOfColony) return false;
            if (prisoner.MapHeld != parent.pawn.MapHeld) return false;

            return IsPrisonerWontRecruit(prisoner);
        }

        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            Pawn prisoner = target.Pawn;
            if (prisoner != null)
            {
                if (!prisoner.IsPrisonerOfColony)
                    return "TortureInterrogation.MustBePrisoner".Translate();

                if (!IsPrisonerWontRecruit(prisoner))
                    return "TortureInterrogation.NoWontRecruit".Translate();

                return "TortureInterrogation.ClearWontRecruit".Translate();
            }
            return base.ExtraLabelMouseAttachment(target);
        }

        private static bool IsPrisonerWontRecruit(Pawn pawn) =>
            pawn?.guest != null && !pawn.IsSubhuman && !pawn.guest.Recruitable;
    }
}

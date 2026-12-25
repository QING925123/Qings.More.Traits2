using RimWorld;
using Verse;
using System.Reflection;

namespace QING_Traits
{
    public class CompAbilityEffect_TortureInterrogation : CompAbilityEffect
    {
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn prisoner = target.Pawn;
            if (prisoner == null) return;

            if (IsPrisonerWontRecruit(prisoner))
            {
                ClearPrisonerWontRecruit(prisoner);
                Messages.Message(
                    "TortureInterrogation.Success".Translate(prisoner.LabelShort),
                    prisoner,
                    MessageTypeDefOf.PositiveEvent
                );
            }
            else
            {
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

        private bool IsPrisonerWontRecruit(Pawn pawn)
        {
            if (pawn?.guest == null) return false;

            // 方法1：检查 Recruitable 属性
            if (!pawn.guest.Recruitable) return true;

            // 方法2：使用反射检查招募难度
            try
            {
                var method = typeof(Pawn_GuestTracker).GetMethod("get_RecruitDifficulty",
                    BindingFlags.Public | BindingFlags.Instance);

                if (method != null)
                {
                    float difficulty = (float)method.Invoke(pawn.guest, null);
                    return difficulty >= 0.99f; // 99%以上难度视为死忠
                }
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

            return false;
        }

        private void ClearPrisonerWontRecruit(Pawn pawn)
        {
            if (pawn?.guest == null) return;

            // 1. 设为可招募
            pawn.guest.Recruitable = true;

            // 2. 设置合理的招募难度
            try
            {
                var field = typeof(Pawn_GuestTracker).GetField("recruitDifficulty",
                    BindingFlags.NonPublic | BindingFlags.Instance);

                field?.SetValue(pawn.guest, 50f); // 设为50%难度
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

            // 3. 设置交互模式为招募
            try
            {
                var field = typeof(Pawn_GuestTracker).GetField("slaveInteractionMode",
                    BindingFlags.NonPublic | BindingFlags.Instance);

                if (field != null)
                {
                    var recruitMode = DefDatabase<PrisonerInteractionModeDef>.GetNamedSilentFail("AttemptRecruit");
                    if (recruitMode != null)
                        field.SetValue(pawn.guest, recruitMode);
                }
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }

            // 4. 移除招募相关 Hediff
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediff.def.defName.Contains("Recruit") ||
                    hediff.def.defName.Contains("Loyal") ||
                    hediff.def.defName.Contains("Prisoner"))
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }
        }
    }
}
using RimWorld;
using Verse;

namespace QING_Traits
{
    public class ThoughtWorker_ListeningToHarp : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
            {
                return ThoughtState.Inactive;
            }

            if (!p.story.traits.HasTrait(TraitDef.Named("QING_YYGM")))
            {
                return ThoughtState.Inactive;
            }

            if (p.Map == null || p.Map.mapPawns == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (var current in p.Map.mapPawns.AllPawnsSpawned)
            {
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                {
                    continue;
                }

                if (current.Position.InHorDistOf(p.Position, 15f))
                {
                    return ThoughtState.ActiveDefault;
                }
            }

            return ThoughtState.Inactive;
        }
    }

    public class ThoughtWorker_ListeningToHarpsichord : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
            {
                return ThoughtState.Inactive;
            }

            if (!p.story.traits.HasTrait(TraitDef.Named("QING_YYGM")))
            {
                return ThoughtState.Inactive;
            }

            if (p.Map == null || p.Map.mapPawns == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (var current in p.Map.mapPawns.AllPawnsSpawned)
            {
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                {
                    continue;
                }

                if (current.Position.InHorDistOf(p.Position, 15f))
                {
                    return ThoughtState.ActiveDefault;
                }
            }

            return ThoughtState.Inactive;
        }
    }

    public class ThoughtWorker_ListeningToPiano : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            if (p == null || p.Map == null || p.story == null || p.story.traits == null)
            {
                return ThoughtState.Inactive;
            }

            if (!p.story.traits.HasTrait(TraitDef.Named("QING_YYGM")))
            {
                return ThoughtState.Inactive;
            }

            if (p.Map == null || p.Map.mapPawns == null)
            {
                return ThoughtState.Inactive;
            }

            foreach (var current in p.Map.mapPawns.AllPawnsSpawned)
            {
                if (current == null || current.CurJob == null || current.CurJob.def != JobDefOf.Play_MusicalInstrument)
                {
                    continue;
                }

                if (current.Position.InHorDistOf(p.Position, 15f))
                {
                    return ThoughtState.ActiveDefault;
                }
            }

            return ThoughtState.Inactive;
        }
    }
}

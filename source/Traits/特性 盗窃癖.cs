using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    [TraitWorkerFor("QING_DQP")]
    public class TraitWorker_DQP : TraitWorkerBase
    {
        private const float TheftChancePerDay = 0.03f;
        private const float TheftPercentage = 0.20f;
        private const string TheftMessageKey = "QING_DQP_TheftMessage";

        public override void TickLong(Pawn pawn, Trait trait)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned)
                return;

            if (!MPSafeRandom.Chance(TheftChancePerDay, pawn, "DQP_TheftCheck"))
                return;

            if (Find.Maps == null)
                return;

            int totalSilver = 0;
            var silverStacks = new List<Thing>();

            foreach (Map map in Find.Maps)
            {
                if (map == null || !map.IsPlayerHome || map.listerThings == null)
                    continue;

                var things = map.listerThings.ThingsOfDef(ThingDefOf.Silver);
                if (things == null)
                    continue;

                foreach (Thing thing in things)
                {
                    if (thing == null || (!thing.Spawned && !thing.IsInAnyStorage()))
                        continue;

                    totalSilver += thing.stackCount;
                    silverStacks.Add(thing);
                }
            }

            if (totalSilver <= 0)
                return;

            int stolenAmount = Mathf.CeilToInt(totalSilver * TheftPercentage);
            stolenAmount = Mathf.Max(1, stolenAmount);

            int remaining = stolenAmount;
            var toDestroy = new List<Thing>();

            for (int i = 0; i < silverStacks.Count && remaining > 0; i++)
            {
                Thing silverStack = silverStacks[i];
                if (silverStack == null || silverStack.Destroyed)
                    continue;

                int toRemove = Mathf.Min(remaining, silverStack.stackCount);
                silverStack.stackCount -= toRemove;
                remaining -= toRemove;

                if (silverStack.stackCount <= 0)
                {
                    toDestroy.Add(silverStack);
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                Thing thingToDestroy = toDestroy[i];
                if (thingToDestroy != null && !thingToDestroy.Destroyed)
                {
                    thingToDestroy.Destroy();
                }
            }

            SendTheftMessage(pawn, stolenAmount);
        }

        private void SendTheftMessage(Pawn pawn, int amount)
        {
            if (pawn == null)
                return;

            string message = TheftMessageKey.Translate(pawn.LabelShort, amount);
            Messages.Message(message, pawn, MessageTypeDefOf.NegativeEvent);
        }
    }
}

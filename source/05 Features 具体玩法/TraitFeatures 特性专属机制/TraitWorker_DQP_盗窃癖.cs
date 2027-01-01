using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性：盗窃癖 —— 每天有 3% 概率悄悄摸走殖民地白银的 20%。
    /// <para>
    /// 【必须标 [TraitWorkerTick(TickGroup.TickLong)]】
    /// TraitWorkerRegistry 是按这个特性分桶的：没有它，本 Worker 不会进入
    /// _tickLongWorkers，TickLong 永远不会被调用（连注册都没有）。
    /// 历史上的漏标导致该特性完全无效果，且无任何日志提示。
    /// </para>
    /// </summary>
    [TraitWorkerFor("QING_DQP")]
    [TraitWorkerTick(TickGroup.TickLong)]
    public class TraitWorker_DQP : TraitWorkerBase
    {
        internal const float TheftChancePerDay = 0.03f;
        internal const float TheftPercentage = 0.20f;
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

            // ★ 必须 .ToString()：Translate() 返回 TaggedString，直接赋给 string 会走
            //   隐式转换 StripTags()，把翻译里预设的 <color> 等富文本标签一并剥掉。
            string message = TheftMessageKey.Translate(pawn.LabelShort, amount).ToString();
            Messages.Message(message, pawn, MessageTypeDefOf.NegativeEvent);
        }
    }
}

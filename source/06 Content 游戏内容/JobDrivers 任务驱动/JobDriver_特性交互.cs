using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    public class JobDriver_TraitInteract : JobDriver
    {
        private const int DurationTicks = 180; // 3秒

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // 预约道具（TargetA）和目标（TargetB）
            // 注意：如果目标是自己（比如自己给自己注），TargetB == pawn，Reserve 可能会失败？
            // 原版 UseItemOn 通常 TargetA 是物品，TargetB 是目标。
            return this.pawn.Reserve(this.TargetA, this.job, 1, -1, null, errorOnFailed) &&
                   this.pawn.Reserve(this.TargetB, this.job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            this.FailOnAggroMentalState(TargetIndex.B);

            bool isArchotech = this.TargetA.Thing.def.defName == "QING_ArchotechTraitExtractor";

            // 1. 如果道具不在手上，去拿
            if (this.TargetA.Thing.ParentHolder != this.pawn.inventory &&
                this.TargetA.Thing.ParentHolder != this.pawn.carryTracker)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                    .FailOnDespawnedNullOrForbidden(TargetIndex.A);
                yield return Toils_Haul.StartCarryThing(TargetIndex.A, false, false);
            }

            // 2. 走到目标身边（超凡版跳过）
            if (!isArchotech)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            }

            // 3. 读条
            Toil wait;
            if (isArchotech)
            {
                // 超凡版：原地读条，不需要接触，不强制目标站立（跨图提取）
                wait = Toils_General.Wait(DurationTicks, TargetIndex.B);
                wait.WithProgressBarToilDelay(TargetIndex.A); // 进度条显示在道具/使用者位置
            }
            else
            {
                wait = Toils_General.WaitWith(TargetIndex.B, DurationTicks, true, true, false, TargetIndex.B);
                wait.FailOnCannotTouch(TargetIndex.B, PathEndMode.Touch);
                wait.WithProgressBarToilDelay(TargetIndex.B);
            }
            yield return wait;

            // 4. 完成
            Toil finalize = new()
            {
                initAction = () =>
                {
                    Pawn user = this.pawn;
                    Thing item = this.TargetA.Thing;
                    Thing target = this.TargetB.Thing;

                    // 触发所有 CompTargetEffect
                    if (item is ThingWithComps thingWithComps)
                    {
                        var comps = thingWithComps.AllComps;
                        bool effected = false;
                        if (comps != null)
                        {
                            foreach (var comp in comps)
                            {
                                if (comp is CompTargetEffect effectComp)
                                {
                                    effectComp.DoEffectOn(user, target);
                                    effected = true;
                                }
                            }
                        }

                        if (!effected)
                        {
                            LogUtil.Warning($"[QING] JobDriver_TraitInteract executed but no CompTargetEffect found on {item}.");
                        }
                    }
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
            yield return finalize;
        }
    }
}

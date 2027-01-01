using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    public class JobDriver_TraitInteract : JobDriver
    {
        private const int DurationTicks = 180; // 3秒

        // 读档时物品可能已经在手上。按初始位置重建相同的步骤，保持原版保存的步骤索引有效。
        private enum Pickup { Unknown, Ground, Inventory, Held }
        private Pickup pickup;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref pickup, "qingTraitPickup", Pickup.Unknown);
            base.ExposeData();
        }

        // 四种交互作业不使用职责标签。原版会随作业复制、存档和清空该字段，
        // 因而排队、取消和拆堆都不会在共享物品上留下待处理的选择。
        internal static void SetSelection(Job job, Trait trait)
        {
            job.count = 1;
            job.dutyTag = SelectionKey(trait);
        }

        private static string SelectionKey(Trait trait) =>
            System.FormattableString.Invariant($"QING_Trait:{trait.def.defName}:{trait.Degree}");

        internal static void ConsumeOne(Thing item)
        {
            if (item.stackCount > 1) item = item.SplitOff(1);
            item.Destroy(DestroyMode.Vanish);
        }

        private static bool HasRecord(Thing item) =>
            item.TryGetComp<CompTraitsAccess>()?.traitDef != null ||
            item.TryGetComp<CompTraitCopier>()?.traitDef != null;

        // 只在效果执行期间把选择交给拆出的那一支。旧档缺少选择、目标特性已变、
        // 或排队期间空瓶已被写入时，均在外交惩罚和消耗前中止。
        private void ApplyEffects(ThingWithComps item, Pawn target)
        {
            var extractor = item.GetComp<CompTraitsAccess>();
            var copier = item.GetComp<CompTraitCopier>();
            var remover = item.GetComp<CompTraitRemover>();
            Trait selected = null;
            if (extractor != null || copier != null || remover != null)
            {
                bool inject = job.def.defName == "QING_TraitInject";
                if (!inject && job.dutyTag != null)
                    selected = target.story?.traits?.allTraits.Find(t => SelectionKey(t) == job.dutyTag);

                if (inject != HasRecord(item) || (!inject && selected == null))
                {
                    Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
            }

            try
            {
                if (extractor != null)
                {
                    extractor.selectedTraitToExtract = selected;
                    extractor.isExtracting = selected != null;
                }
                if (copier != null)
                {
                    copier.selectedTraitToCopy = selected;
                    copier.isCopying = selected != null;
                }
                if (remover != null) remover.selectedTrait = selected;

                bool effected = false;
                foreach (var comp in item.AllComps)
                {
                    if (comp is not CompTargetEffect effect) continue;
                    effect.DoEffectOn(pawn, target);
                    effected = true;
                }
                if (!effected)
                    LogUtil.Warning($"[QING] JobDriver_TraitInteract executed but no CompTargetEffect found on {item}.");
            }
            finally
            {
                if (extractor != null)
                {
                    extractor.selectedTraitToExtract = null;
                    extractor.isExtracting = false;
                }
                if (copier != null)
                {
                    copier.selectedTraitToCopy = null;
                    copier.isCopying = false;
                }
                if (remover != null) remover.selectedTrait = null;
            }
        }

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

            // 1. 原版拿取会拆出 job.count 件，并将 TargetA 更新为手上的新实例。
            if (pickup == Pickup.Unknown)
            {
                var holder = TargetA.Thing.ParentHolder;
                pickup = holder == pawn.carryTracker ? Pickup.Held :
                    holder == pawn.inventory ? Pickup.Inventory : Pickup.Ground;
            }

            if (pickup == Pickup.Ground)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                    .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            }
            if (pickup != Pickup.Held)
            {
                job.count = 1;
                yield return Toils_Haul.StartCarryThing(TargetIndex.A, canTakeFromInventory: pickup == Pickup.Inventory)
                    .FailOn(() => TargetA.Thing.stackCount > 1 && HasRecord(TargetA.Thing));
            }
            else
            {
                // 已拿着整堆时放下余量。异常的已写入堆不能拆分复制数据。
                yield return Toils_General.Do(() =>
                {
                    Thing held = TargetA.Thing;
                    if (held.stackCount > 1 && (HasRecord(held) ||
                        !pawn.carryTracker.TryDropCarriedThing(pawn.Position, held.stackCount - 1, ThingPlaceMode.Near, out _)))
                        EndJobWith(JobCondition.Incompletable);
                });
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
                    if (TargetA.Thing is not ThingWithComps { stackCount: 1 } item ||
                        item != pawn.carryTracker.CarriedThing || TargetB.Thing is not Pawn target)
                    {
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }
                    ApplyEffects(item, target);
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
            yield return finalize;
        }
    }
}

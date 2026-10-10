using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 索引型基因库升级任务驱动
    /// 由 <see cref="WorkGiver_UpgradeIndexGeneBank"/> 派发，每次 Job 只做一件事：
    ///   - 带 TargetB（材料堆）：走到材料堆 → 扛起 → 走到建筑任意相邻格 → 短暂读条 → 登记并消耗材料；
    ///   - 不带 TargetB：走到建筑任意相邻格 → 施工读条 → 结算升级。
    /// 「一趟材料一个 Job」的设计让多材料、多趟往返、任务被打断/改派都能自然恢复，
    /// 下一轮扫描时组件会依据已交付数量重新派单。
    /// </summary>
    public class JobDriver_UpgradeIndexGeneBank : JobDriver
    {
        /// <summary>交付每趟材料时的读条时长（tick）</summary>
        private const int DeliverTicks = 30;

        private Building_QING_IndexGeneBank Bank =>
            job.GetTarget(TargetIndex.A).Thing as Building_QING_IndexGeneBank;

        private Comp_QING_IndexGeneBank Comp => Bank?.UpgradeComp;

        /// <summary>搬料模式下的目标材料堆；施工模式为 null</summary>
        private Thing MaterialThing => job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // 预约建筑（同时只允许一个工人施工）
            if (!pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed))
            {
                return false;
            }
            // 搬料模式还要预约材料堆
            if (MaterialThing != null &&
                !pawn.Reserve(MaterialThing, job, 1, -1, null, errorOnFailed))
            {
                return false;
            }
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            // 通用失败条件：组件消失、订单取消、已达满级都会立即中止任务
            this.FailOn(() =>
            {
                Comp_QING_IndexGeneBank c = Comp;
                return c == null || !c.HasUpgradeOrder || c.IsMaxLevel;
            });
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOnBurningImmobile(TargetIndex.A);

            if (MaterialThing != null)
            {
                // ════════ 模式一：搬运并交付材料 ════════
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch)
                    .FailOnDespawnedNullOrForbidden(TargetIndex.B);

                yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, true);

                // 建筑已移除操作点（hasInteractionCell=false），InteractionCell 会返回 IntVec3.Invalid，
                // 因此改为 PathEndMode.Touch：走到任意相邻格即可交付。
                // 原来的 .FailOn(() => !Bank.InteractionCell.IsValid) 已一并删除，否则任务会瞬间失败。
                yield return Toils_Goto.Goto(TargetIndex.A, PathEndMode.Touch);

                Toil deliverDelay = Toils_General.Wait(DeliverTicks, TargetIndex.A)
                    .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
                deliverDelay.handlingFacing = true;
                deliverDelay.WithProgressBarToilDelay(TargetIndex.A);
                yield return deliverDelay;

                Toil finalize = new Toil
                {
                    initAction = DeliverCarriedMaterials,
                    defaultCompleteMode = ToilCompleteMode.Instant
                };
                yield return finalize;
            }
            else
            {
                // ════════ 模式二：现场施工 ════════
                // 建筑已移除操作点：走到任意相邻格即可施工
                yield return Toils_Goto.Goto(TargetIndex.A, PathEndMode.Touch);

                // 防御：材料未交齐不允许进入施工
                this.FailOn(() => !Comp.AllMaterialsDelivered());

                QING_IndexGeneBankUpgrade next = Comp.NextUpgrade;
                // 按小人建造速度缩放工时（速度越快耗时越短），至少 1 tick
                int configuredWork = next?.workTicks ?? 4000;
                float constructionSpeed = pawn.GetStatValue(StatDefOf.ConstructionSpeed);
                int workTicks = Mathf.Max(1,
                    Mathf.RoundToInt(configuredWork / Mathf.Max(0.01f, constructionSpeed)));

                Toil work = Toils_General.Wait(workTicks, TargetIndex.A)
                    .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
                work.handlingFacing = true;
                work.WithProgressBarToilDelay(TargetIndex.A);
                // 周期性播放金属敲击声，模拟施工
                work.tickAction = () =>
                {
                    if (pawn.IsHashIntervalTick(80))
                    {
                        DefDatabase<SoundDef>.GetNamedSilentFail("Metal_MetalBeat")
                            ?.PlayOneShot(new TargetInfo(Bank.Position, Bank.Map));
                    }
                };
                yield return work;

                Toil finish = new Toil
                {
                    initAction = () =>
                    {
                        Comp_QING_IndexGeneBank c = Comp;
                        if (c != null && c.AllMaterialsDelivered())
                        {
                            c.CompleteUpgrade(pawn);
                        }
                    },
                    defaultCompleteMode = ToilCompleteMode.Instant
                };
                yield return finish;
            }
        }

        /// <summary>
        /// 将小人肩上扛的材料按本次升级的需求量登记并消耗；
        /// 若因任何异常扛了多余材料，多余部分掉落在建筑周边空地，绝不丢失
        /// </summary>
        private void DeliverCarriedMaterials()
        {
            Comp_QING_IndexGeneBank comp = Comp;
            Thing carried = pawn.carryTracker?.CarriedThing;

            if (comp == null || carried == null)
            {
                return;
            }

            int need = comp.StillNeed(carried.def);
            if (need <= 0)
            {
                // 异常状态：不再需要该材料，原样放下
                if (Bank.Spawned)
                {
                    pawn.carryTracker.TryDropCarriedThing(
                        Bank.Position, ThingPlaceMode.Near, out _);
                }
                return;
            }

            int take = Mathf.Min(carried.stackCount, need);
            Thing consumed;
            if (take >= carried.stackCount)
            {
                // 整堆交付
                consumed = carried;
            }
            else
            {
                // 部分交付：从携带堆中拆出所需数量
                consumed = carried.SplitOff(take);
            }

            ThingDef consumedDef = consumed.def;
            int consumedCount = consumed.stackCount;
            // 正式消耗材料并登记到组件（取消订单时按登记数量退还）
            consumed.Destroy(DestroyMode.Vanish);
            comp.Notify_MaterialDelivered(consumedDef, consumedCount);

            // 理论上 job.count 已限定拿取数量，这里再兜底处理多余携带物
            if (pawn.carryTracker.CarriedThing != null && Bank.Spawned)
            {
                pawn.carryTracker.TryDropCarriedThing(
                    Bank.Position, ThingPlaceMode.Near, out _);
            }

            // 飘字显示该材料的交付进度
            if (Bank.Spawned)
            {
                int delivered = comp.GetDeliveredCount(consumedDef);
                int required = comp.GetRequiredCount(consumedDef);
                MoteMaker.ThrowText(
                    Bank.DrawPos + new Vector3(0f, 1f, 0f),
                    Bank.Map,
                    $"{consumedDef.LabelCap} {delivered}/{required}");
            }
        }
    }
}

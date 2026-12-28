using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 分身持续时间组件实现
    /// </summary>
    public class HediffComp_CloneDuration : HediffComp_Disappears
    {
        // 使用本体引用区分不同地图和存档中 ID 相同的角色。旧档没有归属信息，不猜测装备来源。
        private static readonly ConditionalWeakTable<Pawn, HediffComp_CloneDuration> Active = new();
        private Pawn original;
        private List<ThingWithComps> copies = [];
        private bool trackedMirror;
        private bool registerAfterRevival;

        internal static bool HasActive(Pawn caster) =>
            caster != null && Active.TryGetValue(caster, out var link) &&
            link.Pawn is { Dead: false, Destroyed: false } clone &&
            clone.health.hediffSet.hediffs.Contains(link.parent);

        internal void Bind(Pawn caster)
        {
            original = caster;
            trackedMirror = true;
            registerAfterRevival = false;
            // 已有新分身时，复活的旧分身不能抢占本体登记。
            if (HasActive(caster) && Active.TryGetValue(caster, out var other) && other != this)
            {
                ticksToDisappear = 0;
                return;
            }
            Active.AddOrUpdate(caster, this);
        }

        internal void Track(ThingWithComps item) => copies.Add(item);

        public override void CompExposeData()
        {
            base.CompExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (original?.Destroyed == true) original = null;
                copies.RemoveAll(item => item == null || item.Destroyed);
            }
            Scribe_References.Look(ref original, "qingMirrorOriginal");
            Scribe_Values.Look(ref trackedMirror, "qingTrackedMirror");
            Scribe_Collections.Look(ref copies, "qingMirrorCopies", LookMode.Reference);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            copies ??= [];
            copies.RemoveAll(t => t == null || t.Destroyed);
            trackedMirror |= original != null || copies.Count > 0;
            registerAfterRevival = original != null && Pawn.Dead;
            if (original != null && !Pawn.Dead && !Pawn.Destroyed) Bind(original);
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            base.CompPostTick(ref severityAdjustment);
            if (registerAfterRevival && !Pawn.Dead && original is { Destroyed: false }) Bind(original);
            if (copies.Count > 0) RemoveCopies(false);
        }

        private void RemoveCopies(bool all)
        {
            for (int i = copies.Count - 1; i >= 0; i--)
            {
                var item = copies[i];
                if (!all && item != null && !item.Destroyed &&
                    (item is Apparel garment ? garment.Wearer == Pawn :
                        Pawn.equipment?.AllEquipmentListForReading.Contains(item) == true))
                    continue;
                copies.RemoveAt(i);
                if (item != null && !item.Destroyed) item.Destroy(DestroyMode.Vanish);
            }
        }

        public override void Notify_Spawned()
        {
            base.Notify_Spawned();
            if (registerAfterRevival && !Pawn.Dead && original is { Destroyed: false }) Bind(original);
        }

        internal void Release(bool retainSource = false)
        {
            if (original != null && Active.TryGetValue(original, out var link) && link == this)
                Active.Remove(original);
            if (!retainSource) original = null;
            RemoveCopies(true);
        }

        public override void Notify_PawnKilled()
        {
            base.Notify_PawnKilled();
            CompAbilityEffect_SelfClone.ClonePawnIDs.Remove(Pawn.thingIDNumber);
            registerAfterRevival = original != null;
            Release(retainSource: true);
        }

        /// <summary>
        /// 当Hediff消失时调用
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            Release();

            Pawn pawn = this.Pawn;
            if (pawn == null) return;

            // 清理克隆体标记，避免内存泄漏
            CompAbilityEffect_SelfClone.ClonePawnIDs.Remove(pawn.thingIDNumber);

            // 销毁宿主Pawn
            if (pawn.Destroyed || pawn.Dead) return;

            // 1.7 远行队的 pawns 是 ThingOwner，而 ThingOwnerUtility.ShouldAutoRemoveDestroyedThings(Caravan)
            // 为 false：直接 Destroy 不会把它移出远行队成员表，抵达地图时会被
            // CaravanEnterMapUtility.Enter 重新 Spawn，变成永久分身。故先从远行队移出。
            Caravan caravan = pawn.GetCaravan();
            // 原版 Pawn.Destroy(Vanish) 会连同真装备一起销毁。仅新镜影有复制品清单，
            // 先清理清单，再归还后来交给它的物品。旧分身及其他模组沿用原先处理。
            if (trackedMirror && pawn.Spawned)
            {
                pawn.equipment?.DropAllEquipment(pawn.Position, forbid: false);
                pawn.apparel?.DropAll(pawn.Position, forbid: false);
                pawn.inventory?.DropAllNearPawn(pawn.Position, forbid: false);
            }
            if (caravan != null)
            {
                if (trackedMirror && pawn.inventory != null)
                {
                    pawn.apparel?.MoveAllToInventory();
                    if (pawn.equipment != null)
                        foreach (var eq in pawn.equipment.AllEquipmentListForReading.ToArray())
                            pawn.equipment.TryTransferEquipmentToContainer(eq, pawn.inventory.innerContainer);
                }
                CaravanInventoryUtility.MoveAllInventoryToSomeoneElse(pawn, caravan.PawnsListForReading);
                caravan.RemovePawn(pawn);
                if (caravan.PawnsListForReading.Count == 0)
                {
                    caravan.Destroy();
                }
            }

            // 远行队成员是世界 Pawn：销毁前先从世界 Pawn 表摘除，避免留下已销毁的条目
            if (pawn.IsWorldPawn())
            {
                Find.WorldPawns.RemovePawn(pawn);
            }

            pawn.Destroy(DestroyMode.Vanish);
        }
    }
}

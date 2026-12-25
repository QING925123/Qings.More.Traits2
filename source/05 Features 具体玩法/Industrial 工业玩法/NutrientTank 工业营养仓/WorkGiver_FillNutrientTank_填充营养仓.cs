using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 工业营养仓材料搬运工作分配器
    /// 参考 Androids 的 WorkGiver_AndroidPrinter 模式
    /// 检测处于 Filling 状态的营养仓，自动分配搬运任务
    /// 使用原版 JobDriver_HaulToContainer 执行搬运
    /// </summary>
    public class WorkGiver_FillNutrientTank : WorkGiver_Scanner
    {
        #region 工作定义

        public override ThingRequest PotentialWorkThingRequest =>
            ThingRequest.ForDef(ThingDef.Named("QING_IndustrialNutrientTank"));

        public override PathEndMode PathEndMode => PathEndMode.Touch;

        public override bool Prioritized => true;

        #endregion

        #region 跳过检查

        public override bool ShouldSkip(Pawn pawn, bool forced = false)
        {
            return pawn.WorkTagIsDisabled(WorkTags.Hauling);
        }

        #endregion

        #region 任务判断

        /// <summary>
        /// 判断小人是否应该对此建筑执行任务
        /// 参考 Android Printer: 状态为 Filling 且缺少材料时才需要搬运
        /// </summary>
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            // 类型检查
            if (t is not Building_IndustrialNutrientTank tank || !tank.Spawned)
                return false;

            // 获取组件
            var comp = tank.NutrientTankComp;
            if (comp == null)
                return false;

            // 只有 Filling 状态（已选配方、未生产、材料不足）才需要搬运
            if (comp.TankStatus != NutrientTankStatus.Filling)
                return false;

            // 禁止和预留检查
            if (tank.IsForbidden(pawn) || !pawn.CanReserveAndReach(tank, PathEndMode.Touch, pawn.NormalMaxDanger()))
                return false;

            // 检查建筑是否被标记拆除
            if (pawn.Map.designationManager.DesignationOn(tank, DesignationDefOf.Deconstruct) != null)
                return false;

            // 检查是否有可用的缺少材料
            var missing = comp.GetMissingIngredients();
            foreach (var req in missing)
            {
                ThingDef thingDef = ThingDef.Named(req.thingDef);
                if (thingDef == null)
                    continue;

                if (FindIngredient(pawn, thingDef) != null)
                    return true;
            }

            return false;
        }

        #endregion

        #region 任务创建

        /// <summary>
        /// 创建搬运任务
        /// 使用原版 HaulToContainer JobDef：TargetA=物品, TargetB=建筑（与 Android Printer 一致）
        /// </summary>
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (t is not Building_IndustrialNutrientTank tank)
                return null;

            var comp = tank.NutrientTankComp;
            if (comp == null)
                return null;

            var missing = comp.GetMissingIngredients();
            foreach (var req in missing)
            {
                ThingDef thingDef = ThingDef.Named(req.thingDef);
                if (thingDef == null)
                    continue;

                Thing thing = FindIngredient(pawn, thingDef);
                if (thing != null)
                {
                    // 使用原版 HaulToContainer JobDef
                    // TargetA = 物品（要搬运的）, TargetB = 建筑（目标容器）
                    Job job = JobMaker.MakeJob(JobDefOf.HaulToContainer, thing, tank);
                    job.count = Math.Min(thing.stackCount, req.count);
                    return job;
                }
            }

            return null;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 查找可用的材料物品（参考 Android Printer 的 FindIngredient 方法）
        /// </summary>
        private Thing FindIngredient(Pawn pawn, ThingDef thingDef)
        {
            return GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(thingDef),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                9999f,
                t =>
                {
                    if (t.def != thingDef)
                        return false;
                    if (!t.Spawned || t.IsForbidden(pawn.Faction))
                        return false;
                    if (!pawn.CanReserve(t))
                        return false;
                    return true;
                });
        }

        #endregion
    }
}

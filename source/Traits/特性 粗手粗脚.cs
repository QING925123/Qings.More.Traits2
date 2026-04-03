using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 粗手粗脚特性补丁 - 修理失败返还材料
    /// </summary>
    [HarmonyPatch]
    public static class 粗手粗脚效果补丁
    {
        // 翻译键
        private static readonly string RepairFailReturnMaterialKey = "QING.CSCJ.RepairFailReturnMaterial";

        /// <summary>
        /// 目标方法：JobDriver_FixBrokenDownBuilding的MakeNewToils方法
        /// </summary>
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return (from x in typeof(JobDriver_FixBrokenDownBuilding).GetMethods(AccessTools.all)
                    where x.Name.Contains("<MakeNewToils>")
                    select x).Last();
        }

        /// <summary>
        /// 前置补丁：在修理工作开始前检查
        /// </summary>
        public static bool Prefix(JobDriver_FixBrokenDownBuilding __instance)
        {
            try
            {
                Pawn pawn = __instance.pawn;
                if (pawn == null || pawn.story?.traits == null)
                    return true;

                // 检查是否拥有粗手粗脚特性
                bool hasCSCJ = pawn.story.traits.HasTrait(QING_TraitsDefOf.QING_CSCJ);
                if (!hasCSCJ)
                    return true;

                // 获取修理成功率
                float successChance = pawn.GetStatValue(StatDefOf.FixBrokenDownBuildingSuccessChance, true, -1);

                // 根据成功率随机决定是否"失败"
                if (Rand.Value > successChance)
                {
                    // 修理"失败"：返还材料

                    // 通过job.targetA获取建筑物（正确的方式）
                    // 注意：LocalTargetInfo是结构体，不能使用?.操作符
                    if (__instance.job == null)
                        return true;
                    
                    Building building = __instance.job.targetA.Thing as Building;
                    
                    // 添加空值检查：确保building和其Map都不为null，避免后续操作引发空引用异常
                    if (building == null || building.Map == null)
                        return true;

                    // 尝试获取材料清单
                    List<Thing> materialsToReturn = [];

                    // 从CostList获取建筑的材料成本
                    if (building.def != null && building.def.costList != null)
                    {
                        foreach (var cost in building.def.costList)
                        {
                            if (cost == null || cost.thingDef == null)
                                continue;
                            
                            float returnCount = cost.count * 0.7f;
                            if (returnCount >= 1f)
                            {
                                Thing thing = ThingMaker.MakeThing(cost.thingDef);
                                if (thing != null)
                                {
                                    thing.stackCount = (int)returnCount;
                                    materialsToReturn.Add(thing);
                                }
                            }
                        }
                    }

                    // 生成返还的材料
                    if (materialsToReturn.Count > 0)
                    {
                        if (pawn.Map == null)
                            return true;
                        
                        foreach (var material in materialsToReturn)
                        {
                            if (material != null)
                            {
                                GenSpawn.Spawn(material, pawn.Position, pawn.Map);
                            }
                        }

                        // 显示返还消息
                        int totalMaterials = materialsToReturn.Where(m => m != null).Sum(m => m.stackCount);
                        string message = RepairFailReturnMaterialKey.Translate(pawn.LabelShortCap, totalMaterials);
                        Messages.Message(message, new LookTargets(pawn), MessageTypeDefOf.NeutralEvent);

                        // 显示失败文本
                        MoteMaker.ThrowText(
                            (pawn.DrawPos + building.DrawPos) / 2f,
                            pawn.Map,
                            "TextMote_FixBrokenDownBuildingFail".Translate(),
                            3.65f
                        );

                        // 让pawn放下手中的物品
                        if (pawn.carryTracker != null)
                        {
                            pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out Thing droppedThing, null);
                        }

                        // 返回false，阻止原始修理方法执行
                        return false;
                    }
                }

                // 修理"成功"：正常执行修理逻辑
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"[青的更多特性] 粗手粗脚特性补丁出错: {ex}");
                return true;
            }
        }
    }
}

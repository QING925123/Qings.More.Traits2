using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 工业营养仓核心逻辑组件
    /// 管理配方选择、生产进度、Gizmo UI
    /// 物品容器由 Building_IndustrialNutrientTank 直接管理（实现 IThingHolder + IStoreSettingsParent）
    /// 搬运系统走原版 JobDriver_HaulToContainer，参考 Androids Building_AndroidPrinter 架构
    /// </summary>
    public class CompIndustrialNutrientTank : ThingComp
    {
        #region 属性引用

        public CompProperties_IndustrialNutrientTank Props => (CompProperties_IndustrialNutrientTank)props;

        /// <summary>获取所属的工业营养仓建筑（用于访问物品容器）</summary>
        private Building_IndustrialNutrientTank Tank => parent as Building_IndustrialNutrientTank;

        /// <summary>快捷访问物品容器</summary>
        private ThingOwner<Thing> Ingredients => Tank?.ingredients;

        #endregion

        #region 内部状态

        /// <summary>当前选中的配方索引（-1表示未选择）</summary>
        private int selectedRecipeIndex = -1;

        /// <summary>当前生产进度（ticks）</summary>
        private int productionProgress;

        #endregion

        #region 公共属性

        /// <summary>当前选中的配方</summary>
        public NutrientTankRecipeDef SelectedRecipe =>
            selectedRecipeIndex >= 0 && selectedRecipeIndex < (Props.recipes?.Count ?? 0)
                ? Props.recipes[selectedRecipeIndex] : null;

        /// <summary>是否已选择配方</summary>
        public bool HasSelectedRecipe => selectedRecipeIndex >= 0;

        /// <summary>是否正在生产中</summary>
        public bool IsProducing => HasSelectedRecipe && productionProgress > 0;

        /// <summary>生产进度百分比（0-1）</summary>
        public float ProgressPercent => SelectedRecipe != null
            ? (float)productionProgress / SelectedRecipe.productionDuration : 0f;

        /// <summary>当前生产状态枚举（供 WorkGiver 检查）</summary>
        public NutrientTankStatus TankStatus
        {
            get
            {
                if (!HasSelectedRecipe)
                    return NutrientTankStatus.Idle;
                if (IsProducing)
                    return NutrientTankStatus.Crafting;
                // 检查材料是否齐全
                if (CheckAllMaterialsReady())
                    return NutrientTankStatus.Ready;
                return NutrientTankStatus.Filling;
            }
        }

        #endregion

        #region 序列化

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref selectedRecipeIndex, "selectedRecipeIndex", -1);
            Scribe_Values.Look(ref productionProgress, "productionProgress", 0);
        }

        #endregion

        #region 核心Tick逻辑

        public override void CompTickRare()
        {
            base.CompTickRare();
            TickInternal(2500);
        }

        /// <summary>
        /// 内部Tick逻辑 - 检测生产条件并推进进度
        /// </summary>
        private void TickInternal(int ticks)
        {
            // 检查电力供应
            var powerComp = parent.TryGetComp<CompPowerTrader>();
            if (powerComp != null && !powerComp.PowerOn)
                return;

            // 如果没有选中配方，不执行任何操作
            if (!HasSelectedRecipe)
                return;

            // 如果不在生产中，检查材料是否齐全
            if (!IsProducing)
            {
                if (CheckAllMaterialsReady())
                {
                    StartProduction();
                }
                return;
            }

            // 推进生产进度
            productionProgress += ticks;

            // 检查是否完成
            if (productionProgress >= SelectedRecipe.productionDuration)
            {
                FinishProduction();
            }
        }

        #endregion

        #region 配方选择

        /// <summary>
        /// 选择指定索引的配方
        /// </summary>
        public void SelectRecipe(int index)
        {
            if (Props.recipes == null || index < 0 || index >= Props.recipes.Count)
                return;

            // 如果正在生产中，不允许切换配方
            if (IsProducing)
            {
                Messages.Message("QING_NutrientTank_CannotSwitch".Translate(),
                    parent, MessageTypeDefOf.RejectInput);
                return;
            }

            selectedRecipeIndex = index;
            productionProgress = 0;

            SoundDefOf.Tick_Tiny.PlayOneShot(new TargetInfo(parent.Position, parent.Map));
        }

        /// <summary>
        /// 取消当前配方选择
        /// 取消时排出已填入的所有材料（参考 Android Printer 的 StopPawnCrafting）
        /// </summary>
        public void ClearRecipe()
        {
            if (IsProducing)
                return;

            // 排出已填入的所有材料
            if (Ingredients != null && Ingredients.Count > 0)
            {
                Ingredients.TryDropAll(parent.Position, parent.Map, ThingPlaceMode.Near);
            }

            selectedRecipeIndex = -1;
            productionProgress = 0;
        }

        #endregion

        #region 物品管理（委托给 Building 的 ingredients 容器）

        /// <summary>
        /// 获取指定物品在容器中的已存储数量
        /// </summary>
        public int GetStoredCount(string thingDefName)
        {
            if (string.IsNullOrEmpty(thingDefName) || Ingredients == null)
                return 0;

            int count = 0;
            foreach (var thing in Ingredients)
            {
                if (thing?.def?.defName == thingDefName)
                    count += thing.stackCount;
            }
            return count;
        }

        /// <summary>
        /// 检查当前选中配方的所有材料是否已齐备
        /// </summary>
        public bool CheckAllMaterialsReady()
        {
            var recipe = SelectedRecipe;
            if (recipe?.ingredients == null)
                return false;

            foreach (var req in recipe.ingredients)
            {
                if (GetStoredCount(req.thingDef) < req.count)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 获取当前配方还缺少的材料列表
        /// </summary>
        public List<IngredientRequirement> GetMissingIngredients()
        {
            var missing = new List<IngredientRequirement>();
            var recipe = SelectedRecipe;
            if (recipe?.ingredients == null)
                return missing;

            foreach (var req in recipe.ingredients)
            {
                int stored = GetStoredCount(req.thingDef);
                if (stored < req.count)
                {
                    missing.Add(new IngredientRequirement
                    {
                        thingDef = req.thingDef,
                        count = req.count - stored
                    });
                }
            }

            return missing;
        }

        #endregion

        #region 强制填充（手动触发）

        /// <summary>
        /// 强制触发填充任务 - 为所有可用小人分配搬运任务
        /// </summary>
        public void TryForceFill()
        {
            if (!HasSelectedRecipe || IsProducing)
                return;

            if (Tank == null || !Tank.Spawned)
                return;

            var missing = GetMissingIngredients();
            if (!missing.Any())
                return;

            // 为每个缺少的材料寻找可用物品并分配任务
            foreach (var req in missing)
            {
                ThingDef thingDef = ThingDef.Named(req.thingDef);
                if (thingDef == null)
                    continue;

                Thing thing = FindBestAvailableThing(thingDef);
                if (thing == null)
                    continue;

                int countToHaul = Math.Min(thing.stackCount, req.count);

                Pawn hauler = FindAvailableHauler(Tank, thing);
                if (hauler != null)
                {
                    // 使用原版 HaulToContainer JobDef（与原版搬运系统一致）
                    Job job = JobMaker.MakeJob(JobDefOf.HaulToContainer, thing, Tank);
                    job.count = countToHaul;
                    hauler.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                }
            }
        }

        /// <summary>
        /// 为指定小人分配填充任务（供右键FloatMenu调用）
        /// </summary>
        public void TryForceFillForPawn(Pawn pawn)
        {
            if (!HasSelectedRecipe || IsProducing)
                return;

            if (Tank == null || !Tank.Spawned)
                return;

            if (pawn.WorkTagIsDisabled(WorkTags.Hauling) || pawn.Drafted)
                return;

            if (!pawn.CanReserve(Tank))
                return;

            var missing = GetMissingIngredients();
            if (!missing.Any())
                return;

            // 为缺少的材料寻找可用物品并分配任务
            foreach (var req in missing)
            {
                ThingDef thingDef = ThingDef.Named(req.thingDef);
                if (thingDef == null)
                    continue;

                Thing thing = FindBestAvailableThing(thingDef);
                if (thing == null)
                    continue;

                if (!pawn.CanReserve(thing))
                    continue;

                int countToHaul = Math.Min(thing.stackCount, req.count);
                // 使用原版 HaulToContainer JobDef
                Job job = JobMaker.MakeJob(JobDefOf.HaulToContainer, thing, Tank);
                job.count = countToHaul;
                pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                return;
            }
        }

        private Thing FindBestAvailableThing(ThingDef thingDef)
        {
            if (parent?.Map == null) return null;

            return GenClosest.ClosestThingReachable(
                parent.Position,
                parent.Map,
                ThingRequest.ForDef(thingDef),
                PathEndMode.ClosestTouch,
                TraverseParms.For(TraverseMode.PassDoors),
                9999f,
                t => t.Spawned && !t.IsForbidden(Faction.OfPlayer) && t.def == thingDef
            );
        }

        private Pawn FindAvailableHauler(Building_IndustrialNutrientTank tank, Thing item)
        {
            return tank.Map.mapPawns.FreeColonistsSpawned
                .Where(p =>
                    !p.WorkTagIsDisabled(WorkTags.Hauling) &&
                    !p.Drafted &&
                    p.CanReserve(item) &&
                    p.CanReserve(tank))
                .OrderBy(p => p.Position.DistanceTo(tank.Position))
                .FirstOrDefault();
        }

        #endregion

        #region 生产逻辑

        /// <summary>
        /// 消耗生产所需的材料
        /// </summary>
        private void ConsumeIngredients()
        {
            var recipe = SelectedRecipe;
            if (recipe?.ingredients == null || Ingredients == null)
                return;

            foreach (var req in recipe.ingredients)
            {
                int remaining = req.count;
                // 从后往前遍历，方便移除
                for (int i = Ingredients.Count - 1; i >= 0 && remaining > 0; i--)
                {
                    var thing = Ingredients[i];
                    if (thing?.def?.defName != req.thingDef)
                        continue;

                    if (thing.stackCount <= remaining)
                    {
                        remaining -= thing.stackCount;
                        thing.Destroy();
                    }
                    else
                    {
                        thing.SplitOff(remaining).Destroy();
                        remaining = 0;
                    }
                }
            }
        }

        /// <summary>
        /// 开始生产
        /// </summary>
        private void StartProduction()
        {
            if (SelectedRecipe == null)
                return;

            // 消耗材料
            ConsumeIngredients();

            // 开始计时
            productionProgress = 1; // 从1开始，避免IsProducing为false

            // 发送消息通知
            string recipeName = SelectedRecipe.labelKey.Translate();
            Messages.Message("QING_NutrientTank_StartProduction".Translate(
                parent.Label, recipeName),
                parent, MessageTypeDefOf.PositiveEvent);
        }

        /// <summary>
        /// 完成生产，产出产品
        /// </summary>
        private void FinishProduction()
        {
            if (SelectedRecipe == null)
                return;

            // 创建产出物
            ThingDef outputDef = ThingDef.Named(SelectedRecipe.outputThing);
            if (outputDef != null)
            {
                Thing product = ThingMaker.MakeThing(outputDef);
                product.stackCount = SelectedRecipe.outputCount;

                // 直接将产品弹出到地面
                GenDrop.TryDropSpawn(product, parent.Position, parent.Map, ThingPlaceMode.Near, out _);

                // 发送完成消息
                Messages.Message("QING_NutrientTank_ProductionComplete".Translate(
                    parent.Label, product.LabelNoCount),
                    parent, MessageTypeDefOf.PositiveEvent);
            }

            // 重置生产状态
            productionProgress = 0;
        }

        #endregion

        #region Gizmo UI（右侧按钮）

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            // 基础Gizmo
            foreach (var gizmo in base.CompGetGizmosExtra())
                yield return gizmo;

            // 配方选择按钮组
            if (Props.recipes != null)
            {
                for (int i = 0; i < Props.recipes.Count; i++)
                {
                    int index = i; // 闭包捕获
                    var recipe = Props.recipes[i];
                    bool isSelected = selectedRecipeIndex == index;

                    yield return new Command_Action
                    {
                        defaultLabel = recipe.labelKey.Translate(),
                        defaultDesc = recipe.descriptionKey.Translate(),
                        icon = isSelected ? TexCommand.ForbidOn : TexCommand.ForbidOff,
                        action = () =>
                        {
                            if (isSelected)
                                ClearRecipe();
                            else
                                SelectRecipe(index);
                        },
                    };
                }
            }

            // 强制填充按钮 - 当有缺少材料时显示
            if (HasSelectedRecipe && !IsProducing)
            {
                var missing = GetMissingIngredients();
                if (missing.Any())
                {
                    string missingList = string.Join(", ", missing.Select(m => m.thingDef));

                    yield return new Command_Action
                    {
                        defaultLabel = "QING_NutrientTank_ForceFill".Translate(),
                        defaultDesc = "QING_NutrientTank_ForceFillDesc".Translate(missingList),
                        icon = TexCommand.ForbidOff,
                        action = () =>
                        {
                            TryForceFill();
                        },
                    };
                }
            }
        }

        #endregion

        #region 检查面板信息

        public override string CompInspectStringExtra()
        {
            // 未选择配方
            if (!HasSelectedRecipe)
            {
                return "QING_NutrientTank_NoRecipeSelected".Translate();
            }

            var recipe = SelectedRecipe;
            string result = "";

            // 显示配方名称
            result += "QING_NutrientTank_CurrentRecipe".Translate(recipe.labelKey.Translate()) + "\n";

            // 显示材料清单
            if (recipe.ingredients != null)
            {
                foreach (var req in recipe.ingredients)
                {
                    int stored = GetStoredCount(req.thingDef);
                    ThingDef thingDef = ThingDef.Named(req.thingDef);
                    string itemName = thingDef?.label ?? req.thingDef;
                    string status = stored >= req.count ? "✓" : $"({stored}/{req.count})";
                    result += $"  {itemName}: {status}\n";
                }
            }

            // 显示生产状态
            if (IsProducing)
            {
                float daysLeft = (SelectedRecipe.productionDuration - productionProgress) / 60000f;
                result += "QING_NutrientTank_InspectProducing".Translate(
                    (ProgressPercent * 100f).ToString("F0") + "%",
                    daysLeft.ToString("F1"));
            }
            else if (CheckAllMaterialsReady())
            {
                result += "QING_NutrientTank_MaterialsReady".Translate();
            }
            else
            {
                result += "QING_NutrientTank_WaitingMaterials".Translate();
            }

            return result;
        }

        #endregion
    }

    /// <summary>
    /// 营养仓工作状态枚举
    /// Idle=空闲无配方, Filling=等待材料填入, Ready=材料齐全待生产, Crafting=生产中
    /// </summary>
    public enum NutrientTankStatus
    {
        Idle,
        Filling,
        Ready,
        Crafting
    }
}

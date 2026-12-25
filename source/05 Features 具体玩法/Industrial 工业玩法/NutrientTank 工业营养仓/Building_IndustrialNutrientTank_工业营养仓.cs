using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 工业营养仓建筑类
    /// 直接实现 IThingHolder + IStoreSettingsParent，走原版 JobDriver_HaulToContainer 搬运系统
    /// 参考 Androids 的 Building_AndroidPrinter（Building_PawnCrafter）架构
    /// </summary>
    public class Building_IndustrialNutrientTank : Building, IThingHolder, IStoreSettingsParent
    {
        #region 货物容器 - 存储已填入的原材料

        /// <summary>输入材料容器 - 由原版 JobDriver_HaulToContainer 自动填入</summary>
        public ThingOwner<Thing> ingredients;

        #endregion

        #region 存储设置 - 控制哪些物品可以被放入

        /// <summary>物品存储过滤器</summary>
        public StorageSettings inputSettings;

        #endregion

        #region 组件引用

        private CompIndustrialNutrientTank nutrientTankComp;

        /// <summary>工业营养仓核心逻辑组件</summary>
        public CompIndustrialNutrientTank NutrientTankComp =>
            nutrientTankComp ??= GetComp<CompIndustrialNutrientTank>();

        #endregion

        #region 建筑交互属性

        /// <summary>搬运到容器的持续时间（ticks），供 JobDriver_HaulToContainer 使用</summary>
        public override int HaulToContainerDuration(Thing thing)
        {
            return 500;
        }

        #endregion

        #region IThingHolder 接口实现

        public ThingOwner GetDirectlyHeldThings() => ingredients;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        #endregion

        #region IStoreSettingsParent 接口实现

        public bool StorageTabVisible => true;

        public StorageSettings GetStoreSettings() => inputSettings;

        public StorageSettings GetParentStoreSettings() => def.building.fixedStorageSettings;

        public void Notify_SettingsChanged() { }

        #endregion

        #region 生命周期方法

        /// <summary>构造函数 - 初始化物品容器</summary>
        public Building_IndustrialNutrientTank()
        {
            ingredients = new ThingOwner<Thing>(this);
        }

        /// <summary>生成设置 - 初始化存储设置</summary>
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);

            // 初始化存储设置（参考 Android Printer 的 SpawnSetup）
            if (inputSettings == null)
            {
                inputSettings = new StorageSettings(this);
                if (def.building.defaultStorageSettings != null)
                {
                    inputSettings.CopyFrom(def.building.defaultStorageSettings);
                }
            }
        }

        /// <summary>建造完成时初始化存储设置</summary>
        public override void PostMake()
        {
            base.PostMake();
            inputSettings = new StorageSettings(this);
            if (def.building.defaultStorageSettings != null)
            {
                inputSettings.CopyFrom(def.building.defaultStorageSettings);
            }
        }

        /// <summary>序列化 - 保存/加载物品容器和存储设置</summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref ingredients, "ingredients", this);
            Scribe_Deep.Look(ref inputSettings, "inputSettings", this);
        }

        /// <summary>销毁时掉落容器内的物品</summary>
        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            // 非Vanish模式时掉落所有物品（参考 Android Printer 的 Destroy）
            if (mode != DestroyMode.Vanish)
            {
                ingredients.TryDropAll(PositionHeld, MapHeld, ThingPlaceMode.Near);
            }
            base.Destroy(mode);
        }

        #endregion

        #region 右键菜单 - 提供"填充工业营养仓"选项

        /// <summary>
        /// 右键菜单：
        /// 当营养仓已选配方、未生产中、缺少材料时，显示手动填充选项
        /// 调用 Comp 的 TryForceFillForPawn 方法创建搬运任务
        /// </summary>
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn myPawn)
        {
            foreach (var option in base.GetFloatMenuOptions(myPawn))
                yield return option;

            var comp = NutrientTankComp;
            if (comp == null || !comp.HasSelectedRecipe || comp.IsProducing)
                yield break;

            var missing = comp.GetMissingIngredients();
            if (!missing.Any())
                yield break;

            if (myPawn.WorkTagIsDisabled(WorkTags.Hauling) || myPawn.Drafted)
                yield break;

            if (!myPawn.CanReserve(this))
                yield break;

            yield return FloatMenuUtility.DecoratePrioritizedTask(
                new FloatMenuOption(
                    "QING_NutrientTank_FillFloatMenu".Translate(),
                    () => comp.TryForceFillForPawn(myPawn)),
                myPawn, this);
        }

        #endregion
    }
}

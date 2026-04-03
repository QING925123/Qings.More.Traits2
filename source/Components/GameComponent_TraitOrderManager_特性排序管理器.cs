using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性排序模式
    /// </summary>
    public enum TraitSortMode
    {
        /// <summary>
        /// 自动模式：按等级排序
        /// </summary>
        Auto = 0,
        /// <summary>
        /// 自由模式：玩家手动排序
        /// </summary>
        Free = 1
    }

    /// <summary>
    /// 特性顺序数据（包含特性和等级）
    /// </summary>
    public struct TraitOrderData : IExposable
    {
        /// <summary>
        /// 特性定义名称
        /// </summary>
        public string traitDefName;

        /// <summary>
        /// 特性等级
        /// </summary>
        public int degree;

        public TraitOrderData(string traitDefName, int degree)
        {
            this.traitDefName = traitDefName;
            this.degree = degree;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref traitDefName, "traitDefName");
            Scribe_Values.Look(ref degree, "degree");
        }

        /// <summary>
        /// 获取对应的 Trait 对象
        /// </summary>
        public Trait GetTrait()
        {
            var def = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            if (def == null) return null;
            return new Trait(def, degree);
        }

        /// <summary>
        /// 从 Trait 对象创建数据
        /// </summary>
        public static TraitOrderData FromTrait(Trait trait)
        {
            return new TraitOrderData(trait.def.defName, trait.Degree);
        }
    }

    /// <summary>
    /// 游戏组件 - 特性排序管理器
    /// 负责管理每个角色的特性排序顺序和排序模式
    /// </summary>
    public class GameComponent_TraitOrderManager : GameComponent
    {
        /// <summary>
        /// 全局单例访问
        /// </summary>
        public static GameComponent_TraitOrderManager Instance { get; private set; }

        /// <summary>
        /// 角色ID到排序模式的映射
        /// </summary>
        private Dictionary<int, TraitSortMode> pawnSortModes = new Dictionary<int, TraitSortMode>();

        /// <summary>
        /// 角色ID到特性顺序的映射（仅在自由模式下使用）
        /// </summary>
        private Dictionary<int, List<TraitOrderData>> pawnTraitOrders = new Dictionary<int, List<TraitOrderData>>();

        /// <summary>
        /// 无参构造函数
        /// </summary>
        public GameComponent_TraitOrderManager()
        {
        }

        /// <summary>
        /// 带 Game 参数的构造函数
        /// </summary>
        /// <param name="game">游戏实例</param>
        public GameComponent_TraitOrderManager(Game game)
        {
            Instance = this;
        }

        /// <summary>
        /// 保存和加载数据
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            // 保存/加载排序模式
            Scribe_Collections.Look(ref pawnSortModes, "pawnSortModes", LookMode.Value, LookMode.Value);

            // 保存/加载特性顺序
            Scribe_Collections.Look(ref pawnTraitOrders, "pawnTraitOrders", LookMode.Value, LookMode.Deep);
        }

        /// <summary>
        /// 获取角色的排序模式
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <returns>排序模式，默认为自动模式</returns>
        public TraitSortMode GetSortMode(Pawn pawn)
        {
            if (pawn == null) return TraitSortMode.Auto;
            int pawnId = pawn.thingIDNumber;
            return pawnSortModes.TryGetValue(pawnId, out var mode) ? mode : TraitSortMode.Auto;
        }

        /// <summary>
        /// 设置角色的排序模式
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="mode">排序模式</param>
        public void SetSortMode(Pawn pawn, TraitSortMode mode)
        {
            if (pawn == null) return;
            int pawnId = pawn.thingIDNumber;
            pawnSortModes[pawnId] = mode;
        }

        /// <summary>
        /// 切换角色的排序模式
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <returns>切换后的模式</returns>
        public TraitSortMode ToggleSortMode(Pawn pawn)
        {
            if (pawn == null) return TraitSortMode.Auto;
            TraitSortMode currentMode = GetSortMode(pawn);
            TraitSortMode newMode = currentMode == TraitSortMode.Auto ? TraitSortMode.Free : TraitSortMode.Auto;
            SetSortMode(pawn, newMode);
            return newMode;
        }

        /// <summary>
        /// 获取角色的特性顺序（自由模式）
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <returns>特性顺序列表，如果没有则返回null</returns>
        public List<TraitOrderData> GetTraitOrder(Pawn pawn)
        {
            if (pawn == null) return null;
            int pawnId = pawn.thingIDNumber;
            return pawnTraitOrders.TryGetValue(pawnId, out var order) ? order : null;
        }

        /// <summary>
        /// 设置角色的特性顺序（自由模式）
        /// </summary>
        /// <param name="pawn">角色</param>
        /// <param name="order">特性顺序列表</param>
        public void SetTraitOrder(Pawn pawn, List<TraitOrderData> order)
        {
            if (pawn == null) return;
            int pawnId = pawn.thingIDNumber;
            pawnTraitOrders[pawnId] = order;
        }

        /// <summary>
        /// 从角色的当前特性列表保存顺序（自由模式）
        /// </summary>
        /// <param name="pawn">角色</param>
        public void SaveCurrentTraitOrder(Pawn pawn)
        {
            if (pawn?.story?.traits?.allTraits == null) return;
            List<TraitOrderData> order = pawn.story.traits.allTraits
                .Select(TraitOrderData.FromTrait)
                .ToList();
            SetTraitOrder(pawn, order);
        }

        /// <summary>
        /// 应用排序到角色的特性列表
        /// </summary>
        /// <param name="pawn">角色</param>
        public void ApplyTraitOrder(Pawn pawn)
        {
            if (pawn?.story?.traits?.allTraits == null) return;

            TraitSortMode mode = GetSortMode(pawn);
            List<Trait> traits = pawn.story.traits.allTraits;

            if (mode == TraitSortMode.Auto)
            {
                // 自动模式：按等级排序
                List<Trait> sortedTraits = traits
                    .OrderByDescending(t => t.Degree)
                    .ThenBy(t => t.def.label)
                    .ToList();

                traits.Clear();
                foreach (var trait in sortedTraits)
                {
                    traits.Add(trait);
                }
            }
            else
            {
                // 自由模式：按保存的顺序排序
                List<TraitOrderData> order = GetTraitOrder(pawn);
                if (order != null && order.Count > 0)
                {
                    List<Trait> sortedTraits = new List<Trait>();
                    foreach (var orderData in order)
                    {
                        Trait trait = traits.FirstOrDefault(t =>
                            t.def.defName == orderData.traitDefName && t.Degree == orderData.degree);
                        if (trait != null)
                        {
                            sortedTraits.Add(trait);
                        }
                    }

                    // 添加未在顺序列表中的特性（新添加的特性）
                    foreach (var trait in traits)
                    {
                        if (!sortedTraits.Contains(trait))
                        {
                            sortedTraits.Add(trait);
                        }
                    }

                    traits.Clear();
                    foreach (var trait in sortedTraits)
                    {
                        traits.Add(trait);
                    }
                }
            }
        }

        /// <summary>
        /// 清理无效的角色数据（角色已死亡或被移除）
        /// </summary>
        public void CleanupInvalidPawns()
        {
            if (Current.Game == null) return;

            // 获取所有有效的角色ID
            HashSet<int> validPawnIds = new HashSet<int>();
            foreach (var map in Current.Game.Maps)
            {
                foreach (var pawn in map.mapPawns.AllPawns)
                {
                    validPawnIds.Add(pawn.thingIDNumber);
                }
            }

            // 清理无效的排序模式
            var invalidModes = pawnSortModes.Where(kvp => !validPawnIds.Contains(kvp.Key)).ToList();
            foreach (var kvp in invalidModes)
            {
                pawnSortModes.Remove(kvp.Key);
            }

            // 清理无效的特性顺序
            var invalidOrders = pawnTraitOrders.Where(kvp => !validPawnIds.Contains(kvp.Key)).ToList();
            foreach (var kvp in invalidOrders)
            {
                pawnTraitOrders.Remove(kvp.Key);
            }
        }
    }
}

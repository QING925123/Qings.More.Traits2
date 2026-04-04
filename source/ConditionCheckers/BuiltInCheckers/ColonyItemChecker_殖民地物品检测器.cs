using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 殖民地物品检测模式
    /// </summary>
    public enum ColonyItemCheckMode
    {
        /// <summary>
        /// 检测物品数量是否在范围内
        /// </summary>
        CountInRange,

        /// <summary>
        /// 检测物品数量是否大于最小值
        /// </summary>
        CountAboveMin,

        /// <summary>
        /// 检测物品数量是否小于最大值
        /// </summary>
        CountBelowMax,

        /// <summary>
        /// 检测是否有该物品
        /// </summary>
        HasItem
    }

    /// <summary>
    /// 殖民地物品检测器
    /// 检测殖民地特定物品数量（通用物品检测）
    /// </summary>
    public class ColonyItemChecker : ConditionCheckerBase
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public override string CheckerId => "ColonyItemChecker";

        /// <summary>
        /// 检测模式
        /// </summary>
        public ColonyItemCheckMode Mode { get; set; } = ColonyItemCheckMode.HasItem;

        /// <summary>
        /// 物品Def名称
        /// </summary>
        public string ItemDefName { get; set; } = "";

        /// <summary>
        /// 最小数量
        /// </summary>
        public int MinCount { get; set; } = 0;

        /// <summary>
        /// 最大数量（-1表示无限制）
        /// </summary>
        public int MaxCount { get; set; } = -1;

        /// <summary>
        /// 是否只检测已放置的物品（不包括存储区的）
        /// </summary>
        public bool CheckSpawnedOnly { get; set; } = false;

        /// <summary>
        /// 是否只检测玩家基地地图
        /// </summary>
        public bool CheckPlayerHomeOnly { get; set; } = true;

        /// <summary>
        /// 缓存的物品Def
        /// </summary>
        private ThingDef cachedItemDef = null;

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 缓存的物品数量
        /// </summary>
        private int cachedCount = 0;

        /// <summary>
        /// 缓存间隔（ticks）
        /// </summary>
        private const int CacheInterval = 2500;

        /// <summary>
        /// 执行检测
        /// </summary>
        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (string.IsNullOrEmpty(ItemDefName))
                return false;

            // 初始化或获取物品Def
            if (cachedItemDef == null)
            {
                cachedItemDef = DefDatabase<ThingDef>.GetNamedSilentFail(ItemDefName);
                if (cachedItemDef == null)
                    return false;
            }

            // 获取物品数量（使用缓存）
            int count = GetCachedItemCount();

            // 将物品数量存储到上下文中，供调用方使用
            context.SetExtraData("itemCount", count);

            switch (Mode)
            {
                case ColonyItemCheckMode.CountInRange:
                    return CheckCountInRange(count, context);

                case ColonyItemCheckMode.CountAboveMin:
                    return CheckCountAboveMin(count, context);

                case ColonyItemCheckMode.CountBelowMax:
                    return CheckCountBelowMax(count, context);

                case ColonyItemCheckMode.HasItem:
                    return CheckHasItem(count, context);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 获取缓存的物品数量
        /// </summary>
        private int GetCachedItemCount()
        {
            // 检查缓存是否有效
            if (GenTicks.TicksGame < lastCheckTick + CacheInterval && lastCheckTick != -1)
            {
                return cachedCount;
            }

            // 更新缓存
            lastCheckTick = GenTicks.TicksGame;
            cachedCount = CalculateItemCount();

            return cachedCount;
        }

        /// <summary>
        /// 计算物品总数量
        /// </summary>
        private int CalculateItemCount()
        {
            int total = 0;

            // 获取要检查的地图
            IEnumerable<Map> mapsToCheck = CheckPlayerHomeOnly
                ? Find.Maps.Where(m => m.IsPlayerHome)
                : Find.Maps;

            foreach (Map map in mapsToCheck)
            {
                if (map?.listerThings == null)
                    continue;

                var things = map.listerThings.ThingsOfDef(cachedItemDef);
                if (things == null)
                    continue;

                if (CheckSpawnedOnly)
                {
                    // 只计算已放置的物品
                    total += things.Where(t => t?.Spawned == true).Sum(t => t.stackCount);
                }
                else
                {
                    // 计算所有物品（包括存储区的）
                    total += things.Where(t => t?.Spawned == true || t?.IsInAnyStorage() == true).Sum(t => t.stackCount);
                }
            }

            return total;
        }

        /// <summary>
        /// 检测数量是否在范围内
        /// </summary>
        private bool CheckCountInRange(int count, ConditionCheckContext context)
        {
            if (count < MinCount)
                return false;

            if (MaxCount > 0 && count > MaxCount)
                return false;

            context.ResultDetail = $"{cachedItemDef.LabelCap} 数量: {count}（范围: {MinCount}-{MaxCount}）";
            return true;
        }

        /// <summary>
        /// 检测数量是否大于最小值
        /// </summary>
        private bool CheckCountAboveMin(int count, ConditionCheckContext context)
        {
            if (count > MinCount)
            {
                context.ResultDetail = $"{cachedItemDef.LabelCap} 数量: {count}（大于 {MinCount}）";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测数量是否小于最大值
        /// </summary>
        private bool CheckCountBelowMax(int count, ConditionCheckContext context)
        {
            if (MaxCount <= 0)
                return true;

            if (count < MaxCount)
            {
                context.ResultDetail = $"{cachedItemDef.LabelCap} 数量: {count}（小于 {MaxCount}）";
                return true;
            }
            return false;
        }

        /// <summary>
        /// 检测是否有该物品
        /// </summary>
        private bool CheckHasItem(int count, ConditionCheckContext context)
        {
            if (count > 0)
            {
                context.ResultDetail = $"拥有 {cachedItemDef.LabelCap}: {count}";
                return true;
            }
            return false;
        }
    }
}

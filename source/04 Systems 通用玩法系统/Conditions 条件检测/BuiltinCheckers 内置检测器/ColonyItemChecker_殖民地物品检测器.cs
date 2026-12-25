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

            return Mode switch
            {
                ColonyItemCheckMode.CountInRange => CheckCountInRange(count, context),
                ColonyItemCheckMode.CountAboveMin => CheckCountAboveMin(count, context),
                ColonyItemCheckMode.CountBelowMax => CheckCountBelowMax(count, context),
                ColonyItemCheckMode.HasItem => CheckHasItem(count, context),
                _ => false,
            };
        }

        /// <summary>
        /// 获取当前位置下该物品的缓存数量（不依赖 ConditionCheckContext；
        /// 供需要把数量当参数传入 ThoughtState 等场景直接调用，避免被基类 Tick 缓存短路）
        /// </summary>
        public int GetCurrentCachedCount()
        {
            if (cachedItemDef == null)
            {
                if (string.IsNullOrEmpty(ItemDefName))
                    return 0;

                cachedItemDef = DefDatabase<ThingDef>.GetNamedSilentFail(ItemDefName);
                if (cachedItemDef == null)
                    return 0;
            }

            return GetCachedItemCount();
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
            var maps = Find.Maps;
            if (maps == null)
                return 0;

            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map?.listerThings == null)
                    continue;
                if (CheckPlayerHomeOnly && !map.IsPlayerHome)
                    continue;

                var things = map.listerThings.ThingsOfDef(cachedItemDef);
                if (things == null)
                    continue;

                int count = things.Count;
                for (int i = 0; i < count; i++)
                {
                    Thing t = things[i];
                    if (t == null)
                        continue;

                    if (CheckSpawnedOnly)
                    {
                        // 只计算已放置的物品
                        if (t.Spawned)
                            total += t.stackCount;
                    }
                    else
                    {
                        // 计算所有物品（包括存储区的）
                        if (t.Spawned || t.IsInAnyStorage())
                            total += t.stackCount;
                    }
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

            return true;
        }

        /// <summary>
        /// 检测数量是否大于最小值
        /// </summary>
        private bool CheckCountAboveMin(int count, ConditionCheckContext context)
        {
            if (count > MinCount)
            {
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
                return true;
            }
            return false;
        }
    }
}

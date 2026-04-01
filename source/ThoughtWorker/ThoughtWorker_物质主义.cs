using HarmonyLib;
using RimWorld;
using System.Linq;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 物质主义特性的心情系统
    /// 包含：
    /// 1. ThoughtWorker_WZZY_Silver - 白银数量检测心情（持续性心情）
    /// 2. Dialog_Trade_Close_Patch - 交易完成后的临时心情
    /// </summary>

    #region 白银数量检测心情（持续性心情）

    /// <summary>
    /// 物质主义特性 - 白银数量检测心情
    /// 根据殖民地白银数量调整心情：
    /// - 白银 < 3000：心情 -10（财富匮乏）
    /// - 白银 3000-10000：心情 0（财富适中）
    /// - 白银 > 10000：心情 +5（财富充裕）
    /// </summary>
    public class ThoughtWorker_WZZY_Silver : ThoughtWorker
    {
        // 缓存物质主义特性定义
        private static readonly TraitDef wzzzTraitDef;

        // 白银数量阈值常量
        private const int SilverThreshold_Low = 3000;      // 低阈值
        private const int SilverThreshold_High = 10000;    // 高阈值

        // 缓存相关变量
        private static int lastSilverCheckTick = -1;
        private static int cachedSilverCount = 0;
        private const int CacheInterval = 2500; // 每2500刻（约42秒）更新一次缓存

        // 静态构造函数初始化缓存
        static ThoughtWorker_WZZY_Silver()
        {
            wzzzTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_WZZY");
        }

        /// <summary>
        /// 获取当前心情状态
        /// </summary>
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            // 基础检查
            if (p == null || !p.IsColonist)
                return ThoughtState.Inactive;

            // 快速检查：如果物质主义特性定义不存在，直接返回
            if (wzzzTraitDef == null)
                return ThoughtState.Inactive;

            // 检查是否拥有物质主义特性
            if (p.story?.traits == null || !p.story.traits.HasTrait(wzzzTraitDef))
                return ThoughtState.Inactive;

            // 计算白银数量（使用缓存优化性能）
            int silverCount = GetCachedSilverCount();

            // 返回对应阶段的心情状态
            return ThoughtState.ActiveAtStage(GetStageIndex(silverCount));
        }

        /// <summary>
        /// 根据白银数量获取心情阶段索引
        /// </summary>
        private int GetStageIndex(int silverCount)
        {
            if (silverCount < SilverThreshold_Low)
                return 0; // 财富匮乏：心情 -10
            else if (silverCount <= SilverThreshold_High)
                return 1; // 财富适中：心情 0
            else
                return 2; // 财富充裕：心情 +5
        }

        /// <summary>
        /// 获取缓存的白银数量（优化性能）
        /// </summary>
        private int GetCachedSilverCount()
        {
            // 检查缓存是否有效
            if (GenTicks.TicksGame < lastSilverCheckTick + CacheInterval && lastSilverCheckTick != -1)
            {
                return cachedSilverCount;
            }

            // 更新缓存
            lastSilverCheckTick = GenTicks.TicksGame;
            cachedSilverCount = CalculateSilverCount();

            return cachedSilverCount;
        }

        /// <summary>
        /// 计算殖民地白银总数量
        /// </summary>
        private int CalculateSilverCount()
        {
            ThingDef silverDef = ThingDefOf.Silver;
            int total = 0;

            // 遍历所有玩家基地地图
            foreach (Map map in Find.Maps.Where(m => m.IsPlayerHome))
            {
                if (map?.listerThings == null) continue;

                // 统计地图上所有白银（包括存储的和放置的）
                total += map.listerThings.ThingsOfDef(silverDef)?
                    .Where(t => t?.Spawned == true || t?.IsInAnyStorage() == true)
                    .Sum(t => t.stackCount) ?? 0;
            }

            return total;
        }
    }

    #endregion

    #region 交易完成后的临时心情

    /// <summary>
    /// 物质主义特性 - 交易完成后的临时心情
    /// 补丁：Dialog_Trade.Close 方法
    /// 效果：交易完成后获得 +8 心情，持续1天，可叠加3次
    /// </summary>
    [HarmonyPatch(typeof(Dialog_Trade), nameof(Dialog_Trade.Close))]
    public static class Dialog_Trade_Close_Patch
    {
        // 缓存物质主义特性定义
        private static readonly TraitDef wzzzTraitDef;
        private static readonly ThoughtDef tradeJoyThoughtDef;

        // 静态构造函数初始化缓存
        static Dialog_Trade_Close_Patch()
        {
            wzzzTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail("QING_WZZY");
            tradeJoyThoughtDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("QING_WZZY_TradeJoy");
        }

        /// <summary>
        /// 后置补丁：交易完成后给物质主义特性的殖民者添加临时心情
        /// </summary>
        public static void Postfix(Dialog_Trade __instance)
        {
            // 基础检查
            if (__instance == null)
                return;

            // 快速检查：如果特性定义或心情定义不存在，直接返回
            if (wzzzTraitDef == null || tradeJoyThoughtDef == null)
                return;

            // 获取交易谈判者
            Pawn playerNegotiator = TradeSession.playerNegotiator;
            if (playerNegotiator == null || playerNegotiator.health?.hediffSet == null)
                return;

            // 检查谈判者是否拥有物质主义特性
            if (playerNegotiator.story?.traits == null || 
                !playerNegotiator.story.traits.HasTrait(wzzzTraitDef))
                return;

            // 检查是否有心情系统
            if (playerNegotiator.needs?.mood?.thoughts?.memories == null)
                return;

            // 给予交易快感心情
            Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(tradeJoyThoughtDef);
            playerNegotiator.needs.mood.thoughts.memories.TryGainMemory(thought);
        }
    }

    #endregion
}

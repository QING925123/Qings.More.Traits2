using HarmonyLib;
using RimWorld;
using Verse;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace QING_Traits
{
    /// <summary>
    /// 匠师同盟品质提升补丁
    /// 当匠师同盟达到5级时，有5%几率提升建筑和制造物品等级+1
    /// </summary>
    public static class CraftsmanAlliance_QualityPatch
    {
        // 缓存Hediff定义 - 设置为只读
        private static readonly HediffDef craftsmanAllianceDef;

        // 品质提升几率常量
        private const float QUALITY_IMPROVE_CHANCE = 0.05f;

        // 静态构造函数初始化缓存
        static CraftsmanAlliance_QualityPatch()
        {
            craftsmanAllianceDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_CraftsmanAlliance");
        }

        /// <summary>
        /// 检查是否有任何殖民者拥有匠师同盟状态且达到5级
        /// 使用缓存机制减少性能开销
        /// </summary>
        public static bool HasCraftsmanAllianceMaxLevel()
        {
            if (craftsmanAllianceDef == null)
            {
                return false;
            }

            // 检查所有殖民地中的殖民者
            foreach (Map map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn?.health?.hediffSet != null)
                    {
                        Hediff allianceHediff = pawn.health.hediffSet.GetFirstHediffOfDef(craftsmanAllianceDef);
                        if (allianceHediff != null && allianceHediff.Severity >= 1.0f)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 尝试提升品质
        /// </summary>
        public static bool TryImproveQuality(CompQuality compQuality, Pawn worker, Thing product)
        {
            if (compQuality == null || worker == null)
            {
                return false;
            }

            // 使用常量定义的几率提升品质
            if (Rand.Value < QUALITY_IMPROVE_CHANCE)
            {
                QualityCategory currentQuality = compQuality.Quality;

                // 如果品质不是传奇（Legendary），则提升一级
                if (currentQuality < QualityCategory.Legendary)
                {
                    QualityCategory newQuality = currentQuality + 1;
                    compQuality.SetQuality(newQuality, ArtGenerationContext.Colony);

                    // 记录日志用于调试（仅在开发模式）
                    if (Prefs.DevMode)
                    {
                        Log.Message($"[QING_CraftsmanAlliance] {worker.LabelShort} improved {product.LabelCap} quality from {currentQuality} to {newQuality}");
                    }

                    // 如果制造出传奇品质，发送消息通知玩家
                    if (newQuality == QualityCategory.Legendary && worker.IsColonistPlayerControlled)
                    {
                        Messages.Message(
                            "QING_CraftsmanAlliance_LegendaryCrafted".Translate(worker.LabelShort, product.LabelCap),
                            worker,
                            MessageTypeDefOf.PositiveEvent
                        );
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 建筑品质提升补丁 - 静态标记
    /// </summary>
    public static class CraftsmanAlliance_BuildingQualityPatch
    {
        /// <summary>
        /// 静态标记：当前是否应该提升建筑品质
        /// </summary>
        private static bool shouldBoostQuality = false;

        /// <summary>
        /// 静态标记：当前的建造者
        /// </summary>
        private static Pawn currentWorker = null;

        /// <summary>
        /// 补丁1：前置补丁 Frame.CompleteConstruction，检查匠师同盟等级
        /// </summary>
        [HarmonyPatch(typeof(Frame), nameof(Frame.CompleteConstruction))]
        private static class Frame_CompleteConstruction_Patch
        {
            [HarmonyPrefix]
            private static void Prefix(Frame __instance, Pawn worker)
            {
                // 重置标记
                shouldBoostQuality = false;
                currentWorker = null;

                // 检查建造者是否有效
                if (worker == null)
                {
                    return;
                }

                // 检查是否有任何殖民者拥有匠师同盟状态且达到5级
                if (!CraftsmanAlliance_QualityPatch.HasCraftsmanAllianceMaxLevel())
                {
                    return;
                }

                // 设置标记
                shouldBoostQuality = true;
                currentWorker = worker;

                if (Prefs.DevMode)
                {
                    Log.Message($"[QING_CraftsmanAlliance] 检测到建造者 {worker.LabelShort}，准备尝试提升建筑品质");
                }
            }

            [HarmonyPostfix]
            private static void Postfix()
            {
                // 建造完成后重置标记，避免影响后续操作
                shouldBoostQuality = false;
                currentWorker = null;
            }
        }

        /// <summary>
        /// 补丁2：后置补丁 Building.SpawnSetup，在建筑生成后提升品质
        /// </summary>
        [HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
        private static class Building_SpawnSetup_Patch
        {
            [HarmonyPostfix]
            private static void Postfix(Building __instance, Map map, bool respawningAfterLoad)
            {
                // 如果是从存档加载，或者标记未激活，则不处理
                if (respawningAfterLoad || !shouldBoostQuality || currentWorker == null)
                {
                    return;
                }

                // 检查建筑是否有品质组件
                CompQuality compQuality = __instance.TryGetComp<CompQuality>();
                if (compQuality == null)
                {
                    return;
                }

                // 检查建筑是否属于玩家阵营
                if (__instance.Faction != Faction.OfPlayer)
                {
                    return;
                }

                // 尝试提升品质
                CraftsmanAlliance_QualityPatch.TryImproveQuality(compQuality, currentWorker, __instance);
            }
        }
    }

    /// <summary>
    /// 制作品质提升补丁 - 手动注册
    /// </summary>
    public static class CraftsmanAlliance_CraftingQualityPatch
    {
        /// <summary>
        /// 手动注册补丁
        /// </summary>
        public static void RegisterPatch(Harmony harmony)
        {
            try
            {
                // 获取目标方法
                MethodInfo targetMethod = AccessTools.Method(typeof(GenRecipe), "MakeRecipeProducts");
                if (targetMethod == null)
                {
                    Log.Error("[QING_CraftsmanAlliance] Cannot find GenRecipe.MakeRecipeProducts method");
                    return;
                }

                // 获取补丁方法
                MethodInfo postfixMethod = AccessTools.Method(typeof(CraftsmanAlliance_CraftingQualityPatch), "Postfix");
                if (postfixMethod == null)
                {
                    Log.Error("[QING_CraftsmanAlliance] Cannot find Postfix method");
                    return;
                }

                // 手动应用补丁
                harmony.Patch(targetMethod, null, new HarmonyMethod(postfixMethod));

                if (Prefs.DevMode)
                {
                    Log.Message("[QING_CraftsmanAlliance] Crafting quality patch registered successfully");
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_CraftsmanAlliance] Error registering crafting quality patch: {ex.Message}");
            }
        }

        /// <summary>
        /// 后置补丁：在生成配方产品后调整品质
        /// 修复：将IEnumerable转换为List，避免延迟执行导致品质被覆盖
        /// </summary>
        public static void Postfix(ref IEnumerable<Thing> __result, Pawn worker)
        {
            // 检查工人是否存在
            if (worker == null)
            {
                return;
            }

            // 检查是否有任何殖民者拥有匠师同盟状态且达到5级
            if (!CraftsmanAlliance_QualityPatch.HasCraftsmanAllianceMaxLevel())
            {
                return;
            }

            // 关键修复：将IEnumerable转换为List，避免延迟执行问题
            List<Thing> resultList = [.. __result];

            // 遍历所有生成的产品
            for (int i = 0; i < resultList.Count; i++)
            {
                Thing thing = resultList[i];

                // 检查物品是否有品质属性（如武器、装备、艺术品等）
                CompQuality compQuality = thing.TryGetComp<CompQuality>();
                if (compQuality != null)
                {
                    // 尝试提升品质
                    CraftsmanAlliance_QualityPatch.TryImproveQuality(compQuality, worker, thing);
                }
            }

            // 关键修复：将修改后的列表重新赋值，确保品质修改持久化
            __result = resultList;
        }
    }
}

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
    ///
    /// 状态查询：通过 BondStageState 追踪器，无需自行扫描殖民者
    /// </summary>
    public static class CraftsmanAlliance_QualityPatch
    {
        // 羁绊 DefName 常量
        internal const string BondDefName = "QING_CraftsmanAlliance";

        // 品质提升几率常量
        private const float QUALITY_IMPROVE_CHANCE = 0.05f;

        /// <summary>
        /// 尝试提升品质
        /// </summary>
        public static bool TryImproveQuality(CompQuality compQuality, Pawn worker, Thing product)
        {
            if (compQuality == null || worker == null)
            {
                return false;
            }

            // 使用联机兼容的确定性随机数，确保联机同步
            if (MPSafeRandom.Value(worker, "CraftQualityImprove") < QUALITY_IMPROVE_CHANCE)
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
                        LogUtil.Message($"[QING_CraftsmanAlliance] {worker.LabelShort} improved {product.LabelCap} quality from {currentQuality} to {newQuality}");
                    }

                    // 如果制造出传奇品质，发送消息通知玩家
                    if (newQuality == QualityCategory.Legendary && worker.IsColonistPlayerControlled && Qing_Mod.Settings.ShowLegendaryCraftNotifications)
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
            private static void Prefix(Pawn worker)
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
                if (!BondStageState.IsSeverityAtLeast(CraftsmanAlliance_QualityPatch.BondDefName, 1.0f))
                {
                    return;
                }

                // 设置标记
                shouldBoostQuality = true;
                currentWorker = worker;

                if (Prefs.DevMode)
                {
                    LogUtil.Message($"[QING_CraftsmanAlliance] 检测到建造者 {worker.LabelShort}，准备尝试提升建筑品质");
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
            private static void Postfix(Building __instance, bool respawningAfterLoad)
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

}

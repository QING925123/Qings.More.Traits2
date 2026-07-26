using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// Harmony补丁：为鸿图华构特性添加建筑品质+1效果
    /// </summary>
    internal static class 鸿图华构效果
    {
        /// <summary>
        /// 静态标记：当前建造者是否有鸿图华构特性
        /// </summary>
        private static bool shouldBoostQuality = false;

        /// <summary>
        /// 静态标记：当前的建造者（用于记录日志）
        /// </summary>
        private static Pawn currentWorker = null;

        /// <summary>
        /// 补丁1：前置补丁 Frame.CompleteConstruction，检查建造者是否有特性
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
                if (worker == null || worker.story == null || worker.story.traits == null)
                {
                    return;
                }

                // 检查建造者是否有鸿图华构特性
                foreach (Trait trait in worker.story.traits.allTraits)
                {
                    if (trait.def == QING_TraitsDefOf.QING_HTHG)
                    {
                        shouldBoostQuality = true;
                        currentWorker = worker;
                        LogUtil.Message($"[鸿图华构] 检测到建造者 {worker.LabelShort} 有特性，准备提升品质");
                        break;
                    }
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

                // 获取当前品质
                QualityCategory currentQuality = compQuality.Quality;

                // 如果品质不是传奇（Legendary），则提升一级
                if (currentQuality < QualityCategory.Legendary)
                {
                    QualityCategory newQuality = currentQuality + 1;
                    compQuality.SetQuality(newQuality, ArtGenerationContext.Colony);

                    // 记录日志用于调试
                    LogUtil.Message($"[鸿图华构] {currentWorker.LabelShort} 将 {__instance.LabelCap} 的品质从 {currentQuality} 提升到 {newQuality}");

                    // 如果制造出传奇品质，发送消息通知玩家
                    if (newQuality == QualityCategory.Legendary && currentWorker.IsColonistPlayerControlled && Qing_Mod.Settings.ShowLegendaryCraftNotifications)
                    {
                        Messages.Message(
                            "QING_HTHG_LegendaryConstructed".Translate(currentWorker.LabelShort, __instance.LabelCap),
                            currentWorker,
                            MessageTypeDefOf.PositiveEvent
                        );
                    }
                }
            }
        }
    }
}

using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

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
        [QingPatchOwner("Trait")]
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
                    if (trait is { Suppressed: false } && trait.def == QING_TraitsDefOf.QING_HTHG)
                    {
                        shouldBoostQuality = true;
                        currentWorker = worker;
                        LogUtil.Message($"[鸿图华构] 检测到建造者 {worker.LabelShort} 有特性，准备提升品质");
                        break;
                    }
                }
            }

            [HarmonyFinalizer]
            private static void Finalizer()
            {
                // 收尾补丁：无论建造成功与否都会执行，重置标记
                // 使用 Finalizer 而非 Postfix，防止方法抛异常时静态标记泄漏，
                // 避免误给后续无关建筑提升品质
                shouldBoostQuality = false;
                currentWorker = null;
            }
        }

        /// <summary>
        /// 补丁2：后置补丁 Building.SpawnSetup，在建筑生成后提升品质
        /// </summary>
        [HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
        [QingPatchOwner("Trait")]
        private static class Building_SpawnSetup_Patch
        {
            [HarmonyPostfix]
            private static void Postfix(Building __instance, bool respawningAfterLoad)
            {
                // 防御：从存档加载、标记未激活、实例为空时直接跳过
                if (respawningAfterLoad || !shouldBoostQuality || currentWorker == null || __instance == null)
                {
                    return;
                }

                // 防御：玩家阵营尚未初始化时跳过（避免早期加载阶段误判）
                if (Faction.OfPlayer == null || __instance.Faction != Faction.OfPlayer)
                {
                    return;
                }

                try
                {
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

                        // 如果制造出传奇品质，发送消息通知玩家（防御：设置可能未初始化）
                        if (newQuality == QualityCategory.Legendary && currentWorker.IsColonistPlayerControlled
                            && (Qing_Mod.Settings?.ShowLegendaryCraftNotifications ?? false))
                        {
                            Messages.Message(
                                "QING_HTHG_LegendaryConstructed".Translate(currentWorker.LabelShort, __instance.LabelCap),
                                currentWorker,
                                MessageTypeDefOf.PositiveEvent
                            );
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 防御：Building.SpawnSetup 是建筑生成核心路径，本补丁异常不应中断建筑生成
                    LogUtil.Warning($"[鸿图华构] 建筑品质提升异常：{ex}");
                }
            }
        }
    }
}

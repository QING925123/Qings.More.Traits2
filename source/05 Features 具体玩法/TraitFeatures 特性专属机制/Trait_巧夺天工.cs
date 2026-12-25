using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// Harmony补丁：为巧夺天工特性添加制作品质+1效果
    /// </summary>
    [HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
    [QingPatchOwner("Trait")]
    internal static class 巧夺天工效果
    {
        /// <summary>
        /// 后置补丁：在生成配方产品后调整品质
        /// </summary>
        [HarmonyPostfix]
        private static void MakeRecipeProducts_Postfix(
            ref IEnumerable<Thing> __result,
            Pawn worker)
        {
            // 防御：工人或产物集合为空时直接跳过，避免集合展开时 NRE
            if (worker == null || worker.story == null || worker.story.traits == null || __result == null)
            {
                return;
            }

            try
            {
                // 检查工人是否拥有巧夺天工特性
                bool hasQDTG = false;
                foreach (Trait trait in worker.story.traits.allTraits)
                {
                    if (trait is { Suppressed: false } && trait.def == QING_TraitsDefOf.QING_QDTG)
                    {
                        hasQDTG = true;
                        break;
                    }
                }

                if (!hasQDTG)
                {
                    return;
                }

                // 遍历所有生成的产品
                List<Thing> resultList = [.. __result];
                bool legendaryCreated = false;

                for (int i = 0; i < resultList.Count; i++)
                {
                    Thing thing = resultList[i];

                    // 防御：跳过空物品
                    if (thing == null)
                    {
                        continue;
                    }

                    // 检查物品是否有品质属性（如武器、装备、艺术品等）
                    CompQuality compQuality = thing.TryGetComp<CompQuality>();
                    if (compQuality != null)
                    {
                        // 获取当前品质
                        QualityCategory currentQuality = compQuality.Quality;

                        // 如果品质不是传奇（Legendary），则提升一级
                        if (currentQuality < QualityCategory.Legendary)
                        {
                            QualityCategory newQuality = currentQuality + 1;
                            compQuality.SetQuality(newQuality, ArtGenerationContext.Colony);

                            // 记录日志用于调试
                            LogUtil.Message($"[巧夺天工] {worker.LabelShort} 将 {thing.LabelCap} 的品质从 {currentQuality} 提升到 {newQuality}");

                            // 检查是否制造出传奇品质
                            if (newQuality == QualityCategory.Legendary)
                            {
                                legendaryCreated = true;
                            }
                        }
                    }
                }

                // 只有当制造出传奇品质时才发送消息通知玩家（防御：设置可能未初始化）
                if (legendaryCreated && worker.IsColonistPlayerControlled
                    && (Qing_Mod.Settings?.ShowLegendaryCraftNotifications ?? false))
                {
                    Messages.Message(
                        "QING_QDTG_LegendaryCrafted".Translate(worker.LabelShort),
                        worker,
                        MessageTypeDefOf.PositiveEvent
                    );
                }

                __result = resultList;
            }
            catch (Exception ex)
            {
                // 防御：本补丁挂在 GenRecipe.MakeRecipeProducts 后置，异常不应破坏制作流程
                LogUtil.Warning($"[巧夺天工] 制作品质提升补丁执行异常（不影响产物）：{ex}");
            }
        }
    }
}

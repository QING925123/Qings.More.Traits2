using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace QING_Traits.PatchSystem.Crafting
{
    /// <summary>
    /// 制作管理模块 - 统一处理所有与制作相关的补丁
    /// 包括：匠师同盟制作品质提升（制造配方产物 + 建筑品质）等
    /// </summary>
    public class PatchManager_Crafting_制作管理 : IPatchModule
    {
        public string ModuleName => "Crafting";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注册匠师同盟制造品质提升补丁（GenRecipe.MakeRecipeProducts 后置）
            CraftsmanAlliance_RecipeQualityPatch.RegisterPatch(harmony);

            // 注册匠师同盟建筑品质提升补丁（Frame.CompleteConstruction + Building.SpawnSetup）
            CraftsmanAlliance_BuildingQualityPatch.RegisterPatch(harmony);
        }

        public void Unpatch(Harmony harmony)
        {
            // 移除匠师同盟制造品质提升补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(GenRecipe), "MakeRecipeProducts"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );

            // 移除匠师同盟建筑品质提升补丁
            CraftsmanAlliance_BuildingQualityPatch.Unpatch(harmony);
        }

        /// <summary>
        /// 匠师同盟品质提升核心逻辑
        /// 当匠师同盟羁绊达到5级时，有5%几率提升制造和建造物品等级+1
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
            /// <param name="compQuality">物品的品质组件</param>
            /// <param name="worker">制作/建造者</param>
            /// <param name="product">产物</param>
            /// <returns>是否成功提升</returns>
            public static bool TryImproveQuality(CompQuality compQuality, Pawn worker, Thing product)
            {
                if (compQuality == null || worker == null || product == null)
                {
                    return false;
                }

                try
                {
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

                            // 如果制造出传奇品质，发送消息通知玩家（防御：设置可能未初始化）
                            if (newQuality == QualityCategory.Legendary && worker.IsColonistPlayerControlled
                                && (Qing_Mod.Settings?.ShowLegendaryCraftNotifications ?? false))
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
                }
                catch (Exception ex)
                {
                    // 防御：品质提升失败不应中断制作/建造核心流程
                    LogUtil.Warning($"[QING_CraftsmanAlliance] 品质提升执行异常：{ex.Message}");
                }

                return false;
            }
        }

        /// <summary>
        /// 补丁：匠师同盟制造品质提升
        /// 后置补丁 GenRecipe.MakeRecipeProducts，遍历生成的配方产品并尝试提升品质
        /// 注意：必须将 IEnumerable 转为 List 再操作，避免延迟执行导致品质被覆盖
        /// </summary>
        public static class CraftsmanAlliance_RecipeQualityPatch
        {
            /// <summary>
            /// 注册补丁
            /// </summary>
            public static void RegisterPatch(Harmony harmony)
            {
                MethodInfo targetMethod = AccessTools.Method(typeof(GenRecipe), "MakeRecipeProducts");
                if (targetMethod == null)
                {
                    LogUtil.Error("[QING_CraftsmanAlliance] 找不到 GenRecipe.MakeRecipeProducts 方法，制造品质提升补丁注册失败");
                    return;
                }

                MethodInfo postfixMethod = AccessTools.Method(typeof(CraftsmanAlliance_RecipeQualityPatch), nameof(Postfix));
                harmony.Patch(targetMethod, null, new HarmonyMethod(postfixMethod));
            }

            /// <summary>
            /// 后置补丁：在生成配方产品后调整品质
            /// </summary>
            public static void Postfix(ref IEnumerable<Thing> __result, Pawn worker)
            {
                // 防御：工人或产物集合为空时直接跳过，避免集合展开时 NRE
                if (worker == null || __result == null)
                {
                    return;
                }

                // 检查是否有任何殖民者拥有匠师同盟状态且达到5级
                if (!BondStageState.IsSeverityAtLeast(CraftsmanAlliance_QualityPatch.BondDefName, 1.0f))
                {
                    return;
                }

                try
                {
                    // 关键修复：将IEnumerable转换为List，避免延迟执行问题
                    List<Thing> resultList = [.. __result];

                    // 遍历所有生成的产品
                    for (int i = 0; i < resultList.Count; i++)
                    {
                        Thing thing = resultList[i];
                        if (thing == null)
                        {
                            continue;
                        }

                        // 检查物品是否有品质属性（如武器、装备、艺术品等）
                        CompQuality compQuality = thing.TryGetComp<CompQuality>();
                        if (compQuality != null)
                        {
                            // 尝试提升品质（内部已有防御性处理）
                            CraftsmanAlliance_QualityPatch.TryImproveQuality(compQuality, worker, thing);
                        }
                    }

                    // 关键修复：将修改后的列表重新赋值，确保品质修改持久化
                    __result = resultList;
                }
                catch (Exception ex)
                {
                    // 防御：本补丁挂在 GenRecipe.MakeRecipeProducts 后置，异常不应破坏制作流程
                    LogUtil.Warning($"[QING_CraftsmanAlliance] 制造品质提升补丁执行异常（不影响产物）：{ex.Message}");
                }
            }
        }

        /// <summary>
        /// 补丁：匠师同盟建筑品质提升
        /// 通过静态标记传递状态：Frame.CompleteConstruction 前置检查匠师同盟等级并标记，
        /// Building.SpawnSetup 后置根据标记提升建筑品质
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
            private static Pawn currentWorker;

            /// <summary>
            /// 注册补丁
            /// </summary>
            public static void RegisterPatch(Harmony harmony)
            {
                harmony.Patch(
                    AccessTools.Method(typeof(Frame), nameof(Frame.CompleteConstruction)),
                    prefix: new HarmonyMethod(typeof(CraftsmanAlliance_BuildingQualityPatch), nameof(CompleteConstruction_Prefix)),
                    finalizer: new HarmonyMethod(typeof(CraftsmanAlliance_BuildingQualityPatch), nameof(CompleteConstruction_Finalizer))
                );

                harmony.Patch(
                    AccessTools.Method(typeof(Building), nameof(Building.SpawnSetup)),
                    postfix: new HarmonyMethod(typeof(CraftsmanAlliance_BuildingQualityPatch), nameof(SpawnSetup_Postfix))
                );
            }

            /// <summary>
            /// 反注册补丁
            /// </summary>
            public static void Unpatch(Harmony harmony)
            {
                harmony.Unpatch(
                    AccessTools.Method(typeof(Frame), nameof(Frame.CompleteConstruction)),
                    HarmonyPatchType.Prefix,
                    harmony.Id
                );
                harmony.Unpatch(
                    AccessTools.Method(typeof(Frame), nameof(Frame.CompleteConstruction)),
                    HarmonyPatchType.Finalizer,
                    harmony.Id
                );
                harmony.Unpatch(
                    AccessTools.Method(typeof(Building), nameof(Building.SpawnSetup)),
                    HarmonyPatchType.Postfix,
                    harmony.Id
                );
            }

            /// <summary>
            /// 前置补丁：检查建造者是否有效且匠师同盟达到5级，设置品质提升标记
            /// </summary>
            private static void CompleteConstruction_Prefix(Pawn worker)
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

            /// <summary>
            /// 收尾补丁（Finalizer）：无论建造成功与否都会执行，重置标记
            /// 使用 Finalizer 而非 Postfix，防止方法抛异常时静态标记泄漏，
            /// 避免误给后续无关建筑提升品质
            /// </summary>
            private static void CompleteConstruction_Finalizer()
            {
                shouldBoostQuality = false;
                currentWorker = null;
            }

            /// <summary>
            /// 后置补丁：建筑生成后根据标记提升品质
            /// </summary>
            private static void SpawnSetup_Postfix(Building __instance, bool respawningAfterLoad)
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

                    // 尝试提升品质（内部已有防御性处理）
                    CraftsmanAlliance_QualityPatch.TryImproveQuality(compQuality, currentWorker, __instance);
                }
                catch (Exception ex)
                {
                    // 防御：Building.SpawnSetup 是建筑生成核心路径，本补丁异常不应中断建筑生成
                    LogUtil.Warning($"[QING_CraftsmanAlliance] 建筑品质提升异常：{ex.Message}");
                }
            }
        }
    }
}

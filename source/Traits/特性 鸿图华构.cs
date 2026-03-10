using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// Harmony补丁：为鸿图华构特性添加建筑品质+1效果
    /// </summary>
    [HarmonyPatch(typeof(Building), nameof(Building.SpawnSetup))]
    internal static class 鸿图华构效果
    {
        /// <summary>
        /// 后置补丁：在建筑生成后调整品质
        /// </summary>
        [HarmonyPostfix]
        private static void SpawnSetup_Postfix(Building __instance, Map map, bool respawningAfterLoad)
        {
            // 如果是从存档加载，则不处理
            if (respawningAfterLoad)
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

            // 获取建筑周围的玩家角色
            List<Pawn> nearbyPawns = [];
            if (map != null && map.mapPawns != null)
            {
                foreach (var pawn in map.mapPawns.PawnsInFaction(Faction.OfPlayer))
                {
                    if (pawn != null && pawn.Spawned && !pawn.Dead)
                    {
                        // 检查角色是否在建筑附近（3格范围内）
                        if (pawn.Position.InHorDistOf(__instance.Position, 3))
                        {
                            nearbyPawns.Add(pawn);
                        }
                    }
                }
            }

            // 如果没有找到附近的玩家角色，则不处理
            if (nearbyPawns.Count == 0)
            {
                return;
            }

            // 检查这些角色中是否有鸿图华构特性
            Pawn builderWithTrait = null;
            foreach (var pawn in nearbyPawns)
            {
                if (pawn.story != null && pawn.story.traits != null)
                {
                    foreach (Trait trait in pawn.story.traits.allTraits)
                    {
                        if (trait.def == QING_TraitsDefOf.QING_HTHG)
                        {
                            builderWithTrait = pawn;
                            break;
                        }
                    }
                }

                if (builderWithTrait != null)
                {
                    break;
                }
            }

            // 如果没有找到拥有鸿图华构特性的角色，则不处理
            if (builderWithTrait == null)
            {
                return;
            }

            // 获取当前品质
            QualityCategory currentQuality = compQuality.Quality;

            // 检查建筑的品质是否已经被设置过（如果不是默认值，则可能是被搬运的）
            if (currentQuality != QualityCategory.Normal && currentQuality != QualityCategory.Good)
            {
                return;
            }

            // 如果品质不是传奇（Legendary），则提升一级
            if (currentQuality < QualityCategory.Legendary)
            {
                QualityCategory newQuality = currentQuality + 1;
                compQuality.SetQuality(newQuality, ArtGenerationContext.Colony);

                // 记录日志用于调试
                Log.Message($"[鸿图华构] {builderWithTrait.LabelShort} 将 {__instance.LabelCap} 的品质从 {currentQuality} 提升到 {newQuality}");

                // 如果制造出传奇品质，发送消息通知玩家
                if (newQuality == QualityCategory.Legendary && builderWithTrait.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING_HTHG_LegendaryConstructed".Translate(builderWithTrait.LabelShort, __instance.LabelCap),
                        builderWithTrait,
                        MessageTypeDefOf.PositiveEvent
                    );
                }
            }
        }
    }
}

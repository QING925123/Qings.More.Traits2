using HarmonyLib;
using RimWorld;
using System;
using System.Linq;
using Verse;

namespace QING_Traits
{
    [StaticConstructorOnStartup]
    public static class DeathCyclePatcher
    {
        // 定义可以从XML引用的翻译键
        private static readonly string NoTraitsAvailableKey = "QING.DeathCycle.NoTraitsAvailable";
        private static readonly string TraitGainedKey = "QING.DeathCycle.TraitGained";

        static DeathCyclePatcher()
        {
            var harmony = new Harmony("QING.DeathCycle");
            harmony.Patch(
                original: AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                prefix: new HarmonyMethod(typeof(DeathCyclePatcher), nameof(HandleDeathCycle))
            );
        }

        private static void HandleDeathCycle(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit)
        {
            try
            {
                // 基础验证（人类、在地图、拥有死境循环特性）
                if (__instance == null || !__instance.RaceProps.Humanlike) return;
                if (__instance.Map == null) return;
                if (!__instance.story?.traits?.HasTrait(TraitDef.Named("QING_SJXH")) ?? true) return;

                // 获取角色没有的所有可能特性
                var possibleTraits = DefDatabase<TraitDef>.AllDefsListForReading
                    .Where(t =>
                        t != TraitDef.Named("QING_SJXH") && // 排除自身特性
                        !__instance.story.traits.HasTrait(t) && // 排除已有特性
                        t.degreeDatas != null && t.degreeDatas.Count > 0) // 确保有等级数据
                    .ToList();

                // 进一步过滤：只选择能自然生成的特性（至少有一个等级的刷新率大于0）
                possibleTraits = [.. possibleTraits.Where(t => t.degreeDatas.Any(d => d.commonality > 0))];

                if (!possibleTraits.Any())
                {
                    Messages.Message(
                        NoTraitsAvailableKey.Translate(__instance.LabelShort),
                        __instance,
                        MessageTypeDefOf.NeutralEvent
                    );
                    return;
                }

                // 随机选择一个特性
                var newTrait = possibleTraits.RandomElement();

                // 获取正确的等级和显示名称
                int degree = 0;
                string traitDisplayName = newTrait.LabelCap;

                if (newTrait.degreeDatas != null && newTrait.degreeDatas.Count > 0)
                {
                    // 随机选择一个等级
                    var degreeData = newTrait.degreeDatas.RandomElement();
                    degree = degreeData.degree;

                    // 创建临时Trait对象获取正确的显示名称
                    var tempTrait = new Trait(newTrait, degree);
                    traitDisplayName = tempTrait.LabelCap;
                }

                // 添加特性到角色
                __instance.story.traits.GainTrait(new Trait(newTrait, degree));

                // 构建显示消息
                if (degree != 0)
                {
                    // 使用含等级的翻译键
                    Messages.Message(
                        "QING.DeathCycle.TraitGainedWithDegree".Translate(
                            __instance.LabelShort,
                            traitDisplayName,
                            degree.ToString()
                        ),
                        __instance,
                        MessageTypeDefOf.NeutralEvent
                    );
                }
                else
                {
                    // 使用普通翻译键
                    Messages.Message(
                        TraitGainedKey.Translate(
                            __instance.LabelShort,
                            traitDisplayName
                        ),
                        __instance,
                        MessageTypeDefOf.NeutralEvent
                    );
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"死境循环特性处理出错: {ex}");
            }
        }
    }
}
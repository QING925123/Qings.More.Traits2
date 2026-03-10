using HarmonyLib;
using RimWorld;
using System;
using Verse;

namespace QING_Traits
{
    [StaticConstructorOnStartup]
    public static class BountyHunterPatcher
    {
        // 定义翻译键
        private static readonly string BountyRewardMessageKey = "QING.BountyHunter.RewardMessage";
        private static readonly string ErrorLogKey = "QING.BountyHunter.ErrorLog";

        static BountyHunterPatcher()
        {
            new Harmony("QING.BountyHunter").Patch(
                original: AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                prefix: new HarmonyMethod(typeof(BountyHunterPatcher), nameof(OnPawnKilled))
            );
        }

        private static void OnPawnKilled(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit)
        {
            try
            {
                // 1. 基础验证
                if (__instance == null || !__instance.RaceProps.Humanlike || __instance.MapHeld == null)
                    return;

                // 2. 使用模式匹配简化伤害来源检查
                if (!(dinfo is { Instigator: Pawn killer }) || killer.Dead)
                    return;

                // 3. 特征验证
                if (killer.story?.traits?.HasTrait(TraitDef.Named("QING_SJLR")) != true)
                    return;

                // 4. 生成白银奖励
                var silver = ThingMaker.MakeThing(ThingDefOf.Silver);
                silver.stackCount = 50;

                GenPlace.TryPlaceThing(
                    silver,
                    __instance.PositionHeld,
                    __instance.MapHeld,
                    ThingPlaceMode.Near,
                    (t, _) => t.SetForbidden(true)
                );

                // 5. 游戏内通知（使用翻译键）
                Messages.Message(
                    BountyRewardMessageKey.Translate(killer.LabelShort),
                    MessageTypeDefOf.PositiveEvent
                );
            }
            catch (Exception ex)
            {
                LogUtil.Error(ErrorLogKey.Translate(ex.ToString()));
            }
        }
    }
}
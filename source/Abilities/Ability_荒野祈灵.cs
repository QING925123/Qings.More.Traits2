using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 荒野祈灵技能效果组件
    /// </summary>
    public class CompAbilityEffect_WildernessPrayer : CompAbilityEffect
    {
        // 可治愈的疾病列表
        private static readonly List<string> CurableDiseases =
        [
            "Flu", "Plague", "Malaria", "SleepingSickness",
            "FibrousMechanites", "SensoryMechanites", "GutWorms", "MuscleParasites",
            "Abasia", "AnimalFlu", "AnimalPlague", "OrganDecay",
            "Carcinoma", "HeartAttack", "BadBack", "Frail",
            "Cataract", "Dementia", "Alzheimers", "Asthma",
            "HeartArteryBlockage", "Cirrhosis", "Paralytic abasia",
            "WoundInfection", "LungRot", "ScariaInfection", "FoodPoisoning"
        ];

        // 可能触发的游戏事件列表
        private static readonly List<string> PossibleGameConditions =
        [
            // 极光 - Aurora
            "Aurora",
            // 火山冬天 - VolcanicWinter
            "VolcanicWinter",
            // 日食 - Eclipse
            "Eclipse",
            // 血雨 - BloodRain
            "BloodRain",
            // 闪电风暴 - Flashstorm
            "Flashstorm",
            // 有毒尘埃 - ToxicFallout
            "ToxicFallout",
            // 死亡阴霾 - DeathPall
            "DeathPall",
            // 灰色阴霾 - GrayPall
            "GrayPall",
            // 非自然黑暗 - UnnaturalDarkness
            "UnnaturalDarkness"
        ];

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            if (target.Pawn == null)
            {
                LogUtil.Error("QING.WildernessPrayer.TargetNullError".Translate());
                return;
            }

            Pawn targetPawn = target.Pawn;

            // 1. 包扎所有伤口
            HealAllWounds(targetPawn);

            // 2. 治愈1-3个疾病
            CureRandomDiseases(targetPawn);

            // 3. 触发随机游戏事件
            string triggeredCondition = TriggerRandomGameCondition();

            // 4. 显示效果消息
            ShowEffectMessages(targetPawn, triggeredCondition);
        }

        /// <summary>
        /// 包扎所有伤口
        /// </summary>
        private void HealAllWounds(Pawn pawn)
        {
            if (pawn.health == null || pawn.health.hediffSet == null)
                return;

            // 获取所有伤口
            List<Hediff> wounds = [.. pawn.health.hediffSet.hediffs.Where(h => h is Hediff_Injury && h.Visible)];

            foreach (Hediff wound in wounds)
            {
                // 设置伤口为已处理状态
                if (wound is Hediff_Injury injury)
                {
                    injury.Tended(1.0f, 1.0f);
                }
            }

            if (Prefs.DevMode)
            {
                LogUtil.Message("QING.WildernessPrayer.WoundsHealed".Translate(pawn.LabelShort, wounds.Count));
            }
        }

        /// <summary>
        /// 治愈随机疾病
        /// </summary>
        private void CureRandomDiseases(Pawn pawn)
        {
            if (pawn.health == null || pawn.health.hediffSet == null)
                return;

            // 获取所有可治愈的疾病
            List<Hediff> diseases = [.. pawn.health.hediffSet.hediffs.Where(h => h.Visible && CurableDiseases.Contains(h.def.defName))];

            if (diseases.Count == 0)
            {
                if (Prefs.DevMode)
                {
                    LogUtil.Message("QING.WildernessPrayer.NoCurableDiseases".Translate(pawn.LabelShort));
                }
                return;
            }

            // 使用联机兼容的确定性随机数，确保联机同步
            int diseasesToCure = MPSafeRandom.RangeInclusive(1, Mathf.Min(3, diseases.Count), pawn, "PrayerCureCount");
            List<Hediff> diseasesToRemove = [.. diseases.InRandomOrder().Take(diseasesToCure)];

            foreach (Hediff disease in diseasesToRemove)
            {
                pawn.health.RemoveHediff(disease);
                if (Prefs.DevMode)
                {
                    LogUtil.Message("QING.WildernessPrayer.DiseaseCured".Translate(pawn.LabelShort, disease.Label));
                }
            }
        }

        /// <summary>
        /// 触发随机游戏事件
        /// </summary>
        private string TriggerRandomGameCondition()
        {
            Map map = parent.pawn.Map;
            if (map == null)
                return null;

            // 使用联机兼容的确定性随机选择，确保联机同步
            string conditionDefName = MPSafeRandom.SelectFromList(PossibleGameConditions, parent.pawn, "PrayerConditionSelect");
            GameConditionDef conditionDef = DefDatabase<GameConditionDef>.GetNamedSilentFail(conditionDefName);

            if (conditionDef == null)
            {
                LogUtil.Error("QING.WildernessPrayer.ConditionDefNotFound".Translate(conditionDefName));
                return null;
            }

            // 创建游戏事件
            GameCondition condition = GameConditionMaker.MakeCondition(conditionDef);
            condition.startTick = Find.TickManager.TicksGame;

            // 使用联机兼容的确定性随机数，确保联机同步
            int durationTicks = MPSafeRandom.RangeInclusive(300000, 600000, parent.pawn, "PrayerConditionDuration"); // 5-10天
            condition.Duration = durationTicks;

            // 添加到地图
            map.gameConditionManager.RegisterCondition(condition);

            if (Prefs.DevMode)
            {
                int days = durationTicks / 60000;
                LogUtil.Message("QING.WildernessPrayer.ConditionTriggered".Translate(conditionDef.label, days));
            }

            return conditionDef.label;
        }

        /// <summary>
        /// 显示效果消息
        /// </summary>
        private void ShowEffectMessages(Pawn targetPawn, string triggeredCondition)
        {
            // 显示治疗消息
            Messages.Message(
                "QING.WildernessPrayer.HealMessage".Translate(
                    parent.pawn.LabelShort,
                    targetPawn.LabelShort
                ),
                targetPawn,
                MessageTypeDefOf.PositiveEvent
            );

            // 显示触发的环境事件
            if (!string.IsNullOrEmpty(triggeredCondition))
            {
                // 使用联机兼容的确定性随机数，确保联机同步
                int durationDays = MPSafeRandom.RangeInclusive(1, 3, parent.pawn, "PrayerConditionDisplay");
                Messages.Message(
                    "QING.WildernessPrayer.ConditionMessage".Translate(triggeredCondition, durationDays),
                    parent.pawn,
                    MessageTypeDefOf.NeutralEvent
                );
            }

            // 显示环境事件警告
            Messages.Message(
                "QING.WildernessPrayer.WarningMessage".Translate(),
                parent.pawn,
                MessageTypeDefOf.NegativeEvent
            );
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            if (target.Pawn == null)
            {
                if (throwMessages)
                    Messages.Message("QING.WildernessPrayer.InvalidTarget".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            // 只能对友方目标使用（包括自己和动物）
            Pawn targetPawn = target.Pawn;
            if (targetPawn.Faction != null && parent.pawn.Faction != null &&
                targetPawn.Faction.HostileTo(parent.pawn.Faction))
            {
                if (throwMessages)
                    Messages.Message("QING.WildernessPrayer.EnemyTarget".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }
    }
}
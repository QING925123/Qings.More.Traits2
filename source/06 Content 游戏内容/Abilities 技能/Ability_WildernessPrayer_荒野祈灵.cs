using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 荒野祈灵技能效果组件
    /// </summary>
    public class CompAbilityEffect_WildernessPrayer : CompAbilityEffect
    {
        // 可治愈的疾病列表
        private static readonly HashSet<string> CurableDiseases =
        [
            "Flu", "Plague", "Malaria", "SleepingSickness",
            "FibrousMechanites", "SensoryMechanites", "GutWorms", "MuscleParasites",
            "Abasia", "AnimalFlu", "AnimalPlague", "OrganDecay",
            "Carcinoma", "HeartAttack", "BadBack", "Frail",
            "Cataract", "Dementia", "Alzheimers", "Asthma",
            "HeartArteryBlockage", "Cirrhosis", "Paralytic abasia",
            "WoundInfection", "LungRot", "ScariaInfection", "FoodPoisoning"
        ];

        // 权重只在本地图可用的候选之间分配，时长单位为游戏小时。
        private readonly record struct EventOption(string Name, int Weight, int MinHours, int MaxHours,
            bool Anomaly = false);

        private static readonly EventOption[] Events =
        [
            new("Aurora", 20, 24, 72),
            new("Eclipse", 18, 24, 48),
            new("Flashstorm", 15, 2, 6),
            new("GrayPall", 12, 24, 48, true),
            new("VolcanicWinter", 10, 24, 72),
            new("ToxicFallout", 10, 24, 48),
            new("BloodRain", 7, 6, 12, true),
            new("DeathPall", 5, 6, 12, true),
            new("UnnaturalDarkness", 3, 6, 12, true)
        ];

        private static GameConditionDef Available(EventOption option, Map map)
        {
            if (map == null || (option.Anomaly && !ModsConfig.AnomalyActive)) return null;
            // 原版闪电风暴需要在地图边缘各留 8 格。
            if (option.Name == "Flashstorm" && (map.Size.x <= 16 || map.Size.z <= 16)) return null;
            var def = DefDatabase<GameConditionDef>.GetNamedSilentFail(option.Name);
            if (def == null || (!def.allowUnderground && map.generatorDef.isUnderground) ||
                GameCondition.MapExcludedByFilter(def, map)) return null;

            for (var manager = map.gameConditionManager; manager != null; manager = manager.Parent)
                foreach (var active in manager.ActiveConditions)
                    if (active.CanApplyOnMap(map) &&
                        (!def.CanCoexistWith(active.def) || !active.def.CanCoexistWith(def))) return null;
            return def;
        }

        private static bool NeedsTreatment(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.health?.hediffSet == null) return false;
            foreach (var h in pawn.health.hediffSet.hediffs)
                if (h.Visible && ((h is Hediff_Injury && h.TendableNow()) || CurableDiseases.Contains(h.def.defName)))
                    return true;
            return false;
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest) =>
            target.Pawn != null && base.CanApplyOn(target, dest) && Valid(target);

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            // 长吟唱期间目标可能已获治疗，或地图条件已变化。
            if (!Valid(target)) return;
            var map = parent.pawn.Map;
            var weights = new float[Events.Length];
            for (int i = 0; i < Events.Length; i++)
                if (Available(Events[i], map) != null) weights[i] = Events[i].Weight;
            int index = MPSafeRandom.SelectByWeight(weights, parent.pawn, "PrayerConditionSelect");
            if (index < 0 || index >= Events.Length || weights[index] <= 0) return;
            var choice = Events[index];
            var def = Available(choice, map);
            if (def == null) return;
            int hours = MPSafeRandom.RangeInclusive(choice.MinHours, choice.MaxHours, parent.pawn, "PrayerConditionDuration");
            var condition = GameConditionMaker.MakeCondition(def, hours * GenDate.TicksPerHour);

            base.Apply(target, dest);
            map.gameConditionManager.RegisterCondition(condition);
            HealAllWounds(target.Pawn);
            CureRandomDiseases(target.Pawn);
            AbilityAudio.Play(parent, target);
            Messages.Message("QING_Prayer_Result".Translate(parent.pawn.LabelShort, target.Pawn.LabelShort,
                def.label, hours), target.Pawn, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>
        /// 包扎所有伤口
        /// </summary>
        private void HealAllWounds(Pawn pawn)
        {
            if (pawn.health == null || pawn.health.hediffSet == null)
                return;

            // 获取所有伤口
            List<Hediff> wounds = [.. pawn.health.hediffSet.hediffs.Where(h => h is Hediff_Injury && h.Visible && h.TendableNow())];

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
            int diseasesToCure = MPSafeRandom.RangeInclusive(1, System.Math.Min(3, diseases.Count), pawn, "PrayerCureCount");
            for (int i = 0; i < diseasesToCure; i++)
            {
                int index = MPSafeRandom.RangeInclusive(0, diseases.Count - 1, pawn, "PrayerDisease", i);
                Hediff disease = diseases[index];
                diseases.RemoveAt(index);
                pawn.health.RemoveHediff(disease);
                if (Prefs.DevMode)
                {
                    LogUtil.Message("QING.WildernessPrayer.DiseaseCured".Translate(pawn.LabelShort, disease.Label));
                }
            }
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

            if (!NeedsTreatment(targetPawn))
            {
                if (throwMessages) Messages.Message("QING_Prayer_NoTreatment".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            foreach (var option in Events)
                if (Available(option, parent.pawn.Map) != null) return true;

            if (throwMessages) Messages.Message("QING_Prayer_NoEvent".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
    }
}
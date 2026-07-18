using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using RimWorld;

namespace QING_Traits
{
    #region ==================== 奖励类型枚举 ====================

    public enum TraitRewardType
    {
        Hediff,
        Mood,
        SpawnItem,
        Incident,
        Custom,
        DevelopmentPoints,
        SkillBoost,
        AnomalyResearch,
        PlantMatureAll,
        FactionGoodwill,
        AbilityCooldownRefresh,
        PsyfocusRestore
    }

    public enum TraitRewardTarget
    {
        None,
        Self,
        Organizer,
        AllParticipants,
        AllColonists,
        Slaves,
        Prisoners
    }

    public enum ItemSpawnPosition
    {
        NearOrganizer,
        NearTraitHolder,
        RandomColonyMap
    }

    #endregion

    #region ==================== 通用奖励配置 ====================

    public class TraitRewardConfig
    {
        public TraitRewardType rewardType;
        public TraitRewardTarget target = TraitRewardTarget.AllParticipants;

        public HediffDef hediffDef;
        public int hediffDuration = -1;
        public float hediffSeverity = -1f;

        public string thoughtDef;
        public float moodDurationDays = 1f;
        public float moodMultiplier = 1f;

        public ThingDef thingDef;
        public int stackCount = 1;
        public ItemSpawnPosition spawnPosition = ItemSpawnPosition.NearOrganizer;
        public float spawnRadius = 5f;
        public QualityCategory quality = QualityCategory.Masterwork;

        public string customEffectId;
        public Dictionary<string, string> customParameters;

        public string incidentDef;
        public float incidentChance = 1.0f;
        public string incidentCategory;

        public int developmentPoints = 20;

        public int skillBoostAmount = 1;
        public List<string> targetSkills;

        public float anomalyResearchAmount = 10f;
        public string knowledgeCategory = "Basic";

        public float growthAmount = 1f;
        public float radius = 0f;
        public bool centerOnSacrifice = true;

        public int factionGoodwillChange = 3;
        public bool affectAllFactions = true;
        public bool excludePermanentEnemy = true;

        public bool IsValid
        {
            get
            {
                return rewardType switch
                {
                    TraitRewardType.Hediff => hediffDef != null,
                    TraitRewardType.Mood => !string.IsNullOrEmpty(thoughtDef),
                    TraitRewardType.SpawnItem => thingDef != null,
                    TraitRewardType.Incident => !string.IsNullOrEmpty(incidentDef),
                    TraitRewardType.Custom => !string.IsNullOrEmpty(customEffectId),
                    TraitRewardType.DevelopmentPoints => developmentPoints > 0,
                    TraitRewardType.SkillBoost => true,
                    TraitRewardType.AnomalyResearch => anomalyResearchAmount != 0,
                    TraitRewardType.PlantMatureAll => true,
                    TraitRewardType.FactionGoodwill => factionGoodwillChange != 0,
                    TraitRewardType.AbilityCooldownRefresh => true,
                    TraitRewardType.PsyfocusRestore => true,
                    _ => false
                };
            }
        }
    }

    #endregion

    #region ==================== 通用效果配置接口 ====================

    public interface ITraitRewardEffectConfig
    {
        List<TraitRewardConfig> rewards { get; }
        string letterTitleKey { get; }
        string letterTextKey { get; }
        string messageText { get; }
        string messageType { get; }
        bool IsValid { get; }
        int GetEffectiveCooldown(int fallbackGlobalCooldown);
    }

    #endregion

    #region ==================== 通用效果配置基类 ====================

    public abstract class TraitRewardEffectConfigBase : ITraitRewardEffectConfig
    {
        public List<TraitRewardConfig> rewards = [];

        public string letterTitleKey;
        public string letterTextKey;
        public string messageText;
        public string messageType = "Neutral";

        public virtual bool IsValid => rewards != null && rewards.Any(r => r.IsValid);

        public virtual int GetEffectiveCooldown(int fallbackGlobalCooldown)
        {
            return fallbackGlobalCooldown;
        }

        string ITraitRewardEffectConfig.letterTitleKey => letterTitleKey;
        string ITraitRewardEffectConfig.letterTextKey => letterTextKey;
        string ITraitRewardEffectConfig.messageText => messageText;
        string ITraitRewardEffectConfig.messageType => messageType;
        List<TraitRewardConfig> ITraitRewardEffectConfig.rewards => rewards;
    }

    #endregion

    #region ==================== 通用效果扩展基类 ====================

    public abstract class TraitRewardEffectExtensionBase : DefModExtension
    {
        public bool enableEffects = true;
        public int globalCooldownTicks = -1;

        public abstract bool HasValidConfigs { get; }
    }

    #endregion

    #region ==================== 通用冷却状态 ====================

    public class TraitEffectCooldownEntry : IExposable
    {
        public TraitDef traitDef;
        public int configIndex;
        public int lastTriggerTick;
        public int cooldownDuration;

        public void ExposeData()
        {
            Scribe_Defs.Look(ref traitDef, "traitDef");
            Scribe_Values.Look(ref configIndex, "configIndex", -1);
            Scribe_Values.Look(ref lastTriggerTick, "lastTriggerTick", -1);
            Scribe_Values.Look(ref cooldownDuration, "cooldownDuration", -1);
        }

        public bool IsOffCooldown => GenTicks.TicksGame - lastTriggerTick >= cooldownDuration;

        public int RemainingTicks
        {
            get
            {
                var elapsed = GenTicks.TicksGame - lastTriggerTick;
                return Math.Max(0, cooldownDuration - elapsed);
            }
        }

        public string CooldownKey => $"{traitDef?.defName ?? "null"}|{configIndex}";
    }

    #endregion
}
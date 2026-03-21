using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using HarmonyLib;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 苦难点事件监听器
    /// 负责监听各类游戏事件并计算苦难点获取
    /// </summary>
    public class SufferingPointEventListener
    {
        private static SufferingPointEventListener instance;

        public static SufferingPointEventListener Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new SufferingPointEventListener();
                }
                return instance;
            }
        }

        private Dictionary<Pawn, int> lastInjuryTicks = new Dictionary<Pawn, int>();
        private Dictionary<Pawn, int> lastSickTicks = new Dictionary<Pawn, int>();
        private Dictionary<Pawn, int> lastAddictionTicks = new Dictionary<Pawn, int>();
        private HashSet<int> processedBuildings = new HashSet<int>();
        private Dictionary<Pawn, int> lastTraitGainTicks = new Dictionary<Pawn, int>();
        private int lastRaidTick = 0;
        private int lastMechClusterTick = 0;
        public int lastPrisonerEscapeTick = 0;
        private int lastAirstrikeTick = 0;

        private const int INJURY_COOLDOWN_TICKS = 600;
        private const int SICK_COOLDOWN_TICKS = 60000;
        private const int TRAIT_GAIN_COOLDOWN_TICKS = 60000;
        private const int RAID_COOLDOWN_TICKS = 60000;
        private const int MECH_CLUSTER_COOLDOWN_TICKS = 60000;
        private const int PRISONER_ESCAPE_COOLDOWN_TICKS = 60000;
        private const int AIRSTRIKE_COOLDOWN_TICKS = 60000;

        private SufferingPointEventListener()
        {
        }

        public void Initialize()
        {
            RegisterHarmonyPatches();
        }

        private void RegisterHarmonyPatches()
        {
            try
            {
                Harmony harmony = new Harmony("QING_Traits.SufferingPointListener");

                harmony.Patch(
                    AccessTools.Method(typeof(Building), nameof(Building.Destroy)),
                    prefix: new HarmonyMethod(typeof(SufferingPointEventListener), nameof(Building_Destroy_Prefix))
                );

                harmony.Patch(
                    AccessTools.Method(typeof(TraitSet), nameof(TraitSet.GainTrait)),
                    postfix: new HarmonyMethod(typeof(SufferingPointEventListener), nameof(TraitSet_GainTrait_Postfix))
                );

                Log.Message("[QING_Traits] 苦难点事件监听器注册成功");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 苦难点事件监听器注册失败: {ex}");
            }
        }

        public void AddSufferingPoints(int amount, string reasonKey, Pawn relatedPawn = null, SufferingRecordType recordType = SufferingRecordType.BuildingDestroyed, string detailedReason = null)
        {
            if (GameComponent_QingMing.Instance == null)
                return;

            // 只有在使用青茗叙事者时才添加苦难值
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            string reason = reasonKey.Translate();
            if (detailedReason != null)
            {
                reason += $" ({detailedReason})";
            }

            GameComponent_QingMing.Instance.AddSufferingPoints(amount, reason, relatedPawn, recordType, detailedReason);
        }

        private static void Building_Destroy_Prefix(Building __instance, DestroyMode mode = DestroyMode.Vanish)
        {
            if (__instance == null)
                return;

            Faction playerFaction;
            try
            {
                playerFaction = Faction.OfPlayer;
            }
            catch
            {
                return;
            }

            if (playerFaction == null)
                return;

            if (mode == DestroyMode.Deconstruct)
                return;

            if (__instance.Faction != playerFaction)
                return;

            int buildingId = __instance.thingIDNumber;
            if (Instance.processedBuildings.Contains(buildingId))
                return;

            Instance.processedBuildings.Add(buildingId);
            Instance.AddSufferingPoints(5, "QING_Suffering_BuildingDestroyed", null, SufferingRecordType.BuildingDestroyed, __instance.def?.label);
        }

        private static void TraitSet_GainTrait_Postfix(Trait trait, Pawn ___pawn)
        {
            if (trait == null || ___pawn == null)
                return;

            // 在世界生成阶段直接返回，避免访问 Faction.OfPlayer 抛出异常
            if (Current.Game == null || Current.Game.World == null)
                return;

            if (___pawn.Dead)
                return;

            Faction playerFaction;
            try
            {
                playerFaction = Faction.OfPlayer;
            }
            catch
            {
                return;
            }

            if (playerFaction == null)
                return;

            if (___pawn.Faction != playerFaction)
                return;

            var rarity = StorytellerUtility_QingMing.GetTraitRarity(trait);
            if (rarity != QING_Traits.TraitRaritySystem.RarityType.B)
                return;

            int currentTick = Find.TickManager.TicksGame;
            Instance.lastTraitGainTicks.TryGetValue(___pawn, out int lastTick);

            if (currentTick - lastTick < TRAIT_GAIN_COOLDOWN_TICKS)
                return;

            Instance.lastTraitGainTicks[___pawn] = currentTick;
            Instance.AddSufferingPoints(15, "QING_Suffering_NewBTrait", ___pawn, SufferingRecordType.NewBTrait, trait?.Label);
        }

        public void OnRaidTriggered()
        {
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastRaidTick < RAID_COOLDOWN_TICKS)
                return;

            lastRaidTick = currentTick;
            AddSufferingPoints(30, "QING_Suffering_Raid", null, SufferingRecordType.Raid);
        }

        public void OnMechClusterTriggered()
        {
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastMechClusterTick < MECH_CLUSTER_COOLDOWN_TICKS)
                return;

            lastMechClusterTick = currentTick;
            AddSufferingPoints(50, "QING_Suffering_MechCluster", null, SufferingRecordType.MechCluster);
        }

        public void OnAirstrikeTriggered()
        {
            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastAirstrikeTick < AIRSTRIKE_COOLDOWN_TICKS)
                return;

            lastAirstrikeTick = currentTick;
            AddSufferingPoints(50, "QING_Suffering_Airstrike", null, SufferingRecordType.Airstrike);
        }

        public void OnThreatLevelIncreased(int oldLevel, int newLevel)
        {
            int sufferingIncrease = (newLevel - oldLevel) * 100;
            AddSufferingPoints(sufferingIncrease, "QING_Suffering_ThreatLevelIncrease", null, SufferingRecordType.ThreatLevelIncrease, $"{oldLevel} -> {newLevel}");
        }

        public void OnRiskyGambleFailed()
        {
            AddSufferingPoints(50, "QING_Suffering_RiskyGambleFailed", null, SufferingRecordType.RiskyGamble);
        }

        public void OnRewardRefused()
        {
            AddSufferingPoints(50, "QING_Suffering_RewardRefused", null, SufferingRecordType.RewardRefused);
        }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref lastInjuryTicks, "lastInjuryTicks", LookMode.Reference, LookMode.Value);
            Scribe_Collections.Look(ref lastSickTicks, "lastSickTicks", LookMode.Reference, LookMode.Value);
            Scribe_Collections.Look(ref processedBuildings, "processedBuildings", LookMode.Value);
            Scribe_Collections.Look(ref lastTraitGainTicks, "lastTraitGainTicks", LookMode.Reference, LookMode.Value);
            Scribe_Values.Look(ref lastRaidTick, "lastRaidTick", 0);
            Scribe_Values.Look(ref lastMechClusterTick, "lastMechClusterTick", 0);
            Scribe_Values.Look(ref lastPrisonerEscapeTick, "lastPrisonerEscapeTick", 0);
            Scribe_Values.Look(ref lastAirstrikeTick, "lastAirstrikeTick", 0);
        }
    }
}

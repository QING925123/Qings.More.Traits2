using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.Storytellers
{
    public enum SufferingRecordType
    {
        DailyTrait,
        Injury,
        Death,
        Illness,
        FamilyLoss,
        Raid,
        MechCluster,
        AnimalDeath,
        AnimalSick,
        PrisonerEscape,
        Airstrike,
        RiskyGamble,
        ThreatLevelIncrease,
        RewardRefused
    }

    public class PawnDailyTraitDetail
    {
        public Pawn pawn;
        public List<TraitContribution> traitContributions = new List<TraitContribution>();
        public int totalContribution;

        public PawnDailyTraitDetail(Pawn pawn)
        {
            this.pawn = pawn;
        }
    }

    public class TraitContribution
    {
        public Trait trait;
        public string traitName;
        public string rarity;
        public int contribution;

        public TraitContribution(Trait trait, string traitName, string rarity, int contribution)
        {
            this.trait = trait;
            this.traitName = traitName;
            this.rarity = rarity;
            this.contribution = contribution;
        }
    }

    public class SufferingPointRecord : IExposable
    {
        public int amount;
        public string reason;
        public int tick;
        public Pawn relatedPawn;
        public SufferingRecordType recordType;
        public string detailedReason;

        public SufferingPointRecord(int amount, string reason, int tick, Pawn relatedPawn = null, 
                                     SufferingRecordType recordType = SufferingRecordType.DailyTrait, 
                                     string detailedReason = null)
        {
            this.amount = amount;
            this.reason = reason;
            this.tick = tick;
            this.relatedPawn = relatedPawn;
            this.recordType = recordType;
            this.detailedReason = detailedReason;
        }

        public SufferingPointRecord()
        {
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref amount, "amount", 0);
            Scribe_Values.Look(ref reason, "reason");
            Scribe_Values.Look(ref tick, "tick", 0);
            Scribe_References.Look(ref relatedPawn, "relatedPawn");
            Scribe_Values.Look(ref recordType, "recordType", SufferingRecordType.DailyTrait);
            Scribe_Values.Look(ref detailedReason, "detailedReason");
        }
    }

    public class GameComponent_QingMing : GameComponent
    {
        public static GameComponent_QingMing Instance
        {
            get
            {
                if (Current.Game == null)
                    return null;
                return Current.Game.GetComponent<GameComponent_QingMing>();
            }
        }

        private bool storytellerActivated = false;
        private int currentDifficultyLevel = 0;
        private int lastRewardTick = 0;
        private int lastDifficultyCheckTick = 0;
        private int adaptationEndTick = 0;
        public int lastCaravanDay = 0;

        private int totalSufferingPoints = 0;
        private Dictionary<string, int> dailySufferingOutput = new Dictionary<string, int>();
        private Dictionary<string, int> dailySufferingOutputByRarity = new Dictionary<string, int>();
        private Dictionary<string, int> traitCountByRarity = new Dictionary<string, int>();
        private List<PawnDailyTraitDetail> pawnDailyTraitDetails = new List<PawnDailyTraitDetail>();
        private List<SufferingPointRecord> sufferingRecords = new List<SufferingPointRecord>();
        private int lastDailyCalculationTick = 0;
        private int lastQuickUpdateTick = 0;
        private int riskyGambleCount = 0;
        private int threatLevel = 0;
        private int adaptationDaysPassed = 0;
        private int bTraitCount = 0;
        private int lastLogCleanupDay = 0;
        private bool dailyCalculationDone = false;

        // 延后奖励相关字段
        private Map postponedRewardMap;
        private float postponedRewardValue;
        private int postponedDaysUntilNextReward;
        private bool hasPostponedReward = false;

        // 苦难点事件监听器实例
        public SufferingPointEventListener sufferingPointEventListener;

        public GameComponent_QingMing(Game game)
        {
            sufferingPointEventListener = new SufferingPointEventListener();
        }

        public GameComponent_QingMing()
        {
            sufferingPointEventListener = new SufferingPointEventListener();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref storytellerActivated, "storytellerActivated", false);
            Scribe_Values.Look(ref currentDifficultyLevel, "currentDifficultyLevel", 0);
            Scribe_Values.Look(ref lastRewardTick, "lastRewardTick", 0);
            Scribe_Values.Look(ref lastDifficultyCheckTick, "lastDifficultyCheckTick", 0);
            Scribe_Values.Look(ref adaptationEndTick, "adaptationEndTick", 0);
            Scribe_Values.Look(ref lastCaravanDay, "lastCaravanDay", 0);

            Scribe_Values.Look(ref totalSufferingPoints, "totalSufferingPoints", 0);
            Scribe_Collections.Look(ref dailySufferingOutput, "dailySufferingOutput", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref dailySufferingOutputByRarity, "dailySufferingOutputByRarity", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref traitCountByRarity, "traitCountByRarity", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref sufferingRecords, "sufferingRecords", LookMode.Deep);
            Scribe_Values.Look(ref lastDailyCalculationTick, "lastDailyCalculationTick", 0);
            Scribe_Values.Look(ref lastQuickUpdateTick, "lastQuickUpdateTick", 0);
            Scribe_Values.Look(ref riskyGambleCount, "riskyGambleCount", 0);
            Scribe_Values.Look(ref threatLevel, "threatLevel", 0);
            Scribe_Values.Look(ref adaptationDaysPassed, "adaptationDaysPassed", 0);
            Scribe_Values.Look(ref bTraitCount, "bTraitCount", 0);
            Scribe_Values.Look(ref lastLogCleanupDay, "lastLogCleanupDay", 0);
            Scribe_Values.Look(ref dailyCalculationDone, "dailyCalculationDone", false);

            // 保存和加载延后奖励相关数据
            Scribe_References.Look(ref postponedRewardMap, "postponedRewardMap");
            Scribe_Values.Look(ref postponedRewardValue, "postponedRewardValue", 0f);
            Scribe_Values.Look(ref postponedDaysUntilNextReward, "postponedDaysUntilNextReward", 0);
            Scribe_Values.Look(ref hasPostponedReward, "hasPostponedReward", false);

            // 空值检查：如果postponedRewardMap为null但hasPostponedReward为true，则重置延后奖励状态
            if (hasPostponedReward && postponedRewardMap == null)
            {
                hasPostponedReward = false;
                postponedRewardValue = 0f;
                postponedDaysUntilNextReward = 0;
            }

            // 保存和加载苦难点事件监听器的数据
            if (sufferingPointEventListener != null)
            {
                sufferingPointEventListener.ExposeData();
            }
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();

            if (Current.Game == null || Current.Game.World == null)
                return;

            // 检测叙事者切换，如果切换到非青茗叙事者，重置激活状态
            if (Current.Game.storyteller.def.defName != "QING_Storyteller_QingMing" && storytellerActivated)
            {
                storytellerActivated = false;
                return;
            }

            if (Current.Game.storyteller.def.defName != "QING_Storyteller_QingMing")
                return;

            // 确保苦难点事件监听器已初始化
            if (sufferingPointEventListener == null)
            {
                sufferingPointEventListener = new SufferingPointEventListener();
                sufferingPointEventListener.Initialize();
            }

            if (!storytellerActivated && Find.TickManager.TicksGame >= adaptationEndTick)
            {
                ActivateStoryteller();
            }

            if (storytellerActivated && ShouldGiveReward())
            {
                GiveReward();
            }

            if (storytellerActivated && ShouldCheckDifficulty())
            {
                CheckDifficultyUpgrade();
            }

            if (storytellerActivated && ShouldCalculateDailySuffering())
            {
                CalculateDailySuffering();
            }

            if (storytellerActivated && ShouldQuickUpdate())
            {
                QuickUpdate();
            }

            if (storytellerActivated && ShouldCleanupLogs())
            {
                CleanupOldLogs();
            }
        }

        public override void GameComponentOnGUI()
        {
            base.GameComponentOnGUI();
        }

        public void InitializeAdaptationPeriod()
        {
            adaptationEndTick = Find.TickManager.TicksGame;
            storytellerActivated = true;
            currentDifficultyLevel = 0;
            lastRewardTick = Find.TickManager.TicksGame;
            lastDifficultyCheckTick = Find.TickManager.TicksGame;
        }

        private void ActivateStoryteller()
        {
            storytellerActivated = true;
            adaptationEndTick = 0;

            LetterDef letterDef = LetterDefOf.PositiveEvent;
            string letterText = "QING_Letter_QingMingActivated_Text".Translate();
            Find.LetterStack.ReceiveLetter(
                "QING_Letter_QingMingActivated_Label".Translate(),
                letterText,
                letterDef
            );
        }

        private bool ShouldGiveReward()
        {
            int ticksSinceLastReward = Find.TickManager.TicksGame - lastRewardTick;
            return ticksSinceLastReward >= (10 * 60000);
        }

        private void GiveReward()
        {
            lastRewardTick = Find.TickManager.TicksGame;

            foreach (var map in Find.Maps)
            {
                if (map.IsPlayerHome)
                {
                    IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("QING_Incident_QingMingReward");
                    if (incidentDef != null)
                    {
                        IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
                        incidentDef.Worker.TryExecute(parms);
                    }
                }
            }
        }

        private bool ShouldCheckDifficulty()
        {
            int ticksSinceLastCheck = Find.TickManager.TicksGame - lastDifficultyCheckTick;
            return ticksSinceLastCheck >= 10000;
        }

        private void CheckDifficultyUpgrade()
        {
            lastDifficultyCheckTick = Find.TickManager.TicksGame;

            foreach (var map in Find.Maps)
            {
                if (map.IsPlayerHome)
                {
                    int newThreatLevel = threatLevel;
                    if (newThreatLevel > currentDifficultyLevel)
                    {
                        int oldLevel = currentDifficultyLevel;
                        currentDifficultyLevel = newThreatLevel;

                        var context = new SufferingEventContext
                        {
                            Pawn = null,
                            DetailedReason = $"{oldLevel} -> {newThreatLevel}",
                            AdditionalData = new System.Collections.Generic.Dictionary<string, object>
                            {
                                { "oldLevel", oldLevel },
                                { "newLevel", newThreatLevel }
                            }
                        };

                        SufferingEventListenerRegistry.TriggerEvent("ThreatLevelIncrease", context);

                        TriggerDifficultyRaid(map, oldLevel, newThreatLevel);
                    }
                }
            }
        }

        private void TriggerDifficultyRaid(Map map, int oldLevel, int newLevel)
        {
            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail("QING_Incident_QingMingDifficultyRaid");
            if (incidentDef != null)
            {
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
                incidentDef.Worker.TryExecute(parms);
            }
        }

        private bool ShouldCalculateDailySuffering()
        {
            int ticksSinceLastCalc = Find.TickManager.TicksGame - lastDailyCalculationTick;
            int currentDay = GenDate.DaysPassed;
            int lastCalcDay = lastDailyCalculationTick / 60000;
            
            // 如果是新的一天，重置计算标志
            if (currentDay > lastCalcDay)
            {
                dailyCalculationDone = false;
            }
            
            return ticksSinceLastCalc >= 60000 && !dailyCalculationDone;
        }

        private void CalculateDailySuffering()
        {
            lastDailyCalculationTick = Find.TickManager.TicksGame;

            dailySufferingOutput.Clear();
            dailySufferingOutputByRarity.Clear();
            traitCountByRarity.Clear();
            pawnDailyTraitDetails.Clear();

            foreach (var rarity in new[] { "B", "N", "R", "SR", "SSR", "UR" })
            {
                traitCountByRarity[rarity] = 0;
                dailySufferingOutputByRarity[rarity] = 0;
            }

            int totalDailyChange = 0;

            foreach (var map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn == null || pawn.Dead || pawn.Destroyed)
                        continue;

                    int pawnTotalContribution = 0;
                    var pawnDetail = new PawnDailyTraitDetail(pawn);

                    if (pawn.story?.traits != null)
                    {
                        foreach (var trait in pawn.story.traits.allTraits)
                        {
                            var rarity = StorytellerUtility_QingMing.GetTraitRarity(trait);
                            string rarityKey = GetRarityKey(rarity);
                            int traitContribution = GetTraitRarityContribution(rarity);
                            
                            traitCountByRarity[rarityKey]++;
                            dailySufferingOutputByRarity[rarityKey] += traitContribution;
                            pawnTotalContribution += traitContribution;
                            
                            if (traitContribution != 0)
                            {
                                pawnDetail.traitContributions.Add(new TraitContribution(
                                    trait,
                                    trait.Label,
                                    rarityKey,
                                    traitContribution
                                ));
                            }
                        }
                    }

                    pawnDetail.totalContribution = pawnTotalContribution;
                    pawnDailyTraitDetails.Add(pawnDetail);

                    if (pawnTotalContribution != 0)
                    {
                        string key = pawn.LabelShort;
                        if (dailySufferingOutput.ContainsKey(key))
                        {
                            dailySufferingOutput[key] += pawnTotalContribution;
                        }
                        else
                        {
                            dailySufferingOutput[key] = pawnTotalContribution;
                        }
                        
                        totalDailyChange += pawnTotalContribution;
                    }
                }
            }

            // 直接调用 AddSufferingPoints 来更新总量和添加记录
            // 无论变化是否为0，都添加每日结算记录
            AddSufferingPoints(
                totalDailyChange, 
                "QING_Suffering_DailyOutput".Translate(), 
                null,
                SufferingRecordType.DailyTrait
            );

            UpdateThreatLevel();
            UpdateBTraitCount();
            
            // 标记今日计算已完成
            dailyCalculationDone = true;
        }

        private string GetRarityKey(QING_Traits.TraitRaritySystem.RarityType rarity)
        {
            switch (rarity)
            {
                case QING_Traits.TraitRaritySystem.RarityType.B:
                    return "B";
                case QING_Traits.TraitRaritySystem.RarityType.N:
                    return "N";
                case QING_Traits.TraitRaritySystem.RarityType.R:
                    return "R";
                case QING_Traits.TraitRaritySystem.RarityType.SR:
                    return "SR";
                case QING_Traits.TraitRaritySystem.RarityType.SSR:
                    return "SSR";
                case QING_Traits.TraitRaritySystem.RarityType.UR:
                    return "UR";
                default:
                    return "N";
            }
        }

        private int GetTraitRarityContribution(QING_Traits.TraitRaritySystem.RarityType rarity)
        {
            switch (rarity)
            {
                case QING_Traits.TraitRaritySystem.RarityType.B:
                    return 3;
                case QING_Traits.TraitRaritySystem.RarityType.N:
                    return 1;
                case QING_Traits.TraitRaritySystem.RarityType.R:
                    return -1;
                case QING_Traits.TraitRaritySystem.RarityType.SR:
                    return -3;
                case QING_Traits.TraitRaritySystem.RarityType.SSR:
                    return -6;
                case QING_Traits.TraitRaritySystem.RarityType.UR:
                    return -10;
                default:
                    return 0;
            }
        }

        public void AddSufferingPoints(int amount, string reason, Pawn relatedPawn = null)
        {
            int newTotal = totalSufferingPoints + amount;
            totalSufferingPoints = Math.Max(0, newTotal);
            int tick = Find.TickManager.TicksGame;
            sufferingRecords.Add(new SufferingPointRecord(amount, reason, tick, relatedPawn));

            if (sufferingRecords.Count > 100)
            {
                sufferingRecords.RemoveAt(0);
            }
        }

        public List<SufferingPointRecord> GetRecentRecords(int count = 20)
        {
            if (sufferingRecords.Count <= count)
            {
                return new List<SufferingPointRecord>(sufferingRecords);
            }
            
            int startIndex = sufferingRecords.Count - count;
            return sufferingRecords.GetRange(startIndex, count);
        }

        public List<PawnDailyTraitDetail> GetPawnDailyTraitDetails()
        {
            return pawnDailyTraitDetails;
        }

        public Dictionary<string, int> GetTraitCountByRarity()
        {
            return new Dictionary<string, int>(traitCountByRarity);
        }

        public Dictionary<string, int> GetDailyOutputByRarity()
        {
            return new Dictionary<string, int>(dailySufferingOutputByRarity);
        }

        private void UpdateThreatLevel()
        {
            if (Current.Game == null || Find.Maps == null)
                return;

            int totalTraits = 0;
            foreach (var map in Find.Maps)
            {
                totalTraits += StorytellerUtility_QingMing.GetTotalTraitCount(map);
            }

            if (totalTraits < 15)
            {
                threatLevel = 0;
            }
            else
            {
                threatLevel = System.Math.Min(totalTraits / 15, 8);
            }
        }

        private void UpdateBTraitCount()
        {
            if (Current.Game == null || Find.Maps == null)
                return;

            bTraitCount = 0;
            
            // 同时更新traitCountByRarity字典
            foreach (var rarity in new[] { "B", "N", "R", "SR", "SSR", "UR" })
            {
                traitCountByRarity[rarity] = 0;
            }
            
            foreach (var map in Find.Maps)
            {
                bTraitCount += StorytellerUtility_QingMing.GetBTraitCountForSuffering(map);
                
                // 更新各稀有度特性数量
                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn == null || pawn.Dead || pawn.Destroyed)
                        continue;

                    if (pawn.story?.traits != null)
                    {
                        foreach (var trait in pawn.story.traits.allTraits)
                        {
                            var rarity = StorytellerUtility_QingMing.GetTraitRarity(trait);
                            string rarityKey = GetRarityKey(rarity);
                            traitCountByRarity[rarityKey]++;
                        }
                    }
                }
            }
        }

        public bool StorytellerActivated => storytellerActivated;

        public int CurrentDifficultyLevel => currentDifficultyLevel;

        public int DaysUntilNextReward
        {
            get
            {
                if (!storytellerActivated)
                    return 10 - (int)((adaptationEndTick - Find.TickManager.TicksGame) / 60000.0);

                int ticksSinceLastReward = Find.TickManager.TicksGame - lastRewardTick;
                return 10 - (int)(ticksSinceLastReward / 60000.0);
            }
        }

        public int AdaptationDaysRemaining
        {
            get
            {
                if (storytellerActivated)
                    return 0;

                return (int)((adaptationEndTick - Find.TickManager.TicksGame) / 60000.0);
            }
        }

        public int TotalSufferingPoints => totalSufferingPoints;

        public Dictionary<string, int> DailySufferingOutput => dailySufferingOutput;

        public int ThreatLevel => threatLevel;

        public int BTraitCount => bTraitCount;

        public int RiskyGambleCount
        {
            get => riskyGambleCount;
            set => riskyGambleCount = value;
        }

        public int TicksUntilNextDailyCalculation
        {
            get
            {
                if (!storytellerActivated)
                    return 0;

                int ticksSinceLastCalc = Find.TickManager.TicksGame - lastDailyCalculationTick;
                int ticksUntilNext = 60000 - ticksSinceLastCalc;
                return Math.Max(0, ticksUntilNext);
            }
        }

        public int GetBaseThreatLevel()
        {
            if (Current.Game == null || Current.Game.storyteller == null)
                return 0;

            // 获取游戏难度设置
            var difficulty = Find.Storyteller.difficulty;
            if (difficulty == null)
                return 200;

            // 获取难度中的威胁规模系数
            float threatScale = difficulty.threatScale;

            // 基础威胁等级 = 200 * 威胁规模系数
            int baseThreat = (int)(200f * threatScale);

            return baseThreat;
        }

        public string GetFormattedThreatLevel()
        {
            int baseThreat = GetBaseThreatLevel();
            int additionalThreat = threatLevel * 30; // 每级增加30%
            return $"{baseThreat}+{additionalThreat}";
        }

        public string GetFormattedDifficultyLevel()
        {
            return $"{threatLevel}/8";
        }

        public void ForceDailyCalculation()
        {
            CalculateDailySuffering();
        }

        public void ForceUpdateTraitCount()
        {
            UpdateThreatLevel();
            UpdateBTraitCount();
            
            // 计算每日产出明细但不结算
            CalculateDailySufferingPreview();
        }

        private void CalculateDailySufferingPreview()
        {
            dailySufferingOutput.Clear();
            dailySufferingOutputByRarity.Clear();
            traitCountByRarity.Clear();
            pawnDailyTraitDetails.Clear();

            foreach (var rarity in new[] { "B", "N", "R", "SR", "SSR", "UR" })
            {
                traitCountByRarity[rarity] = 0;
                dailySufferingOutputByRarity[rarity] = 0;
            }

            int totalDailyChange = 0;

            foreach (var map in Find.Maps)
            {
                if (!map.IsPlayerHome)
                    continue;

                foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
                {
                    if (pawn == null || pawn.Dead || pawn.Destroyed)
                        continue;

                    int pawnTotalContribution = 0;
                    var pawnDetail = new PawnDailyTraitDetail(pawn);

                    if (pawn.story?.traits != null)
                    {
                        foreach (var trait in pawn.story.traits.allTraits)
                        {
                            var rarity = StorytellerUtility_QingMing.GetTraitRarity(trait);
                            string rarityKey = GetRarityKey(rarity);
                            int traitContribution = GetTraitRarityContribution(rarity);
                            
                            traitCountByRarity[rarityKey]++;
                            dailySufferingOutputByRarity[rarityKey] += traitContribution;
                            pawnTotalContribution += traitContribution;
                            
                            if (traitContribution != 0)
                            {
                                pawnDetail.traitContributions.Add(new TraitContribution(
                                    trait,
                                    trait.Label,
                                    rarityKey,
                                    traitContribution
                                ));
                            }
                        }
                    }

                    pawnDetail.totalContribution = pawnTotalContribution;
                    pawnDailyTraitDetails.Add(pawnDetail);

                    if (pawnTotalContribution != 0)
                    {
                        string key = pawn.LabelShort;
                        if (dailySufferingOutput.ContainsKey(key))
                        {
                            dailySufferingOutput[key] += pawnTotalContribution;
                        }
                        else
                        {
                            dailySufferingOutput[key] = pawnTotalContribution;
                        }
                        
                        totalDailyChange += pawnTotalContribution;
                    }
                }
            }
        }

        private bool ShouldCleanupLogs()
        {
            int currentDay = GenDate.DaysPassed;
            return currentDay - lastLogCleanupDay >= 5;
        }

        private void CleanupOldLogs()
        {
            lastLogCleanupDay = GenDate.DaysPassed;
            int cutoffTick = Find.TickManager.TicksGame - (5 * 60000);
            
            sufferingRecords.RemoveAll(r => r.tick < cutoffTick);
        }

        private bool ShouldQuickUpdate()
        {
            int ticksSinceLastUpdate = Find.TickManager.TicksGame - lastQuickUpdateTick;
            return ticksSinceLastUpdate >= 5000;
        }

        private void QuickUpdate()
        {
            lastQuickUpdateTick = Find.TickManager.TicksGame;
            UpdateThreatLevel();
            UpdateBTraitCount();
        }

        public static void AddEventSufferingPoints(int amount, string reasonKey, Pawn relatedPawn, SufferingRecordType recordType, string detailedReason = null)
        {
            var component = Instance;
            if (component == null)
                return;

            string reason = reasonKey.Translate();
            component.AddSufferingPoints(amount, reason, relatedPawn, recordType, detailedReason);
        }

        public void AddSufferingPoints(int amount, string reason, Pawn relatedPawn = null, 
                                        SufferingRecordType recordType = SufferingRecordType.DailyTrait, 
                                        string detailedReason = null)
        {
            totalSufferingPoints += amount;
            int tick = Find.TickManager.TicksGame;
            sufferingRecords.Add(new SufferingPointRecord(amount, reason, tick, relatedPawn, recordType, detailedReason));

            if (sufferingRecords.Count > 100)
            {
                sufferingRecords.RemoveAt(0);
            }
        }

        public Dictionary<SufferingRecordType, List<SufferingPointRecord>> GetRecordsByType()
        {
            var result = new Dictionary<SufferingRecordType, List<SufferingPointRecord>>();
            foreach (var record in sufferingRecords)
            {
                if (!result.ContainsKey(record.recordType))
                {
                    result[record.recordType] = new List<SufferingPointRecord>();
                }
                result[record.recordType].Add(record);
            }
            return result;
        }

        /// <summary>
        /// 延后奖励事件
        /// </summary>
        /// <param name="postponeTicks">延后的tick数（5小时 = 12500 ticks）</param>
        public void PostponeReward(int postponeTicks, Map map, float rewardValue, int daysUntilNextReward)
        {
            // 保存延后奖励信息
            postponedRewardMap = map;
            postponedRewardValue = rewardValue;
            postponedDaysUntilNextReward = daysUntilNextReward;
            hasPostponedReward = true;

            // 将上次奖励时间向后推迟指定tick数
            lastRewardTick += postponeTicks;

            // 创建延后奖励信件
            Letter_QingMingPostponedReward letter = new Letter_QingMingPostponedReward();
            letter.Label = "QING_Letter_PostponedReward_Label".Translate();
            letter.Text = "QING_Letter_PostponedReward_Text".Translate();
            letter.def = LetterDefOf.PositiveEvent;
            letter.lookTargets = null;
            Find.LetterStack.ReceiveLetter(letter);
        }

        public void OpenPostponedRewardWindow()
        {
            if (!hasPostponedReward || postponedRewardMap == null)
                return;

            Find.WindowStack.Add(new Window_QingMingRewardChoice(postponedRewardMap, postponedRewardValue, postponedDaysUntilNextReward, this));

            // 不在这里清除延后奖励信息，而是在玩家选择奖励后清除
        }

        public void ClearPostponedReward()
        {
            hasPostponedReward = false;
            postponedRewardMap = null;
            postponedRewardValue = 0f;
            postponedDaysUntilNextReward = 0;
        }

        /// <summary>
        /// 清除所有苦难点记录
        /// </summary>
        public void ClearAllSufferingRecords()
        {
            sufferingRecords.Clear();
        }
    }
}

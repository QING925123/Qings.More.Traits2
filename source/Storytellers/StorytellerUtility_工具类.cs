using RimWorld;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI.Group;

namespace QING_Traits.Storytellers
{
    public static class StorytellerUtility_QingMing
    {
        private static Dictionary<string, QING_Traits.TraitRaritySystem.RarityType> traitRarityCache;

        public static QING_Traits.TraitRaritySystem.RarityType GetTraitRarity(Trait trait)
        {
            if (trait == null || trait.def == null)
                return QING_Traits.TraitRaritySystem.RarityType.N;

            var extension = trait.def.GetModExtension<QING_Traits.TraitRaritySystem.TraitRarityExtension>();
            if (extension != null)
            {
                return extension.rarity;
            }

            if (traitRarityCache == null)
            {
                traitRarityCache = new Dictionary<string, QING_Traits.TraitRaritySystem.RarityType>();

                var rarityOrder = new List<QING_Traits.TraitRaritySystem.RarityType>
                {
                    QING_Traits.TraitRaritySystem.RarityType.UR,
                    QING_Traits.TraitRaritySystem.RarityType.SSR,
                    QING_Traits.TraitRaritySystem.RarityType.SR,
                    QING_Traits.TraitRaritySystem.RarityType.R,
                    QING_Traits.TraitRaritySystem.RarityType.N,
                    QING_Traits.TraitRaritySystem.RarityType.B
                };

                foreach (var rarity in rarityOrder)
                {
                    foreach (var listDef in DefDatabase<QING_Traits.TraitRaritySystem.TraitRarityListDef>.AllDefs)
                    {
                        if (listDef.rarity == rarity)
                        {
                            foreach (var traitDefName in listDef.traitDefNames)
                            {
                                traitRarityCache[traitDefName] = listDef.rarity;
                            }
                        }
                    }
                }
            }

            string traitKey = $"{trait.def.defName}_{trait.Degree}";
            if (traitRarityCache.TryGetValue(traitKey, out var rarityValue))
            {
                return rarityValue;
            }

            if (traitRarityCache.TryGetValue(trait.def.defName, out rarityValue))
            {
                return rarityValue;
            }

            return QING_Traits.TraitRaritySystem.RarityType.N;
        }

        public static int GetTotalTraitCount(Map map)
        {
            if (map == null || map.mapPawns == null)
                return 0;

            int totalTraits = 0;
            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn.story?.traits != null)
                {
                    totalTraits += pawn.story.traits.allTraits.Count;
                }
            }
            return totalTraits;
        }

        public static int GetBTraitCount(Map map)
        {
            if (map == null || map.mapPawns == null)
                return 0;

            int bTraitCount = 0;

            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                    continue;

                if (pawn.InMentalState || pawn.Downed)
                    continue;

                if (pawn.CurrentBed() != null && pawn.CurrentBed().def.defName.Contains("Cryptosleep"))
                    continue;

                if (pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony)
                    continue;

                if (pawn.Faction == null || !pawn.Faction.IsPlayer)
                    continue;

                if (pawn.story?.traits != null)
                {
                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        var rarity = GetTraitRarity(trait);
                        if (rarity == QING_Traits.TraitRaritySystem.RarityType.B)
                        {
                            bTraitCount++;
                        }
                    }
                }
            }
            return bTraitCount;
        }

        public static void ClearCache()
        {
            traitRarityCache = null;
        }

        public static bool IsBTrait(Trait trait)
        {
            if (trait == null || trait.def == null)
                return false;

            var bTraitDefNames = GetBTraitDefNames();
            return bTraitDefNames.Contains(trait.def.defName);
        }

        public static int CalculateDifficultyLevel(Map map)
        {
            int totalTraits = GetTotalTraitCount(map);
            if (totalTraits < 15)
                return 0;

            int level = totalTraits / 15;
            return System.Math.Min(level, 8);
        }

        public static float GetThreatPointsFactor(int difficultyLevel, Map map)
        {
            if (map == null)
                return 1.0f;

            float ourThreatFactor = 1.0f + (difficultyLevel * 0.3f);
            
            return ourThreatFactor;
        }

        public static float GetColonyWealth(Map map)
        {
            if (map == null)
                return 0f;

            return map.wealthWatcher.WealthTotal;
        }

        public static float CalculateRewardValue(Map map)
        {
            int bTraitCount = GetBTraitCount(map);
            return bTraitCount * 100f;
        }

        public static List<MissingResourceType> DetectMissingResources(Map map)
        {
            var missingResources = new List<MissingResourceType>();

            if (map == null || map.resourceCounter == null)
                return missingResources;

            int foodCount = map.resourceCounter.GetCount(ThingDef.Named("RawPotatoes"));
            if (foodCount < 200)
            {
                missingResources.Add(MissingResourceType.Food);
            }

            int medicineCount = map.resourceCounter.GetCount(ThingDef.Named("MedicineIndustrial"));
            if (medicineCount < 20)
            {
                missingResources.Add(MissingResourceType.Medicine);
            }

            int steelCount = map.resourceCounter.GetCount(ThingDef.Named("Steel"));
            if (steelCount < 500)
            {
                missingResources.Add(MissingResourceType.Steel);
            }

            int woodCount = map.resourceCounter.GetCount(ThingDef.Named("WoodLog"));
            if (woodCount < 300)
            {
                missingResources.Add(MissingResourceType.Wood);
            }

            int componentCount = map.resourceCounter.GetCount(ThingDef.Named("ComponentIndustrial"));
            if (componentCount < 30)
            {
                missingResources.Add(MissingResourceType.Components);
            }

            return missingResources;
        }

        public static ThingDef GetResourceThingDef(MissingResourceType resourceType)
        {
            switch (resourceType)
            {
                case MissingResourceType.Food:
                    return ThingDef.Named("RawPotatoes");
                case MissingResourceType.Medicine:
                    return ThingDef.Named("MedicineIndustrial");
                case MissingResourceType.Steel:
                    return ThingDef.Named("Steel");
                case MissingResourceType.Wood:
                    return ThingDef.Named("WoodLog");
                case MissingResourceType.Components:
                    return ThingDef.Named("ComponentIndustrial");
                default:
                    return null;
            }
        }

        public static List<ThingDef> GetSpecialItems()
        {
            var specialItems = new List<ThingDef>();

            specialItems.Add(ThingDef.Named("TraitExtractor"));
            specialItems.Add(ThingDef.Named("TraitRemover"));
            specialItems.Add(ThingDef.Named("QING_TraitMutationAgent"));
            specialItems.Add(ThingDef.Named("QING_ArchotechTraitExtractor"));
            specialItems.Add(ThingDef.Named("QING_TraitCopier"));

            specialItems.Add(ThingDef.Named("MechSerumHealer"));
            specialItems.Add(ThingDef.Named("MechSerumResurrector"));
            specialItems.Add(ThingDef.Named("Apparel_ShieldBelt"));
            specialItems.Add(ThingDef.Named("Apparel_SmokepopBelt"));

            return specialItems.Where(def => def != null).ToList();
        }

        public static bool ShouldReduceDiseaseChance(Map map)
        {
            int difficultyLevel = CalculateDifficultyLevel(map);
            return difficultyLevel < 8;
        }

        public static List<string> GetBTraitDefNames()
        {
            var bTraitDefNames = new List<string>();
            foreach (var listDef in DefDatabase<QING_Traits.TraitRaritySystem.TraitRarityListDef>.AllDefs)
            {
                if (listDef.rarity == QING_Traits.TraitRaritySystem.RarityType.B)
                {
                    foreach (var traitDefName in listDef.traitDefNames)
                    {
                        if (!bTraitDefNames.Contains(traitDefName))
                        {
                            bTraitDefNames.Add(traitDefName);
                        }
                    }
                }
            }
            return bTraitDefNames;
        }

        /// <summary>
        /// 获取单个特性的苦难点贡献
        /// </summary>
        public static int GetTraitSufferingPoints(Trait trait)
        {
            if (trait == null)
                return 0;

            var rarity = GetTraitRarity(trait);
            switch (rarity)
            {
                case QING_Traits.TraitRaritySystem.RarityType.B:
                    return 3;
                case QING_Traits.TraitRaritySystem.RarityType.N:
                    return 0;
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

        /// <summary>
        /// 计算殖民者的苦难点贡献
        /// 根据策划案规则：
        /// B级负面特性：+3点/天
        /// N级普通特性：0点/天
        /// R级稀有正面特性：-1点/天
        /// SR级超稀有正面特性：-3点/天
        /// SSR级史诗正面特性：-6点/天
        /// UR级传说正面特性：-10点/天
        /// </summary>
        public static int CalculatePawnSufferingContribution(Pawn pawn)
        {
            if (pawn == null || pawn.story?.traits == null)
                return 0;

            int totalContribution = 0;

            foreach (var trait in pawn.story.traits.allTraits)
            {
                totalContribution += GetTraitSufferingPoints(trait);
            }

            return totalContribution;
        }

        /// <summary>
        /// 获取殖民地的B级特性数量
        /// </summary>
        public static int GetBTraitCountForSuffering(Map map)
        {
            if (map == null || map.mapPawns == null)
                return 0;

            int bTraitCount = 0;

            foreach (var pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                    continue;

                if (pawn.story?.traits != null)
                {
                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        var rarity = GetTraitRarity(trait);
                        if (rarity == QING_Traits.TraitRaritySystem.RarityType.B)
                        {
                            bTraitCount++;
                        }
                    }
                }
            }

            return bTraitCount;
        }
    }

    public enum MissingResourceType
    {
        Food,
        Medicine,
        Steel,
        Wood,
        Components
    }
}

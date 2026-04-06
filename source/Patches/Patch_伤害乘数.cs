using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    [StaticConstructorOnStartup]
    public static class Patch_伤害乘数
    {
        static Patch_伤害乘数()
        {
            Harmony harmony = new Harmony("rimworld.qing.traits.damagefactors");
            
            // 对建筑造成的伤害乘数补丁
            harmony.Patch(
                AccessTools.Method(typeof(DamageWorker), nameof(DamageWorker.Apply)),
                prefix: new HarmonyMethod(typeof(Patch_伤害乘数), nameof(HautsDamageWorker_ApplyPrefix))
            );
            
            // 对非自然实体造成的伤害乘数补丁
            harmony.Patch(
                AccessTools.Method(typeof(DamageWorker_AddInjury), nameof(DamageWorker_AddInjury.Apply)),
                prefix: new HarmonyMethod(typeof(Patch_伤害乘数), nameof(HautsDamageWorker_AddInjury_ApplyPrefix))
            );
        }
        
        /// <summary>
        /// 对建筑造成的伤害乘数补丁
        /// </summary>
        /// <param name="dinfo">伤害信息</param>
        /// <param name="victim">伤害目标</param>
        public static void HautsDamageWorker_ApplyPrefix(ref DamageInfo dinfo, Thing victim)
        {
            if (dinfo.Instigator != null && dinfo.Instigator is Pawn p && 
                victim.def.category == ThingCategory.Building && 
                victim.def.useHitPoints && 
                dinfo.Def != DamageDefOf.Mining)
            {
                float breachDamageFactor = p.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_BreachDamageFactor);
                if (breachDamageFactor != 1f)
                {
                    DamageInfo dinfo2 = new DamageInfo(
                        dinfo.Def, 
                        dinfo.Amount * breachDamageFactor, 
                        dinfo.ArmorPenetrationInt, 
                        -dinfo.Angle, 
                        dinfo.Instigator, 
                        dinfo.HitPart, 
                        dinfo.Weapon, 
                        dinfo.Category, 
                        dinfo.IntendedTarget, 
                        dinfo.InstigatorGuilty, 
                        dinfo.SpawnFilth
                    );
                    dinfo = dinfo2;
                }
            }
        }
        
        /// <summary>
        /// 对非自然实体造成的伤害乘数补丁
        /// </summary>
        /// <param name="dinfo">伤害信息</param>
        /// <param name="thing">伤害目标</param>
        public static void HautsDamageWorker_AddInjury_ApplyPrefix(ref DamageInfo dinfo, Thing thing)
        {
            if (dinfo.Instigator != null && dinfo.Instigator is Pawn p)
            {
                if (thing is Pawn p2 && (p2.RaceProps.IsAnomalyEntity || p2.IsMutant))
                {
                    float entityDamageFactor = p.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_EntityDamageFactor);
                    if (entityDamageFactor != 1f)
                    {
                        DamageInfo dinfo2 = new DamageInfo(
                            dinfo.Def, 
                            dinfo.Amount * entityDamageFactor, 
                            dinfo.ArmorPenetrationInt, 
                            -dinfo.Angle, 
                            dinfo.Instigator, 
                            dinfo.HitPart, 
                            dinfo.Weapon, 
                            dinfo.Category, 
                            dinfo.IntendedTarget, 
                            dinfo.InstigatorGuilty, 
                            dinfo.SpawnFilth
                        );
                        dinfo = dinfo2;
                    }
                }
            }
        }
    }
}

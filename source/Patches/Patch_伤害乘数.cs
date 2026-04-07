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
            
            Log.Message("[QING_Traits] 伤害乘数补丁已注册");
        }
        
        /// <summary>
        /// 对建筑造成的伤害乘数补丁
        /// </summary>
        /// <param name="dinfo">伤害信息</param>
        /// <param name="victim">伤害目标</param>
        public static void HautsDamageWorker_ApplyPrefix(ref DamageInfo dinfo, Thing victim)
        {
            Pawn pawn = null;
            bool flag = false;
            if (dinfo.Instigator != null)
            {
                pawn = (dinfo.Instigator as Pawn);
                if (pawn != null && victim.def.category == ThingCategory.Building && victim.def.useHitPoints)
                {
                    flag = (dinfo.Def != DamageDefOf.Mining);
                }
            }
            if (flag && pawn != null)
            {
                float breachDamageFactor = pawn.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_BreachDamageFactor, true, -1);
                if (breachDamageFactor != 1f)
                {
                    DamageInfo damageInfo = new DamageInfo(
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
                        dinfo.SpawnFilth, 
                        QualityCategory.Normal, 
                        true, 
                        false
                    );
                    dinfo = damageInfo;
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
            Pawn pawn = null;
            bool flag = false;
            if (dinfo.Instigator != null)
            {
                pawn = (dinfo.Instigator as Pawn);
                flag = (pawn != null);
            }
            if (flag && pawn != null)
            {
                Pawn pawn2 = thing as Pawn;
                bool flag3 = pawn2 != null && (pawn2.RaceProps.IsAnomalyEntity || pawn2.IsMutant);
                if (flag3)
                {
                    float entityDamageFactor = pawn.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_EntityDamageFactor, true, -1);
                    if (entityDamageFactor != 1f)
                    {
                        DamageInfo damageInfo = new DamageInfo(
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
                            dinfo.SpawnFilth, 
                            QualityCategory.Normal, 
                            true, 
                            false
                        );
                        dinfo = damageInfo;
                    }
                }
            }
        }
    }
}

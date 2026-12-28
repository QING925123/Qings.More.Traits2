using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    [StaticConstructorOnStartup]
    internal static class Patch_伤害乘数
    {
        static Patch_伤害乘数()
        {
            // 直接从总线取主干通道实例。
            // 历史上这里自建 Harmony("rimworld.qing.traits.damagefactors")，命名前缀不符合
            // Q.M.Patch.* 规范，且卸载时要单独点名；现已迁回主干——
            // 补丁行为一字未改，只是归属与卸载粒度统一到了总线。
            Harmony harmony = QING_Traits.PatchSystem.PatchRegistry.MainHarmony;
            
            // 对建筑造成的伤害乘数补丁
            harmony.Patch(
                AccessTools.Method(typeof(DamageWorker), nameof(DamageWorker.Apply)),
                prefix: new HarmonyMethod(typeof(Patch_伤害乘数), nameof(HautsDamageWorker_ApplyPrefix)),
                postfix: new HarmonyMethod(typeof(Patch_伤害乘数), nameof(BreachShockwavePostfix))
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
        public static void HautsDamageWorker_ApplyPrefix(ref DamageInfo dinfo, Thing victim, out Map __state)
        {
            __state = victim is Building { Spawned: true } &&
                dinfo.Instigator is Pawn attacker &&
                Ability_ToggleMode.IsActive(attacker, QING_TraitsDefOf.QING_BreachShockwave)
                ? victim.Map : null;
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
                    DamageInfo damageInfo = new(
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
        
        private static void BreachShockwavePostfix(Thing victim, Map __state)
        {
            if (__state == null || !victim.Destroyed) return;

            CellRect footprint = victim.OccupiedRect();
            var neighbors = new HashSet<Building>();
            foreach (IntVec3 cell in footprint.ExpandedBy(1))
            {
                if (!cell.InBounds(__state)) continue;
                bool outsideX = cell.x < footprint.minX || cell.x > footprint.maxX;
                bool outsideZ = cell.z < footprint.minZ || cell.z > footprint.maxZ;
                if (outsideX == outsideZ) continue;

                foreach (Thing thing in cell.GetThingList(__state))
                    if (thing is Building { Spawned: true } building &&
                        building.def.useHitPoints && building.def.destroyable)
                        neighbors.Add(building);
            }

            FleckMaker.Static(victim.Position, __state, QING_TraitsDefOf.QING_Fleck_QuakeWave, 0.6f);
            foreach (Building building in neighbors)
            {
                if (!building.Spawned) continue;
                // 直接按耐久扣减，避免伤害倍率和冲击波递归。致死时走原版建筑销毁。
                int loss = (building.MaxHitPoints + 2) / 5;
                building.HitPoints = System.Math.Max(0, building.HitPoints - loss);
                if (building.HitPoints == 0)
                    building.Kill();
            }
        }

        /// <summary>
        /// 对非自然实体和机械族造成的伤害乘数补丁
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
                // 检测1：异常实体和突变体
                bool isEntity = thing is Pawn pawn2 && (pawn2.RaceProps.IsAnomalyEntity || pawn2.IsMutant);
                if (isEntity)
                {
                    float entityDamageFactor = pawn.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_EntityDamageFactor, true, -1);
                    if (entityDamageFactor != 1f)
                    {
                        ModifyDamageInfo(ref dinfo, entityDamageFactor);
                    }
                }
                
                // 检测2：机械族
                bool isMechanoid = thing is Pawn pawn3 && pawn3.RaceProps.IsMechanoid;
                if (isMechanoid)
                {
                    float mechanoidDamageFactor = pawn.GetStatValue(QING_Traits.QING_TraitsDefOf.QING_MechanoidDamageFactor, true, -1);
                    if (mechanoidDamageFactor != 1f)
                    {
                        ModifyDamageInfo(ref dinfo, mechanoidDamageFactor);
                    }
                }
            }
        }
        
        /// <summary>
        /// 修改伤害信息的辅助方法（优化代码复用）
        /// </summary>
        /// <param name="dinfo">原始伤害信息</param>
        /// <param name="factor">伤害倍率</param>
        private static void ModifyDamageInfo(ref DamageInfo dinfo, float factor)
        {
            DamageInfo damageInfo = new(
                dinfo.Def, 
                dinfo.Amount * factor, 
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

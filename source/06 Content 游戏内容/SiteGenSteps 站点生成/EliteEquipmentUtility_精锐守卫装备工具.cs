using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 精锐守卫装备工具
    ///
    /// 按 QING_EliteLoadoutDef 档位给守卫配装（武器 / 护甲 / 技能下限），
    /// 供哨所生成器 QING_GenStep_Outpost_Elite 调用。
    ///
    /// 修正记录（相对旧版）：
    ///   旧版写死 "Apparel_MarineArmor" / "Apparel_MarineHelmet"，这两个 defName 在原版并不存在
    ///   （真实 defName 是 Apparel_PowerArmor / Apparel_PowerArmorHelmet），
    ///   GetNamedSilentFail 静默返回 null，导致精锐守卫的护甲从未真正穿上。
    ///   现在改为由 Def 直接引用 ThingDef，写错会在加载期报红字。
    /// </summary>
    internal static class QING_EliteEquipmentUtility
    {
        /// <summary>
        /// 给单个守卫按档位装备。loadout 为空时直接跳过（表示本档不加装）。
        /// </summary>
        public static void GiveEliteEquipment(Pawn pawn, QING_EliteLoadoutDef loadout)
        {
            if (pawn == null || loadout == null)
            {
                return;
            }

            try
            {
                GiveWeapon(pawn, loadout);
                GiveApparel(pawn, loadout);
                BoostSkills(pawn, loadout);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING特性任务] 给守卫装备「{loadout.label}」失败: {ex}");
            }
        }

        /// <summary>
        /// 武器：仅在守卫当前没有主武器时装备候选列表里的第一件（避免顶掉原版已给的武器）。
        /// </summary>
        private static void GiveWeapon(Pawn pawn, QING_EliteLoadoutDef loadout)
        {
            if (pawn.equipment == null || pawn.equipment.Primary != null)
            {
                return;
            }
            if (loadout.weapons == null || loadout.weapons.Count == 0)
            {
                return;
            }

            for (int i = 0; i < loadout.weapons.Count; i++)
            {
                ThingDef weaponDef = loadout.weapons[i];
                if (weaponDef == null)
                {
                    continue;
                }

                ThingWithComps weapon = ThingMaker.MakeThing(weaponDef) as ThingWithComps;
                if (weapon != null)
                {
                    pawn.equipment.AddEquipment(weapon);
                    return;
                }
            }
        }

        /// <summary>
        /// 护甲：逐件穿戴，已穿同款则跳过。
        /// </summary>
        private static void GiveApparel(Pawn pawn, QING_EliteLoadoutDef loadout)
        {
            if (pawn.apparel == null || loadout.apparel == null)
            {
                return;
            }

            for (int i = 0; i < loadout.apparel.Count; i++)
            {
                ThingDef apparelDef = loadout.apparel[i];
                if (apparelDef == null)
                {
                    continue;
                }

                bool skipApparel = false;
                foreach (Apparel worn in pawn.apparel.WornApparel)
                {
                    if (worn.def == apparelDef || (!loadout.replaceSameLayerApparel &&
                        !ApparelUtility.CanWearTogether(apparelDef, worn.def, pawn.RaceProps.body)))
                    {
                        skipApparel = true;
                        break;
                    }
                }
                if (skipApparel)
                {
                    continue;
                }

                Apparel apparel = ThingMaker.MakeThing(apparelDef) as Apparel;
                if (apparel != null)
                {
                    // Wear 的第二个参数只控制旧衣物是否掉到地图上。
                    pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                }
            }
        }

        /// <summary>
        /// 技能：把射击/近战抬到档位配置的下限（只抬高，不降低原版给的等级）。
        /// </summary>
        private static void BoostSkills(Pawn pawn, QING_EliteLoadoutDef loadout)
        {
            if (pawn.skills == null)
            {
                return;
            }

            if (loadout.shootingLevel > 0)
            {
                SkillRecord shoot = pawn.skills.GetSkill(SkillDefOf.Shooting);
                if (shoot != null)
                {
                    shoot.Level = Mathf.Max(shoot.Level, loadout.shootingLevel);
                }
            }

            if (loadout.meleeLevel > 0)
            {
                SkillRecord melee = pawn.skills.GetSkill(SkillDefOf.Melee);
                if (melee != null)
                {
                    melee.Level = Mathf.Max(melee.Level, loadout.meleeLevel);
                }
            }
        }
    }
}

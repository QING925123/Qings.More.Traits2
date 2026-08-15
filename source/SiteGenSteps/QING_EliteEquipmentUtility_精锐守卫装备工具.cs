using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 精锐守卫装备工具
    /// 给守卫穿戴海军陆战队装甲/头盔、电荷步枪，并强化战斗技能，
    /// 供哨所守卫（QING_GenStep_Outpost_Elite）与监狱守卫（QING_GenStep_PrisonerGuards）共用，
    /// 确保所有任务敌人的装备威胁一致
    /// </summary>
    public static class QING_EliteEquipmentUtility
    {
        /// <summary>
        /// 给单个守卫装备精锐装备：
        /// - 武器：电荷步枪（仅当没有主武器时装备）
        /// - 装甲：海军陆战队装甲 + 陆战队头盔（强制替换同层旧防具）
        /// - 技能：强化射击/近战
        /// </summary>
        public static void GiveEliteEquipment(Pawn pawn)
        {
            try
            {
                if (pawn == null) return;

                // 武器：电荷步枪（仅当没有主武器时装备）
                if (pawn.equipment != null && pawn.equipment.Primary == null)
                {
                    ThingDef weaponDef = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_ChargeRifle");
                    if (weaponDef != null)
                    {
                        ThingWithComps weapon = (ThingWithComps)ThingMaker.MakeThing(weaponDef);
                        pawn.equipment.AddEquipment(weapon);
                    }
                }

                // 装甲：海军陆战队装甲 + 头盔（强制替换同层旧防具）
                if (pawn.apparel != null)
                {
                    TryWearApparel(pawn, "Apparel_MarineArmor", replaceSameLayer: true);
                    TryWearApparel(pawn, "Apparel_MarineHelmet", replaceSameLayer: true);
                }

                // 技能强化：精锐守卫具备更高的战斗技巧，显著提升威胁
                if (pawn.skills != null)
                {
                    SkillRecord shoot = pawn.skills.GetSkill(SkillDefOf.Shooting);
                    if (shoot != null) shoot.Level = Mathf.Max(shoot.Level, 12);

                    SkillRecord melee = pawn.skills.GetSkill(SkillDefOf.Melee);
                    if (melee != null) melee.Level = Mathf.Max(melee.Level, 8);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING特性任务] 给守卫装备精锐装备失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 尝试为小人穿戴指定护甲，若已穿着同类护甲则跳过；
        /// replaceSameLayer 为 true 时强制替换同层旧防具（掉落旧装备）
        /// </summary>
        private static void TryWearApparel(Pawn pawn, string apparelDefName, bool replaceSameLayer = false)
        {
            ThingDef apparelDef = DefDatabase<ThingDef>.GetNamedSilentFail(apparelDefName);
            if (apparelDef == null) return;

            foreach (Apparel worn in pawn.apparel.WornApparel)
            {
                if (worn.def == apparelDef) return;
            }

            Apparel apparel = (Apparel)ThingMaker.MakeThing(apparelDef);
            pawn.apparel.Wear(apparel, replaceSameLayer);
        }
    }
}

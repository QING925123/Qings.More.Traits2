using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.Utilities;
using QING_Traits.CacheSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>施加健康状态、选择部位并处理装备掉落。</summary>
    public partial class CompTraitAttackEffect
    {
        /// <summary>
        /// 施加Hediff效果
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="config">效果配置</param>
        /// <returns>是否成功施加</returns>
        private bool ApplyHediffEffect(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            if (target == null || target.Dead)
            {
                return false;
            }

            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(config.hediffDefName);
            if (hediffDef == null)
            {
                return false;
            }

            if (target.Dead)
            {
                return false;
            }

            Hediff existingHediff = target.health.hediffSet.GetFirstHediffOfDef(hediffDef);

            if (existingHediff != null)
            {
                HediffComp_AcidErosion acidComp = existingHediff.TryGetComp<HediffComp_AcidErosion>();
                if (acidComp != null)
                {
                    acidComp.UpdateDamageSource();
                    acidComp.damageInstigator = instigator;
                }
                else
                {
                    existingHediff.Severity = Math.Min(existingHediff.Severity + config.initialSeverity, existingHediff.def.maxSeverity);
                }
            }
            else
            {
                BodyPartRecord bodyPart = null;

                // 对于需要身体部位的Hediff类型（如Burn、Frostbite、BloodLoss等），必须先确定身体部位
                // 因为MakeHediff需要传入身体部位
                if (config.randomBodyPart ||
                    hediffDef.hediffClass == typeof(Hediff_Injury) ||
                    typeof(Hediff_Injury).IsAssignableFrom(hediffDef.hediffClass) ||
                    hediffDef.defName == "BloodLoss" || // 特殊处理BloodLoss
                    hediffDef.defName == "Burn" ||     // 特殊处理Burn
                    hediffDef.defName == "Frostbite")   // 特殊处理Frostbite
                {
                    bodyPart = this.GetRandomBodyPart(target);
                }

                if (target.Dead)
                {
                    return false;
                }

                // 对于Hediff_Injury类型，必须在MakeHediff时传入身体部位
                Hediff hediff = HediffMaker.MakeHediff(hediffDef, target, bodyPart);
                hediff.Severity = config.initialSeverity;

                target.health.AddHediff(hediff, bodyPart, null, null);

                HediffComp_AcidErosion acidComp = hediff.TryGetComp<HediffComp_AcidErosion>();
                if (acidComp != null)
                {
                    acidComp.UpdateDamageSource();
                    acidComp.damageInstigator = instigator;
                }
            }

            // 冷却记录已由 CheckCooldown 统一管理
            return true;
        }

        /// <summary>
        /// 获取随机身体部位
        /// 优先选择重要部位（如头部、躯干），但也可能选择其他部位
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <returns>随机选择的身体部位</returns>
        private BodyPartRecord GetRandomBodyPart(Pawn target)
        {
            if (target == null || target.health == null || target.health.hediffSet == null)
            {
                return null;
            }

            List<BodyPartRecord> availableParts = [.. target.health.hediffSet.GetNotMissingParts()];

            if (availableParts.Count == 0)
            {
                return null;
            }

            List<BodyPartRecord> importantParts = [];
            foreach (BodyPartRecord part in availableParts)
            {
                if (part.def.tags.Contains(BodyPartTagDefOf.ConsciousnessSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.BloodPumpingSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.BreathingSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.BloodFiltrationSource) ||
                    part.def.tags.Contains(BodyPartTagDefOf.MetabolismSource))
                {
                    importantParts.Add(part);
                }
            }

            // 使用联机兼容的确定性随机数，确保联机同步
            if (importantParts.Count > 0 && MPSafeRandom.Value(target, "ImportantPartSelect") < 0.7f)
            {
                // 联机兼容：替换 RandomElement（context 与上面的概率判定区分开，避免同 tick 同种子）
                return MPSafeRandom.SelectFromList(importantParts, target, "ImportantPartPick");
            }

            // 联机兼容：替换 RandomElement
            return MPSafeRandom.SelectFromList(availableParts, target, "AvailablePartPick");
        }

        /// <summary>
        /// 尝试打落目标的主武器
        /// 使用原版 pawn.equipment.TryDropEquipment API
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <returns>是否成功打落武器</returns>
        private bool TryDropTargetEquipment(Pawn target, Pawn instigator)
        {
            // 目标必须有装备追踪器且必须有主武器
            if (target.equipment == null || target.equipment.Primary == null)
            {
                return false;
            }

            ThingWithComps weapon = target.equipment.Primary;

            // 尝试掉落武器到目标当前位置
            if (target.equipment.TryDropEquipment(weapon, out ThingWithComps droppedWeapon, target.Position))
            {
                // 掉落成功，发送通知消息
                Messages.Message(
                    "QING_DisarmedByAttacker".Translate(
                        instigator.Named("PAWN"),
                        target.Named("VICTIM"),
                        droppedWeapon.Named("WEAPON")
                    ),
                    target,
                    MessageTypeDefOf.NeutralEvent
                );
                return true;
            }

            return false;
        }

        /// <summary>
        /// 尝试随机打落目标一件装备（武器或护甲）
        /// 优先收集所有可掉落装备（武器 + 非绑定护甲），随机选择一件进行掉落
        /// 绑定状态（Locked）的护甲不会被选中
        /// </summary>
        /// <param name="target">目标Pawn</param>
        /// <param name="instigator">攻击者</param>
        /// <returns>是否成功打落装备</returns>
        private bool TryDropRandomEquipment(Pawn target, Pawn instigator)
        {
            // 构建可掉落装备列表
            List<Thing> droppableItems = [];

            // 1. 主武器（如果有）
            if (target.equipment?.Primary != null)
            {
                droppableItems.Add(target.equipment.Primary);
            }

            // 2. 所有非绑定的护甲
            if (target.apparel != null)
            {
                foreach (Apparel ap in target.apparel.WornApparel)
                {
                    if (!target.apparel.IsLocked(ap))
                    {
                        droppableItems.Add(ap);
                    }
                }
            }

            // 没有可掉落的装备
            if (droppableItems.Count == 0)
            {
                return false;
            }

            // 随机选择一件（联机兼容：替换 RandomElement）
            Thing selected = MPSafeRandom.SelectFromList(droppableItems, target, "DropRandomEquipmentPick");

            bool dropped = false;
            Thing droppedThing = null;

            // ⚠️ 注意：Apparel 继承自 ThingWithComps，必须先检查 Apparel
            if (selected is Apparel apparel)
            {
                // 打落护甲
                if (target.apparel.TryDrop(apparel, out Apparel droppedApparel, target.Position))
                {
                    dropped = true;
                    droppedThing = droppedApparel;
                }
            }
            else if (selected is ThingWithComps weapon)
            {
                // 打落武器
                if (target.equipment.TryDropEquipment(weapon, out ThingWithComps droppedWeapon, target.Position))
                {
                    dropped = true;
                    droppedThing = droppedWeapon;
                }
            }

            if (dropped && droppedThing != null)
            {
                Messages.Message(
                    "QING_DisarmedByAttacker".Translate(
                        instigator.Named("PAWN"),
                        target.Named("VICTIM"),
                        droppedThing.Named("WEAPON")
                    ),
                    target,
                    MessageTypeDefOf.NeutralEvent
                );
            }

            return dropped;
        }
    }
}

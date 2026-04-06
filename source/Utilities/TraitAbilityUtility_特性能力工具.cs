using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public static class TraitAbilityUtility
    {

        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            // 检查是否为克隆体，如果是则跳过技能赋予
            if (CompAbilityEffect_SelfClone.ClonePawnIDs.Contains(pawn.thingIDNumber))
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    Log.Message($"[TraitAbility] {pawn.LabelShort} 是克隆体，跳过技能赋予");
                return;
            }

            var ext = trait.def.GetModExtension<TraitAbilityExtension>();
            if (ext == null || ext.abilities == null) return;

            // 如果 abilities 组件还未初始化，延迟处理
            if (pawn.abilities == null)
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    Log.Message($"[TraitAbility] {pawn.LabelShort} 的 abilities 组件未初始化，跳过技能赋予");
                return;
            }

            foreach (var abilityDef in ext.abilities)
            {
                GiveAbility(pawn, abilityDef);
            }

            // 显示自定义消息 (仅在通知开启时)
            if (!ext.customAddedMessage.NullOrEmpty() && pawn.Map != null && pawn.Map == Find.CurrentMap && Qing_Mod.Settings.ShowTraitNotifications)
            {
                Messages.Message(ext.customAddedMessage.Translate(pawn.Named("PAWN")), pawn, MessageTypeDefOf.NeutralEvent);
            }
        }

        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null || pawn.abilities == null) return;

            var ext = trait.def.GetModExtension<TraitAbilityExtension>();
            if (ext == null || ext.abilities == null) return;

            foreach (var abilityDef in ext.abilities)
            {
                TryRemoveAbility(pawn, abilityDef);
            }

            // 关键修复：在特性移除后，检查并清理可能的孤儿技能
            CleanupOrphanedAbilities(pawn);
        }

        /// <summary>
        /// 清理孤儿技能：没有对应特性但由本mod添加的技能
        /// </summary>
        public static void CleanupOrphanedAbilities(Pawn pawn)
        {
            if (pawn == null || pawn.abilities == null || pawn.story?.traits == null) return;

            // 获取当前所有特性会添加的技能
            var traitAbilityDefs = new HashSet<AbilityDef>();
            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait == null || trait.Suppressed) continue;
                
                var ext = trait.def.GetModExtension<TraitAbilityExtension>();
                if (ext?.abilities != null)
                {
                    foreach (var abilityDef in ext.abilities)
                    {
                        if (abilityDef != null)
                        {
                            traitAbilityDefs.Add(abilityDef);
                        }
                    }
                }
            }

            // 检查所有技能，清理孤儿技能
            var abilitiesToCheck = pawn.abilities.abilities;
            int removedCount = 0;

            // 创建要移除的技能列表，避免在遍历过程中修改集合
            var abilitiesToRemove = new List<AbilityDef>();

            foreach (var ability in abilitiesToCheck)
            {
                if (ability == null || ability.def == null) continue;
                
                // 检查这个技能是否由本mod的特性添加
                // 1. 检查是否在当前特性的技能列表中
                bool hasCorrespondingTrait = traitAbilityDefs.Contains(ability.def);
                
                // 2. 检查引用计数
                int refCount = Qing_TraitManager.GetAbilityRefCount(pawn, ability.def);
                
                // 3. 检查是否是本mod添加的技能（通过技能defName前缀）
                bool isOurModAbility = ability.def.defName.StartsWith("QING_");
                
                // 情况1：技能在我们的mod能力列表中，但没有对应特性
                // 情况2：技能有引用计数（由我们mod管理），但没有对应特性
                // 情况3：技能是我们mod的能力，但没有对应特性
                if ((isOurModAbility || refCount > 0) && !hasCorrespondingTrait)
                {
                    // 安全检查：如果该技能由基因强制提供，则不能移除
                    if (pawn.genes != null && pawn.genes.GenesListForReading.Any(g => g.Active && g.def.abilities != null && g.def.abilities.Contains(ability.def)))
                    {
                        continue;
                    }
                    
                    // 安全检查：如果是灵能，通常不应由特性移除逻辑直接删除
                    if (ability.def.IsPsycast)
                    {
                        continue;
                    }
                    
                    abilitiesToRemove.Add(ability.def);
                }
            }

            // 执行移除操作
            foreach (var abilityDef in abilitiesToRemove)
            {
                // 强制将引用计数归零并移除技能
                Qing_TraitManager.ResetAbilityRefCount(pawn, abilityDef);
                pawn.abilities.RemoveAbility(abilityDef);
                removedCount++;

                if (Qing_Mod.Settings.ShowDebugLog)
                {
                    LogUtil.Message($"[孤儿技能清理] 移除了 {pawn.LabelShort} 的孤儿技能: {abilityDef.defName}");
                }
            }

            if (removedCount > 0 && Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[孤儿技能清理] 清理了 {pawn.LabelShort} 的 {removedCount} 个孤儿技能");
            }
        }

        private static void GiveAbility(Pawn pawn, AbilityDef ability)
        {
            if (ability == null) return;

            // 皇权 DLC 适配：如果技能是灵能，且目标没有启灵神经，则赋予 1 级
            if (ModLister.RoyaltyInstalled && ability.IsPsycast)
            {
                if (pawn.GetPsylinkLevel() <= 0)
                {
                    pawn.ChangePsylinkLevel(1, true);
                }
            }

            // 增加引用计数
            Qing_TraitManager.IncrementAbilityRefCount(pawn, ability);

            // 如果是第一次添加，且 Pawn 还没有这个技能
            if (pawn.abilities.GetAbility(ability) == null)
            {
                pawn.abilities.GainAbility(ability);
            }
        }

        private static void TryRemoveAbility(Pawn pawn, AbilityDef ability)
        {
            if (ability == null) return;

            // 减少引用计数
            int count = Qing_TraitManager.DecrementAbilityRefCount(pawn, ability);

            // 只有当引用计数归零时，才考虑移除
            if (count <= 0)
            {
                // 安全检查：如果该技能由基因强制提供，则不能移除
                if (pawn.genes != null && pawn.genes.GenesListForReading.Any(g => g.Active && g.def.abilities != null && g.def.abilities.Contains(ability)))
                {
                    return;
                }

                // 安全检查：如果是灵能，通常不应由特性移除逻辑直接删除（除非该特性是唯一来源）
                if (ability.IsPsycast)
                {
                    // 灵能通常是永久获得的，除非有特殊逻辑。
                    // 此处我们保守处理：如果计数归零，暂时不强行移除灵能，除非它是专门绑定的非永久技能。
                    // 如果你希望强行移除，请取消下面代码的注释：
                    // pawn.abilities.RemoveAbility(ability);
                    return;
                }

                var abilityInstance = pawn.abilities.GetAbility(ability);
                if (abilityInstance != null)
                {
                    pawn.abilities.RemoveAbility(ability);
                }
            }
        }
    }
}
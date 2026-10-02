using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace QING_Storytellers
{
    /// <summary>
    /// 回声瓶的主要功能组件
    /// </summary>
    public class CompEchoVial : CompUsable
    {
        /// <summary>
        /// 分身持续时间(1天 = 60000 ticks)
        /// </summary>
        private const int CloneDurationTicks = 60000;

        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Pawn targetPawn = extraTarget.Pawn;
            if (targetPawn == null) return;

            if (this.Props.useJob == null || !this.CanBeUsedBy(pawn, forced))
                return;

            AcceptanceReport acceptanceReport = this.CanBeUsedBy(targetPawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            // 使用自定义 Job
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_UseEchoVial"), this.parent, targetPawn);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);

            Messages.Message("QING_Message_PrepareUseEchoVial".Translate(targetPawn.LabelShort), MessageTypeDefOf.NeutralEvent);
        }

        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike)
                return "QING_EchoVial_HumanOnly".Translate();

            // 派系限制：只能对不敌对的目标使用
            if (p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer) && !p.IsPrisonerOfColony)
            {
                return "QING_EchoVial_NonHostileOnly".Translate();
            }

            if (p.Dead)
                return "QING_EchoVial_Dead".Translate();

            if (p.Map == null)
                return "QING_EchoVial_NoMap".Translate();

            return true;
        }

        public override bool AllowStackWith(Thing other) => false;
    }

    /// <summary>
    /// 回声瓶的目标效果组件
    /// </summary>
    public class CompTargetEffect_EchoVial : CompTargetEffect
    {
        public CompProperties_TargetEffectEchoVial Props => (CompProperties_TargetEffectEchoVial)this.props;

        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            // 外交惩罚
            if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
            {
                if (!targetPawn.IsPrisonerOfColony)
                {
                    targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -30, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                }
            }

            Map map = targetPawn.Map;
            if (map == null) return;

            // 尝试生成分身
            if (TrySpawnClone(targetPawn, map, 60000, out Pawn clone))
            {
                Messages.Message(
                    "QING_Message_UseEchoVialSuccess".Translate(
                        user.LabelShort,
                        targetPawn.LabelShort
                    ),
                    user,
                    MessageTypeDefOf.PositiveEvent
                );
            }
            else
            {
                Messages.Message("QING_Message_UseEchoVialFail".Translate(), MessageTypeDefOf.RejectInput);
            }

            this.parent.Destroy();

            // 添加视觉特效
            if (user.Spawned)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector3 pos = user.DrawPos + new Vector3(
                        Rand.Range(-1f, 1f),
                        0,
                        Rand.Range(-1f, 1f)
                    );
                    FleckMaker.Static(pos, map, FleckDefOf.PsycastAreaEffect, 1.0f);
                }
            }
        }

        /// <summary>
        /// 尝试生成分身
        /// </summary>
        private bool TrySpawnClone(Pawn caster, Map map, int lifetimeTicks, out Pawn clone)
        {
            clone = null;

            if (caster == null || map == null)
                return false;

            // 在施法者附近找生成位置
            if (!CellFinder.TryFindRandomCellNear(
                caster.Position,
                map,
                5,
                c => c.Standable(map) && map.pawnDestinationReservationManager.CanReserve(c, caster, false),
                out IntVec3 spawnLoc))
            {
                return false;
            }

            // 复制Pawn
            clone = DuplicatePawn(caster, map);
            if (clone == null)
                return false;

            try
            {
                // 生成分身
                GenSpawn.Spawn(clone, spawnLoc, map, WipeMode.Vanish);

                // 复制装备
                if (caster.equipment != null && caster.equipment.Primary != null)
                {
                    CopyAndEquipWeapon(caster, clone);
                }

                // 复制服装
                if (caster.apparel != null && clone.apparel != null)
                {
                    CopyAndWearApparel(caster, clone);
                }

                // 添加持续时间hediff
                HediffDef durationHediffDef = HediffDef.Named("QING_EchoCloneDuration");
                if (durationHediffDef != null && clone.health != null)
                {
                    Hediff durationHediff = HediffMaker.MakeHediff(durationHediffDef, clone, null);
                    if (durationHediff != null)
                    {
                        clone.health.AddHediff(durationHediff, null, null, null);
                    }
                }

                // 移除所有能力，防止分身再次使用「自我复制」形成指数级增长
                // 修复：补上 null 脏数据清理与缓存失效通知，与技能版分身 CompAbilityEffect_SelfClone 保持一致
                //   （直接 Clear() 不会使 AllAbilitiesForReading 的缓存失效，可能残留引用导致分身仍能施法）
                if (clone.abilities?.abilities != null)
                {
                    clone.abilities.abilities.RemoveAll(a => a == null);
                    clone.abilities.abilities.Clear();
                    clone.abilities.Notify_TemporaryAbilitiesChanged();
                }

                // 移除负面hediff
                if (clone.health != null && clone.health.hediffSet != null)
                {
                    List<Hediff> badHediffs = [.. clone.health.hediffSet.hediffs.Where(h => h.def.isBad)];
                    foreach (Hediff hediff in badHediffs)
                    {
                        clone.health.RemoveHediff(hediff);
                    }
                }

                // 设置为战斗状态
                if (clone.drafter != null)
                    clone.drafter.Drafted = true;

                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] Failed to spawn echo clone: {ex}");
                clone?.Destroy(DestroyMode.Vanish);
                return false;
            }
        }

        /// <summary>
        /// 复制Pawn
        /// </summary>
        private Pawn DuplicatePawn(Pawn original, Map map)
        {
            if (original == null || map == null)
                return null;

            // 检查是否可以使用异常扩展的复制器
            if (original.RaceProps.Humanlike && ModsConfig.AnomalyActive)
            {
                GameComponent_PawnDuplicator duplicator = Current.Game?.GetComponent<GameComponent_PawnDuplicator>();
                if (duplicator != null)
                {
                    try
                    {
                        Pawn pawn = duplicator.Duplicate(original);
                        if (pawn != null)
                        {
                            PostProcessClone(original, pawn);
                            return pawn;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("[QING_Traits] Failed to use Anomaly duplicator: " + ex.Message);
                    }
                }
            }

            // 使用通用复制方法
            return GenerateGenericDuplicate(original, map);
        }

        /// <summary>
        /// 生成通用复制体
        /// </summary>
        private Pawn GenerateGenericDuplicate(Pawn original, Map map)
        {
            if (original == null || map == null)
                return null;

            PawnKindDef kindDef = original.kindDef;
            Faction faction = original.Faction;

            // 生成新的Pawn
            Pawn pawn = PawnGenerator.GeneratePawn(kindDef, faction, null);

            // 设置名字
            if (original.RaceProps.Humanlike)
            {
                pawn.Name = original.Name;
            }

            // 复制属性
            CopyStoryAndTraits(original, pawn);
            CopyGenes(original, pawn);
            CopyAppearance(original, pawn);
            CopyStyle(original, pawn);
            CopySkills(original, pawn);
            CopyHediffs(original, pawn);
            CopyNeeds(original, pawn);

            PostProcessClone(original, pawn);

            return pawn;
        }

        /// <summary>
        /// 后处理克隆体
        /// 修复：补齐「克隆体标记」步骤，与技能版分身 CompAbilityEffect_SelfClone.PostProcessClone 行为对齐。
        /// 原缺陷：回声瓶分身没有被登记进 ClonePawnIDs，导致
        ///   GameComponent_HediffExtension.EnsureAllPawnAbilities() 每 60 tick 会重新给分身赋予特性能力
        ///   （分身由原版复制器生成，story.traits 已被一并复制，因此它带着和本体一样的特性），
        ///   其中就包含「自我复制」，于是清空能力的努力被抵消，分身可以继续复制、复制体再复制，形成指数级增长。
        /// 标记会在 QING_EchoCloneDuration 上的 HediffComp_CloneDuration 到期销毁分身时自动清除。
        /// </summary>
        private void PostProcessClone(Pawn original, Pawn clone)
        {
            // 防御：调用方虽已判空，此处仍做一次保护，避免克隆失败时写出空引用
            if (clone == null)
                return;

            clone.Notify_DuplicatedFrom(original);
            clone.Drawer.renderer.SetAllGraphicsDirty();
            clone.Notify_DisabledWorkTypesChanged();

            // 标记为克隆体：特性能力赋予逻辑（GameComponent_HediffExtension）与特性能力工具
            // （TraitAbilityUtility）都会跳过该标记，从而避免分身重新获得特性能力。
            // 使用全限定名是因为本文件位于 QING_Storytellers 命名空间，未引入 QING_Traits。
            QING_Traits.CompAbilityEffect_SelfClone.ClonePawnIDs.Add(clone.thingIDNumber);
        }

        /// <summary>
        /// 复制故事和特质
        /// </summary>
        private void CopyStoryAndTraits(Pawn source, Pawn destination)
        {
            if (!source.RaceProps.Humanlike || !destination.RaceProps.Humanlike)
                return;

            destination.story.favoriteColor = source.story.favoriteColor;
            destination.story.Childhood = source.story.Childhood;
            destination.story.Adulthood = source.story.Adulthood;

            foreach (Trait trait in source.story.traits.allTraits)
            {
                if (!ModsConfig.BiotechActive || trait.sourceGene == null)
                {
                    destination.story.traits.GainTrait(new Trait(trait.def, trait.Degree, trait.ScenForced), false);
                }
            }
        }

        /// <summary>
        /// 复制基因
        /// </summary>
        private void CopyGenes(Pawn source, Pawn destination)
        {
            if (!ModsConfig.BiotechActive || source.genes == null || destination.genes == null)
                return;

            destination.genes.Xenogenes.Clear();
            foreach (Gene gene in source.genes.Xenogenes)
            {
                destination.genes.AddGene(gene.def, true);
            }

            destination.genes.Endogenes.Clear();
            foreach (Gene gene in source.genes.Endogenes)
            {
                destination.genes.AddGene(gene.def, false);
            }

            // 处理基因覆盖
            for (int i = 0; i < source.genes.Xenogenes.Count; i++)
            {
                if (source.genes.Xenogenes[i].Overridden)
                {
                    destination.genes.Xenogenes[i].overriddenByGene = destination.genes.GenesListForReading
                        .First(e => e.def == source.genes.Xenogenes[i].overriddenByGene.def);
                }
            }

            for (int i = 0; i < source.genes.Endogenes.Count; i++)
            {
                if (source.genes.Endogenes[i].Overridden)
                {
                    destination.genes.Endogenes[i].overriddenByGene = destination.genes.GenesListForReading
                        .First(e => e.def == source.genes.Endogenes[i].overriddenByGene.def);
                }
            }
        }

        /// <summary>
        /// 复制外观
        /// </summary>
        private void CopyAppearance(Pawn source, Pawn destination)
        {
            if (source.story == null || destination.story == null)
                return;

            destination.story.headType = source.story.headType;
            destination.story.bodyType = source.story.bodyType;
            destination.story.hairDef = source.story.hairDef;
            destination.story.HairColor = source.story.HairColor;
            destination.story.SkinColorBase = source.story.SkinColorBase;
            destination.story.skinColorOverride = source.story.skinColorOverride;
            destination.story.furDef = source.story.furDef;
        }

        /// <summary>
        /// 复制风格
        /// </summary>
        private void CopyStyle(Pawn source, Pawn destination)
        {
            if (source.style == null || destination.style == null)
                return;

            destination.style.beardDef = source.style.beardDef;

            if (ModsConfig.IdeologyActive)
            {
                destination.style.BodyTattoo = source.style.BodyTattoo;
                destination.style.FaceTattoo = source.style.FaceTattoo;
            }
        }

        /// <summary>
        /// 复制技能
        /// </summary>
        private void CopySkills(Pawn source, Pawn destination)
        {
            if (source.skills == null || destination.skills == null)
                return;

            destination.skills.skills.Clear();

            foreach (SkillRecord skillRecord in source.skills.skills)
            {
                SkillRecord item = new(destination, skillRecord.def)
                {
                    levelInt = skillRecord.levelInt,
                    passion = skillRecord.passion,
                    xpSinceLastLevel = skillRecord.xpSinceLastLevel,
                    xpSinceMidnight = skillRecord.xpSinceMidnight
                };
                destination.skills.skills.Add(item);
            }
        }

        /// <summary>
        /// 复制Hediff
        /// </summary>
        private void CopyHediffs(Pawn source, Pawn destination)
        {
            if (source.health == null || destination.health == null)
                return;

            destination.health.hediffSet.hediffs.Clear();

            foreach (Hediff hediff in source.health.hediffSet.hediffs)
            {
                Hediff newHediff = HediffMaker.MakeHediff(hediff.def, destination, hediff.Part);
                newHediff.CopyFrom(hediff);
                destination.health.hediffSet.AddDirect(newHediff, null, null);
            }
        }

        /// <summary>
        /// 复制需求
        /// </summary>
        private void CopyNeeds(Pawn source, Pawn destination)
        {
            if (source.needs == null || destination.needs == null)
                return;

            destination.needs.AllNeeds.Clear();

            foreach (Need need in source.needs.AllNeeds)
            {
                Need need2 = destination.needs.TryGetNeed(need.def);
                if (need2 == null)
                {
                    Need need3 = (Need)Activator.CreateInstance(need.def.needClass, [destination]);
                    need3.def = need.def;
                    destination.needs.AllNeeds.Add(need3);
                    need3.SetInitialLevel();
                    need3.CurLevel = need3.MaxLevel;
                }
            }

            // 机械体特殊处理
            if (destination.RaceProps.IsMechanoid)
            {
                Need_MechEnergy mechEnergy = destination.needs.TryGetNeed<Need_MechEnergy>();
                if (mechEnergy != null)
                    mechEnergy.CurLevel = mechEnergy.MaxLevel;
            }

            // 复制记忆
            if (source.needs.mood != null && destination.needs.mood != null)
            {
                destination.needs.mood.thoughts.memories.Memories.Clear();
                foreach (Thought_Memory memory in source.needs.mood.thoughts.memories.Memories)
                {
                    Thought_Memory newMemory = (Thought_Memory)ThoughtMaker.MakeThought(memory.def);
                    newMemory.CopyFrom(memory);
                    newMemory.pawn = destination;
                    destination.needs.mood.thoughts.memories.Memories.Add(newMemory);
                }
            }
        }

        /// <summary>
        /// 复制并装备武器
        /// </summary>
        private void CopyAndEquipWeapon(Pawn original, Pawn clone)
        {
            ThingWithComps primary = original.equipment.Primary;
            ThingWithComps newWeapon = (ThingWithComps)ThingMaker.MakeThing(primary.def, primary.Stuff);
            newWeapon.HitPoints = primary.HitPoints;

            // 复制品质
            CompQuality compQuality = primary.TryGetComp<CompQuality>();
            if (compQuality != null)
            {
                CompQuality newQuality = newWeapon.TryGetComp<CompQuality>();
                newQuality?.SetQuality(compQuality.Quality, ArtGenerationContext.Outsider);
            }

            // 复制生物编码
            CompBiocodable compBiocodable = primary.TryGetComp<CompBiocodable>();
            if (compBiocodable != null)
            {
                CompBiocodable newBiocodable = newWeapon.TryGetComp<CompBiocodable>();
                newBiocodable?.CodeFor(clone);
            }

            // 装备武器
            if (clone.equipment.Primary != null)
            {
                clone.equipment.Remove(clone.equipment.Primary);
            }
            clone.equipment.AddEquipment(newWeapon);
        }

        /// <summary>
        /// 复制并穿戴服装
        /// </summary>
        private void CopyAndWearApparel(Pawn original, Pawn clone)
        {
            foreach (Apparel apparel in original.apparel.WornApparel)
            {
                Apparel newApparel = (Apparel)ThingMaker.MakeThing(apparel.def, apparel.Stuff);
                newApparel.HitPoints = apparel.HitPoints;

                // 复制品质
                CompQuality compQuality = apparel.TryGetComp<CompQuality>();
                if (compQuality != null)
                {
                    CompQuality newQuality = newApparel.TryGetComp<CompQuality>();
                    newQuality?.SetQuality(compQuality.Quality, ArtGenerationContext.Outsider);
                }

                // 复制生物编码
                CompBiocodable compBiocodable = apparel.TryGetComp<CompBiocodable>();
                if (compBiocodable != null)
                {
                    CompBiocodable newBiocodable = newApparel.TryGetComp<CompBiocodable>();
                    newBiocodable?.CodeFor(clone);
                }

                try
                {
                    clone.apparel.Wear(newApparel, true, false);
                    clone.apparel.Lock(newApparel);
                }
                catch (Exception ex)
                {
                    Log.Warning("[QING_Traits] Failed to wear apparel on clone: " + ex.Message);
                }
            }
        }
    }

    /// <summary>
    /// 回声瓶的组件属性定义
    /// </summary>
    public class CompProperties_TargetEffectEchoVial : CompProperties
    {
        public ThingDef moteDef;
        public CompProperties_TargetEffectEchoVial() => this.compClass = typeof(CompTargetEffect_EchoVial);
    }
}
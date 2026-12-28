using QING_Traits.Utilities;
using QING_Traits.CacheSystem;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace QING_Traits
{
    /// <summary>
    /// 自我复制技能效果组件属性
    /// </summary>
    public class CompProperties_AbilitySelfClone : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 分身持续时间(ticks)
        /// 小于等于 0 时，使用 HediffDef「QING_CloneDuration」自身配置的 disappearsAfterTicks
        /// （当前为 12500 ticks，约 5 小时）；大于 0 时覆盖该值，便于在 XML 里单独精调某个技能的时长。
        /// 修复背景：该字段此前定义后从未被读取，XML 里写 cloneDurationTicks 完全不生效。
        /// </summary>
        public int cloneDurationTicks = -1;

        /// <summary>
        /// 分身数量
        /// </summary>
        public int cloneCount = 1;

        public CompProperties_AbilitySelfClone()
        {
            this.compClass = typeof(CompAbilityEffect_SelfClone);
        }
    }

    /// <summary>
    /// 自我复制技能效果实现
    /// </summary>
    public class CompAbilityEffect_SelfClone : CompAbilityEffect
    {
        /// <summary>
        /// 存储所有克隆体的标记字典
        /// 用于标识哪些Pawn是克隆体，避免特性赋予能力
        /// </summary>
        public static readonly HashSet<int> ClonePawnIDs = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// 缓存管理器单例（供 CacheRegistry 通过反射发现）
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "SelfCloneMark";

            public override int ItemCount => ClonePawnIDs.Count;

            /// <summary>
            /// 作用域：GameState —— 存的是本存档内的分身 Pawn ID
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：143 —— 分身标记，与其它 Pawn 级标记同组
            /// </summary>
            public override int ClearPriority => 143;

            /// <summary>
            /// 状态存储型：这是「该 Pawn 是分身」的标记集合，不是缓存查找结果，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空分身标记（只清索引，不改变身份事实）
        ///
        /// 为什么必须清：ClonePawnIDs 按 Pawn.thingIDNumber 记录分身身份，
        /// 而 thingIDNumber 只在单个存档内唯一，读档 / 开新档后新 Pawn 撞号会被误判为分身，
        /// 从而莫名失去本应赋予的能力。由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        ///
        /// 清空后不会丢失「谁是分身」：Canonical 判定入口是 <see cref="IsClone"/>，
        /// 它会在索引未命中时回扫持久化的分身 Hediff 并补回索引。
        /// </summary>
        public static void ClearAll()
        {
            ClonePawnIDs.Clear();
        }

        /// <summary>
        /// 统一分身判定入口：该 Pawn 是否为「自我复制」产生的分身。
        ///
        /// 为什么不能只查 ClonePawnIDs：
        /// 该集合是 GameState 作用域的缓存，读档 / 开新档时由 CacheRegistry 清空，
        /// 而分身身份本身是持久化的（身上的分身 Hediff 随 Pawn 一起存档）。
        /// 若只查集合，读档后 600 tick 的能力扫描会把「复制来的特性能力」重新补发给分身，
        /// 违反镜影师「不复制能力」的契约，甚至让分身再次获得自我复制。
        ///
        /// 因此这里的约定是：
        ///   · 事实源 = 分身 Hediff（HediffComp_CloneDuration）
        ///   · ClonePawnIDs = 可丢弃的加速索引，未命中时回扫 Hediff 并补回
        /// 覆盖 QING_CloneDuration 与跨模组的 QING_EchoCloneDuration（同一 Comp 类型）。
        /// </summary>
        public static bool IsClone(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            // 快路径：索引命中
            if (ClonePawnIDs.Contains(pawn.thingIDNumber))
            {
                return true;
            }

            // 自愈路径：索引被清空后，用持久化的分身 Hediff 重建
            if (!HasCloneHediff(pawn))
            {
                return false;
            }

            ClonePawnIDs.Add(pawn.thingIDNumber);
            return true;
        }

        /// <summary>
        /// 扫描 Hediff 列表，判断是否存在「分身持续时间」组件。
        /// 用 Comp 类型而非 defName 判定，跨模组的分身变体也能识别。
        /// </summary>
        private static bool HasCloneHediff(Pawn pawn)
        {
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return false;
            }

            for (int i = 0; i < hediffs.Count; i++)
            {
                // TryGetComp 是 Verse.HediffUtility 的扩展方法（1.7 已核实），内部处理非 HediffWithComps 的情况
                if (hediffs[i]?.TryGetComp<HediffComp_CloneDuration>() != null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilitySelfClone Props => (CompProperties_AbilitySelfClone)this.props;

        private static bool Blocked(Pawn caster) =>
            IsClone(caster) || HediffComp_CloneDuration.HasActive(caster);

        public override bool CanCast => base.CanCast && !Blocked(parent.pawn);

        public override bool GizmoDisabled(out string reason)
        {
            if (!Blocked(parent.pawn)) return base.GizmoDisabled(out reason);
            reason = "QING_Mirror_Active".Translate().ToString();
            return true;
        }

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!base.Valid(target, throwMessages))
                return false;

            Pawn caster = this.parent.pawn;

            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                    Messages.Message("QING_SelfClone_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (caster.Map == null)
            {
                if (throwMessages)
                    Messages.Message("QING_SelfClone_NoMap".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (Blocked(caster))
            {
                if (throwMessages) Messages.Message("QING_Mirror_Active".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            return true;
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            if (caster == null || caster.Map == null || Blocked(caster))
            {
                parent.ResetCooldown();
                return;
            }

            Map map = caster.Map;

            // 生成指定数量的分身
            int spawnedCount = 0;
            for (int i = 0; i < Props.cloneCount && !Blocked(caster); i++)
            {
                if (TrySpawnClone(caster, map))
                {
                    spawnedCount++;
                }
            }

            // 显示成功消息
            if (spawnedCount > 0 && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_SelfClone_Success".Translate(
                        caster.LabelShort,
                        spawnedCount
                    ),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            if (spawnedCount > 0)
                Patch_Ability_FinishFx.Confirm(parent, caster);
            else
                parent.ResetCooldown();
        }

        /// <summary>
        /// 尝试生成分身
        /// </summary>
        private bool TrySpawnClone(Pawn caster, Map map)
        {
            if (caster == null || map == null)
                return false;

            Pawn clone = null;
            HediffComp_CloneDuration link = null;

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

                var duration = HediffMaker.MakeHediff(HediffDef.Named("QING_CloneDuration"), clone);
                link = duration.TryGetComp<HediffComp_CloneDuration>()
                    ?? throw new InvalidOperationException("QING_CloneDuration 缺少镜影组件");
                clone.health.AddHediff(duration);
                if (!clone.health.hediffSet.hediffs.Contains(duration))
                    throw new InvalidOperationException("无法附加镜影状态");
                if (Props.cloneDurationTicks > 0)
                    link.SetDuration(Props.cloneDurationTicks);
                link.Bind(caster);
                if (caster.equipment?.Primary != null && clone.equipment != null)
                    CopyAndEquipWeapon(caster, clone, link);
                if (caster.apparel != null && clone.apparel != null)
                    CopyAndWearApparel(caster, clone, link);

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

                QingCastCue.MarkAt(clone, "QING_Fleck_MirrorShard", 1.4f);
                AbilityFxLifecycle.ShowResult(parent, clone, QingFxVisual.Mirror);

                return true;
            }
            catch (Exception ex)
            {
                LogUtil.Error($"Failed to spawn clone: {ex}");
                if (clone != null) ClonePawnIDs.Remove(clone.thingIDNumber);
                link?.Release();
                if (clone is { Destroyed: false }) clone.Destroy(DestroyMode.Vanish);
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
            if (original.RaceProps.Humanlike && ModDetectionUtility.IsAnomalyActive)
            {
                GameComponent_PawnDuplicator duplicator = Current.Game?.GetComponent<GameComponent_PawnDuplicator>();
                if (duplicator != null)
                {
                    try
                    {
                        Pawn pawn = duplicator.Duplicate(original);
                        if (pawn != null)
                        {
                            // 标记为克隆体 + 清空技能列表，两步统一由 PostProcessClone 完成
                            // （此处原先紧跟其后又重复执行了一遍清空，属冗余代码，已移除）
                            PostProcessClone(original, pawn);
                            return pawn;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Warning("Failed to use Anomaly duplicator: " + ex);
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
            PawnGenerationRequest request = new(
                kindDef,
                faction,
                PawnGenerationContext.NonPlayer,
                null,
                forceGenerateNewPawn: true,
                false,
                false,
                true,
                false,
                1f,
                false,
                true,
                false,
                true,
                true,
                false,
                false,
                false,
                false,
                0f,
                0f,
                null,
                1f,
                null,
                null,
                null,
                null,
                null,
                original.ageTracker.AgeBiologicalYearsFloat,
                original.ageTracker.AgeChronologicalYearsFloat,
                original.gender,
                null,
                null,
                null,
                null,
                false,
                false,
                false,
                false,
                null,
                null,
                null,
                null,
                null,
                0f,
                DevelopmentalStage.Adult,
                null,
                null,
                null,
                false,
                false,
                false,
                -1,
                0,
                forceNoGear: true
            );

            Pawn pawn = PawnGenerator.GeneratePawn(request);

            // 设置名字
            if (original.RaceProps.Humanlike)
            {
                pawn.Name = original.Name;
            }

            // 先标记为克隆体，再复制特性（避免能力赋予）
            PostProcessClone(original, pawn);

            // 复制属性
            CopyStoryAndTraits(original, pawn);
            CopyGenes(original, pawn);
            CopyAppearance(original, pawn);
            CopyStyle(original, pawn);
            CopySkills(original, pawn);
            CopyHediffs(original, pawn);
            CopyNeeds(original, pawn);

            return pawn;
        }

        /// <summary>
        /// 后处理克隆体
        /// </summary>
        private void PostProcessClone(Pawn original, Pawn clone)
        {
            clone.Notify_DuplicatedFrom(original);
            clone.Drawer.renderer.SetAllGraphicsDirty();
            clone.Notify_DisabledWorkTypesChanged();

            // 标记为克隆体，避免特性赋予能力
            if (clone != null)
            {
                ClonePawnIDs.Add(clone.thingIDNumber);
            }

            // 安全清空技能列表：先清理 null 脏数据，Clear 后通知缓存失效
            // （直接 Clear() 不会使 AllAbilitiesForReading 的缓存失效，可能导致残留引用）
            if (clone.abilities != null)
            {
                clone.abilities.abilities.RemoveAll(a => a == null);
                clone.abilities.abilities.Clear();
                clone.abilities.Notify_TemporaryAbilitiesChanged();
            }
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
                if (TraitAvailability.IsInternal(trait.def)) continue;
                if (!ModDetectionUtility.IsBiotechActive || trait.sourceGene == null)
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
            if (!ModDetectionUtility.IsBiotechActive || source.genes == null || destination.genes == null)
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

            if (ModDetectionUtility.IsIdeologyActive)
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
        private void CopyAndEquipWeapon(Pawn original, Pawn clone, HediffComp_CloneDuration link)
        {
            ThingWithComps primary = original.equipment.Primary;
            ThingWithComps newWeapon = (ThingWithComps)ThingMaker.MakeThing(primary.def, primary.Stuff);
            link.Track(newWeapon);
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
                clone.equipment.DestroyEquipment(clone.equipment.Primary);
            }
            clone.equipment.AddEquipment(newWeapon);
        }

        /// <summary>
        /// 复制并穿戴服装
        /// </summary>
        private void CopyAndWearApparel(Pawn original, Pawn clone, HediffComp_CloneDuration link)
        {
            foreach (Apparel apparel in original.apparel.WornApparel)
            {
                Apparel newApparel = (Apparel)ThingMaker.MakeThing(apparel.def, apparel.Stuff);
                link.Track(newApparel);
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
                    LogUtil.Warning("Failed to wear apparel on clone: " + ex);
                }
            }
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_Mirror_Tooltip".Translate();
        }
    }
}

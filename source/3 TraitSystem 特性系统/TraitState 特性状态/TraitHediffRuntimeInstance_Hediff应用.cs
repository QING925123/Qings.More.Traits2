using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 健康状态应用

        /// <summary>
        /// 将状态应用到指定角色
        /// </summary>
        private void ApplyToPawn(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            if (target?.health?.hediffSet == null || config.hediffDef == null ||
                !IsValidTarget(target, config, isForced)) return;

            ApplyValidated(target, config, target.SafeGetFirstHediffOfDef(config.hediffDef));
        }

        // 范围扫描已完成阵营、年龄、距离等判断。只有实际挂载或认领成功才记录目标。
        private bool ApplyValidated(Pawn target, HediffApplicationConfig config, Hediff existing)
        {
            using var sample = PerfMonitor.Measure(PerfModule.HediffApply);
            if (target.health?.hediffSet == null) return false;
            if (existing != null)
            {
                if (config.IsRadiusEffect && existing is HediffWithComps shared)
                {
                    AttachSource(shared, target, config);
                    return true;
                }

                var source = existing.TryGetComp<HediffComp_TraitSource>();
                if (source?.sourcePawn is { Dead: false, Destroyed: false } ||
                    (source == null && IsSelfManagedHediff(config.hediffDef)))
                    return false;

                target.health.RemoveHediff(existing);
            }

            var hediff = HediffMaker.MakeHediff(config.hediffDef, target, GetTargetBodyPart(target, config));
            if (hediff == null) return false;

            if (hediff is HediffWithComps hwc)
            {
                hwc.comps ??= [];

                // 设置持续时间
                if (config.durationTicks > 0)
                {
                    var disappearsComp = hwc.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp != null)
                    {
                        disappearsComp.ticksToDisappear = config.durationTicks;
                    }
                }

                // 范围效果自动消失（离开范围后Hediff自动消失）
                // 当配置了 hediffAutoDisappearTicks > 0 且是范围效果时，确保Hediff有消失组件
                if (config.hediffAutoDisappearTicks > 0 && config.IsRadiusEffect)
                {
                    var disappearsComp = hwc.TryGetComp<HediffComp_Disappears>();
                    if (disappearsComp == null)
                    {
                        // 如果没有现有的消失组件，创建一个新的
                        disappearsComp = new HediffComp_Disappears { parent = hwc };
                        hwc.comps.Add(disappearsComp);
                    }
                    // 设置消失时间（每次应用时重置）
                    disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
                }
                if (!config.IsRadiusEffect)
                    AttachSource(hwc, target, config);
            }

            target.health.AddHediff(hediff);
            if (!target.health.hediffSet.hediffs.Contains(hediff)) return false;
            if (config.IsRadiusEffect && hediff is HediffWithComps added)
                AttachSource(added, target, config);
            // 检查是否配置了只赋予一次
            if (config.applyOnce)
            {
                appliedOnceHediffs.Add(config.hediffDef);
            }

            // 显示自定义消息
            ShowHediffAddedMessage(target, config);
            return true;
        }

        private void AttachSource(HediffWithComps hediff, Pawn target, HediffApplicationConfig config)
        {
            hediff.comps ??= [];
            var source = hediff.TryGetComp<HediffComp_TraitSource>();
            if (source == null)
            {
                source = new HediffComp_TraitSource { parent = hediff };
                hediff.comps.Add(source);
            }
            source.AddSource(pawn, traitDef);

            // 动态组件不会由原版 InitializeComps 恢复。读档重扫时也要给实际施放者补回视觉组件。
            if (target != pawn || config.effectRadius <= 0f) return;
            var visual = hediff.TryGetComp<HediffComp_TraitDraftVisualEffect>();
            if (visual == null)
            {
                var props = new HediffCompProperties_TraitDraftVisualEffect
                {
                    effectRadius = config.effectRadius,
                    affectAllies = config.affectAllies,
                    affectEnemies = config.affectEnemies,
                    affectEveryone = config.affectEveryone,
                    affectAnimals = config.affectAnimals,
                    onlyWhenDrafted = config.onlyWhenDrafted,
                    drawConnectionLines = config.drawConnectionLines
                };
                visual = new HediffComp_TraitDraftVisualEffect { parent = hediff, props = props };
                hediff.comps.Add(visual);
            }
            visual.Activate();
        }

        /// <summary>
        /// 显示健康状态添加消息
        /// </summary>
        private void ShowHediffAddedMessage(Pawn target, HediffApplicationConfig config)
        {
            // 检查是否配置了自定义消息
            if (string.IsNullOrEmpty(config.customHediffAddedMessage)) return;

            // 检查是否启用通知
            if (!Qing_Mod.Settings.ShowTraitNotifications) return;

            // 检查目标是否在当前地图
            if (target.Map == null || target.Map != Find.CurrentMap) return;

            // 检查是否只显示一次
            if (config.showMessageOnce)
            {
                var shownSet = GetShownMessageSet(config.hediffDef);
                if (shownSet.Contains(target)) return; // 已显示过，跳过
                shownSet.Add(target);
            }

            // 显示消息
            Messages.Message(config.customHediffAddedMessage.Translate(target.Named("PAWN")), target, MessageTypeDefOf.NeutralEvent);
        }

        private HashSet<Pawn> candidateBuffer;

        private void ApplyRadiusEffect(HediffApplicationConfig config, bool isSelfManaged = false, bool isForced = false)
        {
            Map map = pawn.Map;
            if (map == null) return;

            using var sample = PerfMonitor.Measure(PerfModule.Radius);
            IReadOnlyList<Pawn> candidates = map.mapPawns.AllPawnsSpawned;
            if (config.onlyOwnedMechanoids)
            {
                // OverseenPawns 包含断开控制但仍保留监督关系的机械体。
                if (ModsConfig.BiotechActive && pawn.mechanitor != null)
                    candidates = pawn.mechanitor.OverseenPawns;
            }
            else if (config.onlyGiveToSlaves)
            {
                candidates = map.mapPawns.SlavesOfColonySpawned;
            }
            PerfMonitor.Add(PerfCounter.RadiusCandidates, candidates.Count);

            float radiusSquared = config.effectRadius * config.effectRadius;
            var affected = GetAffectedPawnsSet(config.hediffDef);
            // 回调可能重入，使用期间把缓冲从实例上摘下。
            var valid = candidateBuffer ?? [];
            candidateBuffer = null;
            try
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    Pawn target = candidates[i];
                    if (target == null || target.Dead || !target.Spawned || target.Map != map) continue;
                    if (!config.affectWholeMap && DistanceSquared(target.Position, pawn.Position) > radiusSquared) continue;
                    PerfMonitor.Add(PerfCounter.RadiusValid);
                    if (!IsValidTarget(target, config, isForced)) continue;

                    // 状态可能被外部移除后由另一施放者重建，此时旧集合仍含目标，须重新认领。
                    var existing = target.SafeGetFirstHediffOfDef(config.hediffDef);
                    if (existing == null || existing.TryGetComp<HediffComp_TraitSource>()?.HasSource(pawn, traitDef) != true)
                    {
                        if (!ApplyValidated(target, config, existing)) continue;
                    }
                    else if (config.hediffAutoDisappearTicks > 0)
                    {
                        RefreshDisappearTime(target, config);
                    }
                    valid.Add(target);
                    affected.Add(target);
                }

                CleanupAffectedPawns(config, isSelfManaged || config.hediffAutoDisappearTicks > 0 ? null : valid);
            }
            finally
            {
                valid.Clear();
                candidateBuffer = valid;
            }
        }

        /// <summary>平方距离比较，避免每次范围判断开平方。</summary>
        private static float DistanceSquared(IntVec3 a, IntVec3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// 刷新目标的Hediff消失时间（用于自动消失模式）
        /// </summary>
        private void RefreshDisappearTime(Pawn target, HediffApplicationConfig config)
        {
            if (target?.health?.hediffSet == null || config.hediffDef == null) return;

            var hediff = target.SafeGetFirstHediffOfDef(config.hediffDef);
            if (hediff == null) return;

            var sourceComp = hediff.TryGetComp<HediffComp_TraitSource>();
            if (sourceComp == null || sourceComp.sourcePawn != pawn) return;

            var disappearsComp = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappearsComp != null)
            {
                disappearsComp.ticksToDisappear = config.hediffAutoDisappearTicks;
            }
        }

        #endregion
    }
}

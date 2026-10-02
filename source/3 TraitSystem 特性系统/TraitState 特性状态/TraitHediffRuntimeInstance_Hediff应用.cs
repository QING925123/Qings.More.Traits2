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
            if (config.hediffDef == null || !IsValidTarget(target, config, isForced)) return;

            if (target?.health?.hediffSet == null) return;

            BodyPartRecord part = GetTargetBodyPart(target, config);

            if (target.SafeHasHediff(config.hediffDef))
            {
                var existing = target.SafeGetFirstHediffOfDef(config.hediffDef);
                var sourceComp = existing?.TryGetComp<HediffComp_TraitSource>();

                if (sourceComp != null)
                {
                    bool isSourceValid = sourceComp.sourcePawn != null
                        && !sourceComp.sourcePawn.Dead
                        && !sourceComp.sourcePawn.Destroyed;

                    if (isSourceValid)
                        return;

                    target.health.RemoveHediff(existing);
                }
                else
                {
                    bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);
                    if (isSelfManaged)
                        return;

                    target.health.RemoveHediff(existing);
                }
            }

            var hediff = HediffMaker.MakeHediff(config.hediffDef, target, part);
            if (hediff == null) return;

            if (hediff is HediffWithComps hwc)
            {
                hwc.comps ??= [];

                var sourceComp = hwc.TryGetComp<HediffComp_TraitSource>();
                if (sourceComp == null)
                {
                    sourceComp = new HediffComp_TraitSource { parent = hwc };
                    hwc.comps.Add(sourceComp);
                }
                sourceComp.sourcePawn = pawn;
                sourceComp.sourceTraitDef = traitDef;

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

                // 如果配置了效果半径或影响盟友/敌人，添加视觉效果组件
                // 注意：视觉效果组件应该添加到特性拥有者身上，而不是目标身上
                if (target == pawn && (config.effectRadius > 0f || config.affectAllies || config.affectEnemies || config.affectEveryone))
                {
                    var visualComp = hwc.TryGetComp<HediffComp_TraitDraftVisualEffect>();
                    if (visualComp == null)
                    {
                        var visualProps = new HediffCompProperties_TraitDraftVisualEffect
                        {
                            effectRadius = config.effectRadius,
                            affectAllies = config.affectAllies,
                            affectEnemies = config.affectEnemies,
                            affectEveryone = config.affectEveryone,
                            affectAnimals = config.affectAnimals,
                            onlyWhenDrafted = config.onlyWhenDrafted,
                            drawConnectionLines = config.drawConnectionLines
                        };
                        visualComp = new HediffComp_TraitDraftVisualEffect { parent = hwc, props = visualProps };
                        hwc.comps.Add(visualComp);
                    }

                    // 初始化地图组件（用于绘制范围圈）
                    if (pawn.Map != null)
                    {
                        TraitDraftVisualDrawer.GetOrCreate(pawn.Map);
                    }
                }
            }

            target.health.AddHediff(hediff);

            // 检查是否配置了只赋予一次
            if (config.applyOnce)
            {
                appliedOnceHediffs.Add(config.hediffDef);
            }

            // 显示自定义消息
            ShowHediffAddedMessage(target, config);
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

        /// <summary>
        /// 应用范围/地图全域效果
        /// </summary>
        private void ApplyRadiusEffect(HediffApplicationConfig config, bool isSelfManaged = false, bool isForced = false)
        {
            // 检查地图是否可用
            if (pawn.Map == null) return;

            float radius = config.affectWholeMap ? 999f : config.effectRadius;

            // ✅ 性能优化：直接遍历AllPawnsSpawned缓存的List，避免ToList()造成的内存分配
            // AllPawnsSpawned返回的是内部缓存列表，遍历过程中即使集合被修改也不会崩溃
            var allPawns = pawn.Map.mapPawns.AllPawnsSpawned;

            // 判断是否使用自动消失模式
            bool useAutoDisappear = config.hediffAutoDisappearTicks > 0;

            foreach (var target in allPawns)
            {
                // 检查目标是否仍然有效（可能在之前的迭代中死亡）
                if (target.Dead || !target.Spawned || target.Map != pawn.Map) continue;

                bool inRange = target.Position.DistanceTo(pawn.Position) <= radius;
                if (inRange && IsValidTarget(target, config, isForced))
                {
                    var set = GetAffectedPawnsSet(config.hediffDef);
                    if (!set.Contains(target))
                    {
                        ApplyToPawn(target, config, isForced);
                        set.Add(target);
                    }
                    else if (useAutoDisappear)
                    {
                        // 在自动消失模式下，如果目标仍在范围内，刷新消失时间
                        RefreshDisappearTime(target, config);
                    }
                }
                else if (IsPawnAffected(target, config.hediffDef) && !isSelfManaged && !useAutoDisappear)
                {
                    // 对于自管理健康状态或自动消失模式，不要移除（由组件自己管理）
                    // 只有在非自动消失模式下才主动移除
                    RemoveHediffFromPawn(target, config.hediffDef);
                    GetAffectedPawnsSet(config.hediffDef).Remove(target);
                }
            }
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

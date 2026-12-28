using RimWorld;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 群体召回技能效果组件属性
    /// </summary>
    public class CompProperties_AbilityMassRecall : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 召回半径（格）
        /// </summary>
        public float recallRadius = 4.5f;

        /// <summary>
        /// 召回后散布在施法者周围的范围（格）
        /// </summary>
        public float spawnRadius = 3f;

        /// <summary>
        /// 是否显示消息
        /// </summary>
        public bool showMessages = true;

        /// <summary>
        /// 是否显示范围
        /// </summary>
        public bool showRadius = true;

        public CompProperties_AbilityMassRecall()
        {
            this.compClass = typeof(CompAbilityEffect_MassRecall);
        }
    }

    /// <summary>
    /// 群体召回技能效果实现
    /// </summary>
    public class CompAbilityEffect_MassRecall : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityMassRecall Props => (CompProperties_AbilityMassRecall)this.props;

        /// <summary>
        /// 绘制范围指示器
        /// </summary>
        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            base.DrawEffectPreview(target);

            if (Props.showRadius && target.Cell.IsValid)
            {
                GenDraw.DrawRadiusRing(target.Cell, Props.recallRadius);
            }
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
                    Messages.Message("QING_MassRecall_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (caster.Map == null)
            {
                if (throwMessages)
                    Messages.Message("QING_MassRecall_NoMap".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (!target.Cell.InBounds(caster.Map))
            {
                if (throwMessages)
                    Messages.Message("QING_MassRecall_InvalidTarget".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }

            if (!GetColonistsInRadius(target.Cell, caster.Map).Any())
            {
                if (throwMessages) Messages.Message("QING_MassRecall_NoTargets".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (!GetAvailableSpawnPositions(caster.Position, caster.Map).Any())
            {
                if (throwMessages) Messages.Message("QING_MassRecall_NoSpace".Translate(), MessageTypeDefOf.RejectInput);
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
            if (caster?.Map == null || !target.Cell.InBounds(caster.Map))
            {
                parent.ResetCooldown();
                return;
            }
            Map map = caster.Map;
            var colonistsToRecall = GetColonistsInRadius(target.Cell, map).ToList();
            var availablePositions = GetAvailableSpawnPositions(caster.Position, map).ToList();

            // 3. 传送所有殖民者
            int recalledCount = 0;
            foreach (Pawn colonist in colonistsToRecall)
            {
                if (availablePositions.Count == 0) break;
                if (colonist.Dead || !colonist.Spawned || colonist.Map != map) continue;

                // 使用联机兼容的确定性随机选择，确保联机同步
                IntVec3 spawnPos;
                do
                {
                    spawnPos = MPSafeRandom.SelectFromList(availablePositions, parent.pawn, "RecallSpawnPos");
                    availablePositions.Remove(spawnPos);
                } while (spawnPos.GetFirstPawn(map) != null && availablePositions.Count > 0);
                if (spawnPos.GetFirstPawn(map) != null) break;

                QingCastCue.MarkAt(colonist, "QING_Fleck_Departure", 1f);
                IntVec3 departure = colonist.Position;
                TeleportPawn(colonist, spawnPos, map);
                if (!colonist.Spawned || colonist.Position != spawnPos) continue;
                recalledCount++;
                AbilityFxLifecycle.ShowResult(parent, colonist, QingFxVisual.Recall, departure);
            }

            if (recalledCount == 0)
            {
                parent.ResetCooldown();
                if (Props.showMessages && caster.IsColonistPlayerControlled)
                    Messages.Message((colonistsToRecall.Count == 0 ? "QING_MassRecall_NoTargets" :
                        "QING_MassRecall_NoSpace").Translate(), caster, MessageTypeDefOf.RejectInput);
                return;
            }
            Patch_Ability_FinishFx.Confirm(parent, caster);

            // 4. 显示成功消息
            if (Props.showMessages && caster.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING_MassRecall_Success".Translate(
                        caster.LabelShort,
                        recalledCount
                    ),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }

            // 5. 添加施法者特效
            if (caster.Spawned)
            {
                // 施法者脚下放一个大一档的落定环：所有被召回的人都是从他身边「掉出来」的。
                // 原来这里是 5 次 ThrowLightningGlow（白闪电乱闪），与法阵审美不符且刺眼。
                SpawnRecallArrive(map, caster.DrawPos, 1.6f);
            }
        }

        /// <summary>
        /// 获取目标区域内的所有殖民者
        /// </summary>
        private IEnumerable<Pawn> GetColonistsInRadius(IntVec3 center, Map map)
        {
            foreach (var p in map.mapPawns.AllPawnsSpawned)
                if (p != parent.pawn && p.Faction == Faction.OfPlayer && !p.Dead && p.Spawned &&
                    p.Position.DistanceTo(center) <= Props.recallRadius) yield return p;
        }

        /// <summary>
        /// 获取施法者周围可用的传送位置
        /// </summary>
        private IEnumerable<IntVec3> GetAvailableSpawnPositions(IntVec3 center, Map map)
        {
            foreach (var cell in GenRadial.RadialCellsAround(center, Props.spawnRadius, false))
                if (cell.InBounds(map) && !cell.Impassable(map) && cell.WalkableBy(map, parent.pawn) &&
                    !cell.Fogged(map) && cell.GetFirstPawn(map) == null) yield return cell;
        }

        /// <summary>
        /// 传送单位到指定位置
        /// </summary>
        private void TeleportPawn(Pawn pawn, IntVec3 targetPos, Map map)
        {
            if (pawn == null || pawn.Map == null)
                return;

            // 如果在同一地图，直接传送
            if (pawn.Map == map)
            {
                pawn.Position = targetPos;
            }
            // 如果在不同地图，需要特殊处理（虽然本技能不支持跨地图）
            else
            {
                pawn.teleporting = true;
                pawn.ExitMap(false, Rot4.Invalid);
                pawn.teleporting = false;
                GenSpawn.Spawn(pawn, targetPos, map);
            }

            // 通知单位已传送
            pawn.Notify_Teleported(false, true);

            // 传送后显示特效：脚下炸开一圈 + 身上挂一段「空间撕扯」残影
            if (pawn.Spawned)
            {
                SpawnRecallArrive(map, pawn.DrawPos, 1.0f);
                SpawnRecallAura(map, pawn);
            }
        }

        /// <summary>
        /// 「传送落定环」Def 的缓存。
        /// 用 GetNamedSilentFail 而不是 GetNamed：万一玩家只拷了 DLL 没拷 Defs，
        /// 这里返回 null 让特效静默跳过，而不是让整个技能在 Apply 里抛异常。
        /// </summary>
        private static FleckDef cachedArriveFleck;

        /// <summary>惰性取 Def（首次用到才查 DefDatabase，之后直接读缓存）。</summary>
        private static FleckDef ArriveFleck
        {
            get
            {
                if (cachedArriveFleck == null)
                {
                    cachedArriveFleck = DefDatabase<FleckDef>.GetNamedSilentFail("QING_Fleck_RecallArrive");
                }
                return cachedArriveFleck;
            }
        }

        /// <summary>
        /// 在指定位置放一个「传送落定环」：贴地炸开 + 快速消散。
        ///
        /// 为什么不用 FleckMaker.ThrowSmoke / ThrowLightningGlow：
        /// 那两个是原版的灰烟与白闪电，跟本技能紫色法阵的配色完全不是一路，
        /// 而且 ThrowLightningGlow 叠 5 次在地图上非常刺眼。
        ///
        /// 为什么只放一个走 growthRate 的 FleckDef：
        /// 环的「炸开」完全由 FleckDef 的 growthRate（每秒尺寸增长量）驱动，
        /// 不需要每帧补粒子，也不会产生 GC（只在施法结束那一瞬间调一次）。
        /// </summary>
        /// <param name="map">所在地图</param>
        /// <param name="pos">世界坐标（直接用 DrawPos）</param>
        /// <param name="scale">缩放倍率（1.0 约等于 2.4 格直径）</param>
        private static void SpawnRecallArrive(Map map, Vector3 pos, float scale)
        {
            FleckDef def = ArriveFleck;
            if (def == null || map == null)
                return;

            map.flecks.CreateFleck(new FleckCreationData
            {
                def = def,
                spawnPosition = pos,
                scale = scale,
                rotation = Rand.Range(0f, 360f),
                rotationRate = 0f,
                // -1 表示「从现在开始计龄」。不写会被当成已经存在很久的粒子，直接跳过淡入。
                ageTicksOverride = -1
            });
        }

        /// <summary>「被召回残影」Def 缓存。</summary>
        private static FleckDef cachedAuraFleck;

        /// <summary>惰性取 Def（首次用到才查 DefDatabase，之后直接读缓存）。</summary>
        private static FleckDef AuraFleck
        {
            get
            {
                if (cachedAuraFleck == null)
                {
                    cachedAuraFleck = DefDatabase<FleckDef>.GetNamedSilentFail("QING_Fleck_RecallAura");
                }
                return cachedAuraFleck;
            }
        }

        /// <summary>
        /// 给刚被召回过来的殖民者挂一段「空间撕扯」残影。
        ///
        /// 原理：FleckAttachLink 把粒子钉在 pawn 身上。
        /// FleckThrown.NextPosition 里只要 link.Target.HasThing 为真，就会
        /// 每帧按 link.LastDrawPos 的位移修正粒子位置，并强制把 y 锁在 MoteOverhead，
        /// 所以人走动时残影会跟着走、始终浮在头顶，不需要在 C# 里逐帧维护。
        ///
        /// detachAfterTicks = 90（1.5 秒）后自动脱钩，避免长寿命粒子永久粘在人身上。
        /// </summary>
        private static void SpawnRecallAura(Map map, Pawn pawn)
        {
            FleckDef def = AuraFleck;
            if (def == null || map == null || pawn == null || !pawn.Spawned)
                return;

            FleckAttachLink link = new FleckAttachLink(pawn);
            link.detachAfterTicks = 90;

            map.flecks.CreateFleck(new FleckCreationData
            {
                def = def,
                spawnPosition = pawn.DrawPos,
                scale = Rand.Range(0.9f, 1.15f),
                rotation = Rand.Range(0f, 360f),
                rotationRate = Rand.Range(-70f, 70f),
                link = link,
                ageTicksOverride = -1
            });
        }

        /// <summary>
        /// 获取技能描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_MassRecall_Tooltip".Translate(
                Props.recallRadius.ToString("F1"),
                Props.spawnRadius.ToString("F0")
            );
        }
    }
}

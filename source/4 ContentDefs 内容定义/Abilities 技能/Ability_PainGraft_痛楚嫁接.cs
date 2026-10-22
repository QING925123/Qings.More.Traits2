using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 痛楚嫁接技能组件属性
    /// </summary>
    public class CompProperties_AbilityPainGraft : CompProperties_AbilityEffect
    {
        public int durationTicks = 600; // 10秒
        public float painMultiplier = 2f; // 痛苦乘数增加到2倍
        public float minSeverityMultiplier = 1.5f; // 最小严重程度乘数
        public Color connectionColor = new(0.95f, 0.55f, 0.65f); // 连接线颜色（浅玫红）
        public float connectionWidth = 0.3f; // 连接线宽度

        public CompProperties_AbilityPainGraft()
        {
            this.compClass = typeof(CompAbilityEffect_PainGraft);
        }
    }

    /// <summary>
    /// 痛楚嫁接技能效果组件
    /// </summary>
    public class CompAbilityEffect_PainGraft : CompAbilityEffect
    {
        public new CompProperties_AbilityPainGraft Props => (CompProperties_AbilityPainGraft)this.props;

        /// <summary>
        /// 检查目标是否有效
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn targetPawn = target.Pawn;
            if (targetPawn == null)
            {
                if (throwMessages)
                {
                    Messages.Message("PainGraft_NoTarget".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查目标是否已经有痛楚嫁接效果（使用安全访问方法）
            if (targetPawn.SafeHasHediff(DefDatabase<HediffDef>.GetNamed("QING_Hediff_PainGraft")))
            {
                if (throwMessages)
                {
                    Messages.Message("PainGraft_TargetAlreadyLinked".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查施法者是否已经有痛楚嫁接效果（使用安全访问方法）
            if (this.parent.pawn.SafeHasHediff(DefDatabase<HediffDef>.GetNamed("QING_Hediff_PainGraft")))
            {
                if (throwMessages)
                {
                    Messages.Message("PainGraft_CasterAlreadyLinked".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查施法者是否有伤口可以转移
            if (!HasTransferableWounds(this.parent.pawn))
            {
                if (throwMessages)
                {
                    Messages.Message("PainGraft_NoWounds".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            return base.Valid(target, throwMessages);
        }

        /// <summary>
        /// 检查是否有可转移的伤口
        /// </summary>
        private bool HasTransferableWounds(Pawn pawn)
        {
            foreach (Hediff hediff in pawn.SafeGetHediffs())
            {
                if (IsTransferableWound(hediff))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 检查伤口是否可转移
        /// </summary>
        private bool IsTransferableWound(Hediff hediff)
        {
            // 排除致命伤害和永久性残疾
            if (hediff is Hediff_MissingPart || hediff is Hediff_AddedPart)
                return false;

            if (hediff.def.lethalSeverity > 0 && hediff.Severity >= hediff.def.lethalSeverity * 0.8f)
                return false;

            // 只转移开放性伤口、骨折和组织损伤
            if (hediff is Hediff_Injury injury)
            {
                // 排除已经包扎的伤口
                if (injury.IsTended())
                    return false;

                return true;
            }

            return false;
        }

        /// <summary>
        /// 应用技能效果
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            Pawn targetPawn = target.Pawn;

            if (caster == null || targetPawn == null)
                return;

            // 创建痛楚嫁接状态效果
            Hediff painGraftHediff = HediffMaker.MakeHediff(
                DefDatabase<HediffDef>.GetNamed("QING_Hediff_PainGraft"),
                caster,
                null
            );

            if (painGraftHediff is Hediff_PainGraft painGraft)
            {
                painGraft.targetPawn = targetPawn;
                painGraft.painMultiplier = this.Props.painMultiplier;
                painGraft.minSeverityMultiplier = this.Props.minSeverityMultiplier;
                painGraft.connectionColor = this.Props.connectionColor;
                painGraft.connectionWidth = this.Props.connectionWidth;
                painGraft.Severity = 1.0f;
                caster.health.AddHediff(painGraft);
            }

            // 显示效果
            //
            // 【★ 绝对不能省掉的 try/catch ★】
            // 这段是纯视觉代码，但一旦抛异常，异常会沿
            // Verb_WarmupComplete → Verse.Verb.TryCastNextBurstShot 冒出去，
            // 而 TryCastNextBurstShot 里 "burstShotsLeft--" 与 "state = VerbState.Idle"
            // 都在 TryCastShot() 之后，异常会让它们全部被跳过：
            //   → verb 永久卡在 VerbState.Bursting
            //   → Verse.Verb.VerbTick 之后每 tick 都重新调用 TryCastNextBurstShot
            //   → 每 tick 重跑一次 Apply 前半段：疯狂刷「痛楚嫁接开始/建立」浮动字、
            //     每 tick 叠一条 Hediff、每 tick 在失败点再抛一次 NRE
            // 这正是玩家反馈的 "一直疯狂冒红字 + NullReferenceException" 的成因。
            // 结论：视觉失败只许记日志，不许影响技能本体。
            try
            {
                MoteMaker.ThrowText(caster.DrawPos, caster.Map, "PainGraft_Started".Translate(), ColorLibrary.RedReadable, 3.5f);
                MoteMaker.ThrowText(targetPawn.DrawPos, targetPawn.Map, "PainGraft_ConnectionEstablished".Translate(), ColorLibrary.RedReadable, 3.5f);

                // 创建灵能特效 - 使用原版红色特效
                if (caster.Map != null)
                {
                    // 使用原版灵能特效（Core 资源，任何 DLC 组合下都存在）
                    if (FleckDefOf.PsycastAreaEffect != null)
                    {
                        FleckMaker.Static(caster.DrawPos, caster.Map, FleckDefOf.PsycastAreaEffect, 1.0f);
                        if (targetPawn.Map == caster.Map)
                        {
                            FleckMaker.Static(targetPawn.DrawPos, caster.Map, FleckDefOf.PsycastAreaEffect, 1.0f);
                        }
                    }

                    // 红色闪电效果（Core 资源）
                    if (FleckDefOf.LightningGlow != null)
                    {
                        FleckMaker.ThrowLightningGlow(caster.DrawPos, caster.Map, 1.0f);
                        if (targetPawn.Map == caster.Map)
                        {
                            FleckMaker.ThrowLightningGlow(targetPawn.DrawPos, caster.Map, 1.0f);
                        }
                    }

                    // 添加腐化特效表示连接建立
                    // 注意：原版 FleckShamblerDecay 属于【异象 DLC】，未加载异象时该静态字段为 null，
                    // 直接丢给 FleckMaker.ThrowMetaIcon 会在 Verse.FleckManager.CreateFleck
                    // 第一行 "fleckData.def.fleckSystemClass" 上抛空引用。
                    // 这里统一走 ResolveDarkFleck()，无 DLC 时自动降级到自建 Fleck。
                    FleckDef darkFleck = ResolveDarkFleck();
                    if (darkFleck != null)
                    {
                        FleckMaker.ThrowMetaIcon(caster.Position, caster.Map, darkFleck);
                        if (targetPawn.Map == caster.Map)
                        {
                            FleckMaker.ThrowMetaIcon(targetPawn.Position, caster.Map, darkFleck);
                        }
                    }

                    // 创建连接线特效（内部会检查皇权 Def 是否存在）
                    CreateConnectionMote(caster, targetPawn);
                }
            }
            catch (Exception ex)
            {
                // 只记一次日志，绝不再向上抛：特效崩了技能照常生效
                LogUtil.Error($"痛楚嫁接特效播放失败（已忽略，不影响技能效果）: {ex}");
            }
        }

        /// <summary>
        /// 解析「腐化」类特效 Def，确保永不返回不存在的 Def。
        ///
        /// 取值顺序：
        /// 1. 异象已加载且 FleckShamblerDecay 绑定成功 → 用原版腐化 Fleck（视觉最贴合原意）
        /// 2. 否则 → 用本项目自建的 QING_Fleck_PainRing（不依赖任何 DLC，任何组合下都可用）
        /// 3. 都取不到 → 返回 null，调用方跳过。
        ///
        /// 为什么必须这样写：<see cref="FleckDefOf"/> 的字段由 DefOfHelper 在启动时按 Def 数据绑定，
        /// DLC 未加载时字段保持 null；而它的值不会在运行时更新成别的东西，所以这里做一次显式判定即可。
        /// </summary>
        private static FleckDef ResolveDarkFleck()
        {
            if (ModsConfig.AnomalyActive && FleckDefOf.FleckShamblerDecay != null)
            {
                return FleckDefOf.FleckShamblerDecay;
            }

            return DefDatabase<FleckDef>.GetNamedSilentFail("QING_Fleck_PainRing");
        }

        /// <summary>
        /// 创建连接线特效
        /// </summary>
        private void CreateConnectionMote(Pawn caster, Pawn target)
        {
            try
            {
                // 【DLC 守卫】Mote_PsychicLinkLine 是【皇权 DLC】专属 Def
                // （Data\Royalty\Defs\Effects\Mote_Visual.xml:44）。
                // 未加载皇权时 ThingDefOf.Mote_PsychicLinkLine 为 null，
                // 而 MoteMaker.MakeInteractionOverlay 内部直接 ThingMaker.MakeThing(moteDef)，
                // 传 null 必抛空引用。这里前置拦截，没皇权就静静不画线。
                if (ThingDefOf.Mote_PsychicLinkLine == null)
                {
                    return;
                }

                // 使用原版的灵能连接线特效
                Mote mote = MoteMaker.MakeInteractionOverlay(
                    ThingDefOf.Mote_PsychicLinkLine,
                    caster,
                    target
                );

                if (mote != null)
                {
                    // 设置连接线颜色
                    if (mote is MoteAttached moteAttached)
                    {
                        // 可以在这里自定义颜色，但原版MoteAttached可能不支持直接修改颜色
                        // 或者使用自定义的Mote类
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"创建痛楚嫁接连接线失败: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// 痛楚嫁接状态效果（简化版，移除绘制代码）
    /// </summary>
    public class Hediff_PainGraft : HediffWithComps
    {
        public Pawn targetPawn;
        public float painMultiplier = 2.5f; // 增加到2.5倍
        public float minSeverityMultiplier = 1.5f; // 最小严重程度乘数
        public Color connectionColor = new(0.95f, 0.55f, 0.65f); // 浅玫红
        public float connectionWidth = 0.3f;

        private int tickCounter = 0;
        private const int TRANSFER_INTERVAL = 60; // 每60ticks转移一次伤口
        private Mote attachedMote; // 存储连接线特效

        /// <summary>
        /// 保存和加载数据
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            
            // 保存前检查引用的有效性
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 只保存仍然有效的 Pawn 引用
                if (this.targetPawn == null || this.targetPawn.Destroyed || this.targetPawn.Dead || this.targetPawn.Map == null)
                {
                    // 如果引用无效，不保存
                    this.targetPawn = null;
                }
            }
            
            Scribe_References.Look(ref this.targetPawn, "targetPawn");
            Scribe_Values.Look(ref this.painMultiplier, "painMultiplier", 2.5f);
            Scribe_Values.Look(ref this.minSeverityMultiplier, "minSeverityMultiplier", 1.5f);
            Scribe_Values.Look(ref this.connectionColor, "connectionColor", new Color(0.95f, 0.55f, 0.65f));
            Scribe_Values.Look(ref this.connectionWidth, "connectionWidth", 0.3f);
            Scribe_Values.Look(ref this.tickCounter, "tickCounter", 0);
        }

        /// <summary>
        /// 每tick更新（性能优化：降低高频操作频率）
        ///
        /// 优化策略：
        /// - 目标有效性检查：每tick执行（安全关键）
        /// - 连接线维护：每10tick一次（从60次/秒降到6次/秒）
        /// - 伤口转移：保持原有TRANSFER_INTERVAL（已有间隔）
        /// - 灵能特效：保持30tick间隔（已有间隔）
        /// </summary>
        public override void Tick()
        {
            base.Tick();

            if (this.targetPawn == null || this.targetPawn.Dead || !this.targetPawn.Spawned)
            {
                CleanupMote();
                this.pawn.health.RemoveHediff(this);
                return;
            }

            if (this.pawn.Dead || !this.pawn.Spawned)
            {
                CleanupMote();
                return;
            }

            this.tickCounter++;

            // 定期转移伤口（保持原有间隔）
            if (this.tickCounter >= TRANSFER_INTERVAL)
            {
                this.tickCounter = 0;
                TransferWounds();
            }

            // ✅ 性能优化：连接线维护改为每10tick一次（原为每tick）
            if (Find.TickManager.TicksGame % 10 == 0)
            {
                MaintainConnectionMote();
            }

            // 显示灵能特效（每30ticks一次，保持不变）
            // 整段包 try/catch：Hediff.Tick 里的任何异常都会打断这条 hediff 的 tick 并被原版记红字，
            // 纯视觉代码没有资格拖累嫁接本体。
            if (Find.TickManager.TicksGame % 30 == 0 && this.pawn.Map != null)
            {
                try
                {
                    // 两个 pawn 必须在同一张地图上才能连线/取中点，跨图时直接跳过
                    bool sameMap = this.targetPawn.Map == this.pawn.Map;

                    // 使用原版灵能特效（Core 资源，任何 DLC 组合下都在）
                    if (FleckDefOf.PsycastAreaEffect != null)
                    {
                        FleckMaker.Static(this.pawn.DrawPos, this.pawn.Map, FleckDefOf.PsycastAreaEffect, 0.3f);
                        if (sameMap)
                        {
                            FleckMaker.Static(this.targetPawn.DrawPos, this.pawn.Map, FleckDefOf.PsycastAreaEffect, 0.3f);
                        }
                    }

                    // 添加微型火花效果表示能量流动（Core 资源）
                    if (sameMap && FleckDefOf.MicroSparks != null)
                    {
                        Vector3 midPoint = (this.pawn.DrawPos + this.targetPawn.DrawPos) * 0.5f;
                        FleckMaker.ThrowMicroSparks(midPoint, this.pawn.Map);
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"痛楚嫁接持续特效播放失败（已跳过）: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 维护连接线特效
        /// </summary>
        private void MaintainConnectionMote()
        {
            if (this.pawn == null || this.targetPawn == null ||
                this.pawn.Map == null || this.targetPawn.Map == null)
            {
                CleanupMote();
                return;
            }

            // 【DLC 守卫】Mote_PsychicLinkLine 是【皇权 DLC】专属 Def。
            // 未加载皇权时这个静态字段为 null，而 MoteMaker.MakeInteractionOverlay
            // 内部直接 ThingMaker.MakeThing(moteDef) → 空引用。
            // 本方法每 10 tick 被 Tick() 调用一次，漏检查就会变成稳定刷屏，
            // 所以这里必须早退（没皇权就不画线，嫁接效果照常）。
            if (ThingDefOf.Mote_PsychicLinkLine == null)
            {
                CleanupMote();
                return;
            }

            try
            {
                if (this.attachedMote == null)
                {
                    // 创建新的连接线特效
                    this.attachedMote = MoteMaker.MakeInteractionOverlay(
                        ThingDefOf.Mote_PsychicLinkLine,
                        this.pawn,
                        this.targetPawn
                    );
                }
                else
                {
                    // 维持现有特效
                    this.attachedMote.Maintain();
                }
            }
            catch (Exception ex)
            {
                // 特效维护失败 → 清理并静默降级，绝不让异常冒进 Hediff.Tick
                LogUtil.Warning($"痛楚嫁接连接线维护失败（已跳过）: {ex.Message}");
                CleanupMote();
            }
        }

        /// <summary>
        /// 清理连接线特效
        /// </summary>
        private void CleanupMote()
        {
            if (this.attachedMote != null && !this.attachedMote.Destroyed)
            {
                this.attachedMote.Destroy();
            }
            this.attachedMote = null;
        }

        /// <summary>
        /// 转移伤口
        /// </summary>
        private void TransferWounds()
        {
            // 收集可转移的伤口（使用安全访问方法）
            List<Hediff> woundsToTransfer = [];
            foreach (Hediff hediff in this.pawn.SafeGetHediffs())
            {
                if (IsTransferableWound(hediff))
                {
                    woundsToTransfer.Add(hediff);
                }
            }

            if (woundsToTransfer.Count == 0)
                return;

            // 优先转移最严重的伤口
            Hediff woundToTransfer = woundsToTransfer.OrderByDescending(w => w.Severity).First();
            TransferSingleWound(woundToTransfer);
        }

        /// <summary>
        /// 转移单个伤口（增强版：创建更严重的伤口）
        /// </summary>
        private void TransferSingleWound(Hediff wound)
        {
            try
            {
                // 处理断肢转移
                if (wound is Hediff_MissingPart missingPart)
                {
                    TransferMissingPart(missingPart);
                    return;
                }

                // 检查目标是否有对应的身体部位
                BodyPartRecord targetPart = wound.Part;
                if (targetPart != null)
                {
                    // 检查目标是否拥有这个身体部位（使用安全访问方法）
                    if (!this.targetPawn.SafeGetNotMissingParts().Contains(targetPart))
                    {
                        // 目标没有这个身体部位，无法转移伤口
                        LogUtil.Warning($"痛楚嫁接：目标没有对应的身体部位 {targetPart.def?.defName ?? "未知"}，跳过伤口转移");
                        return;
                    }
                }

                // 创建目标身上的伤口
                Hediff newWound = HediffMaker.MakeHediff(wound.def, this.targetPawn, wound.Part);

                // 计算伤口严重程度
                float baseSeverity = wound.Severity;

                // 使用联机兼容的确定性随机数，确保联机同步
                float randomFactor = MPSafeRandom.Value(this.pawn, "WoundSeverity");
                float severityMultiplier;

                if (randomFactor < 0.5f) // 50%概率：创建更大的伤口
                {
                    // 伤口严重程度在1倍到2.0倍之间随机
                    // 使用联机兼容的确定性随机数，确保联机同步
                    severityMultiplier = MPSafeRandom.Range(1f, 2.0f, this.pawn, "WoundSevere");
                }
                else // 50%概率：创建同等伤口
                {
                    // 使用联机兼容的确定性随机数，确保联机同步
                    severityMultiplier = MPSafeRandom.Range(0.7f, 1.2f, this.pawn, "WoundMild");
                }

                // 应用最小严重程度乘数，确保伤口足够大
                severityMultiplier = Mathf.Max(severityMultiplier, this.minSeverityMultiplier);

                // 计算最终严重程度
                float severity = baseSeverity * severityMultiplier;

                // 限制严重程度，防止致命
                float maxSeverity = newWound.def.maxSeverity;
                if (maxSeverity > 0)
                {
                    // 保留一定余量，防止立即致命
                    severity = Mathf.Min(severity, maxSeverity * 0.85f);
                }

                // 确保伤口有足够的存在感（至少0.3）
                severity = Mathf.Max(severity, 0.3f);

                newWound.Severity = severity;

                // 复制其他属性
                if (wound is Hediff_Injury sourceInjury && newWound is Hediff_Injury targetInjury)
                {
                    // 使用IsTended()方法检查是否已经治疗
                    if (sourceInjury.IsTended())
                    {
                        // 获取治疗质量
                        float tendQuality = sourceInjury.TryGetComp<HediffComp_TendDuration>()?.tendQuality ?? 0f;
                        if (targetInjury.TryGetComp<HediffComp_TendDuration>() is HediffComp_TendDuration tendComp)
                        {
                            tendComp.tendQuality = tendQuality;
                        }
                    }
                    targetInjury.ageTicks = sourceInjury.ageTicks;
                }

                // 添加到目标
                this.targetPawn.health.AddHediff(newWound);

                // 从施法者移除伤口
                this.pawn.health.RemoveHediff(wound);

                // 显示转移效果
                if (this.pawn.Map != null)
                {
                    MoteMaker.ThrowText(this.pawn.DrawPos, this.pawn.Map,
                        "PainGraft_WoundTransferredMinus".Translate(),
                        ColorLibrary.Green, 2.0f);

                    // 添加治愈十字特效
                    FleckMaker.ThrowMetaIcon(this.pawn.Position, this.pawn.Map, FleckDefOf.HealingCross);
                }
                if (this.targetPawn.Map != null)
                {
                    // 根据伤口严重程度显示不同的文本
                    string severityText = severity >= baseSeverity * 2f ?
                        "PainGraft_WoundAmplified".Translate() :
                        "PainGraft_WoundTransferredPlus".Translate();

                    MoteMaker.ThrowText(this.targetPawn.DrawPos, this.targetPawn.Map,
                        severityText,
                        ColorLibrary.Red, 2.0f);

                    // 根据伤口严重程度显示不同的特效
                    float effectScale = Mathf.Lerp(0.5f, 1.5f, severity);
                    if (FleckDefOf.ShotHit_Dirt != null)
                    {
                        FleckMaker.Static(this.targetPawn.DrawPos, this.targetPawn.Map,
                            FleckDefOf.ShotHit_Dirt, effectScale);
                    }
                }

                // 在连接线中间显示伤口转移特效
                if (this.pawn.Map != null)
                {
                    Vector3 midPoint = (this.pawn.DrawPos + this.targetPawn.DrawPos) * 0.5f;

                    // 使用爆炸闪光表示伤口转移
                    if (FleckDefOf.ExplosionFlash != null)
                    {
                        FleckMaker.Static(midPoint, this.pawn.Map, FleckDefOf.ExplosionFlash, 0.5f);
                    }

                    // 添加尘土效果
                    FleckMaker.ThrowDustPuff(midPoint, this.pawn.Map, 1.2f);
                }


            }
            catch (Exception ex)
            {
                LogUtil.Error($"痛楚嫁接转移伤口时出错: {ex.Message}");
            }
        }

        /// <summary>
        /// 转移断肢
        /// </summary>
        private void TransferMissingPart(Hediff_MissingPart missingPart)
        {
            // 获取要转移的身体部位
            BodyPartRecord partToTransfer = missingPart.Part;

            if (partToTransfer == null)
                return;

            // 检查目标身上该部位是否存在（使用安全访问方法）
            if (this.targetPawn.SafeGetNotMissingParts().Contains(partToTransfer))
            {
                // 目标身上该部位存在，可以转移断肢
                // 使用伤害来移除目标身上的部位
                if (partToTransfer.def != null)
                {
                    // 创建伤害信息来移除部位
                    DamageDef damageDef = DamageDefOf.Cut;
                    float damageAmount = partToTransfer.def.GetMaxHealth(this.targetPawn) * 2f; // 确保完全移除

                    // 使用伤害来移除部位
                    this.targetPawn.TakeDamage(new DamageInfo(damageDef, damageAmount, 999f, -1, null, partToTransfer));

                    // 从施法者身上移除断肢（实际上断肢会自动消失，因为部位已经恢复）
                    this.pawn.health.RestorePart(partToTransfer);

                    // 显示转移效果
                    if (this.pawn.Map != null)
                    {
                        MoteMaker.ThrowText(this.pawn.DrawPos, this.pawn.Map,
                            "PainGraft_LimbRestored".Translate(),
                            ColorLibrary.Green, 2.0f);

                        // 添加治愈十字特效
                        FleckMaker.ThrowMetaIcon(this.pawn.Position, this.pawn.Map, FleckDefOf.HealingCross);
                    }
                    if (this.targetPawn.Map != null)
                    {
                        MoteMaker.ThrowText(this.targetPawn.DrawPos, this.targetPawn.Map,
                            "PainGraft_LimbLost".Translate(),
                            ColorLibrary.Red, 2.0f);

                        // 添加血迹特效（使用ShotHit_Dirt代替不存在的BloodSplash）
                        if (FleckDefOf.ShotHit_Dirt != null)
                        {
                            FleckMaker.Static(this.targetPawn.DrawPos, this.targetPawn.Map,
                                FleckDefOf.ShotHit_Dirt, 1.0f);
                        }
                    }

                    // 在连接线中间显示转移特效
                    if (this.pawn.Map != null)
                    {
                        Vector3 midPoint = (this.pawn.DrawPos + this.targetPawn.DrawPos) * 0.5f;

                        // 使用爆炸闪光表示转移
                        if (FleckDefOf.ExplosionFlash != null)
                        {
                            FleckMaker.Static(midPoint, this.pawn.Map, FleckDefOf.ExplosionFlash, 0.5f);
                        }

                        // 添加尘土效果
                        FleckMaker.ThrowDustPuff(midPoint, this.pawn.Map, 1.2f);
                    }
                }
            }
            else
            {
                // 目标身上该部位已经缺失，无法转移
                // 直接从施法者身上移除断肢（恢复部位）
                this.pawn.health.RestorePart(partToTransfer);

                // 显示效果
                if (this.pawn.Map != null)
                {
                    MoteMaker.ThrowText(this.pawn.DrawPos, this.pawn.Map,
                        "PainGraft_LimbRestored".Translate(),
                        ColorLibrary.Green, 2.0f);

                    // 添加治愈十字特效
                    FleckMaker.ThrowMetaIcon(this.pawn.Position, this.pawn.Map, FleckDefOf.HealingCross);
                }
            }
        }

        /// <summary>
        /// 检查伤口是否可转移（增强版：可以转移新鲜的断肢）
        /// </summary>
        private bool IsTransferableWound(Hediff hediff)
        {
            // 排除永久性残疾
            if (hediff is Hediff_AddedPart)
                return false;

            // 可以转移新鲜的断肢（Hediff_MissingPart）
            if (hediff is Hediff_MissingPart missingPart)
            {
                // 检查是否是新鲜的断肢（年龄小于1天）
                if (missingPart.ageTicks < 60000) // 1天 = 60000 ticks
                {
                    return true;
                }
                return false;
            }

            if (hediff.def.lethalSeverity > 0 && hediff.Severity >= hediff.def.lethalSeverity * 0.8f)
                return false;

            // 转移开放性伤口、骨折和组织损伤
            if (hediff is Hediff_Injury injury)
            {
                // 排除已经包扎的伤口
                if (injury.IsTended())
                    return false;

                return true;
            }

            return false;
        }

        /// <summary>
        /// 效果结束时
        /// </summary>
        public override void PostRemoved()
        {
            base.PostRemoved();

            // 清理连接线特效
            CleanupMote();

            // 为施法者添加苦痛剥离状态（增益效果）
            if (this.pawn != null && this.pawn.health != null)
            {
                Hediff painStripped = HediffMaker.MakeHediff(
                    DefDatabase<HediffDef>.GetNamed("QING_Hediff_PainStripped"),
                    this.pawn,
                    null
                );
                this.pawn.health.AddHediff(painStripped);
            }

            // 为目标添加苦痛侵蚀状态（减益效果）
            if (this.targetPawn != null && this.targetPawn.health != null)
            {
                Hediff painErosion = HediffMaker.MakeHediff(
                    DefDatabase<HediffDef>.GetNamed("QING_Hediff_PainErosion"),
                    this.targetPawn,
                    null
                );
                this.targetPawn.health.AddHediff(painErosion);
            }

            // 显示结束效果
            if (this.pawn.Spawned && this.pawn.Map != null)
            {
                MoteMaker.ThrowText(this.pawn.DrawPos, this.pawn.Map,
                    "PainGraft_Ended".Translate(),
                    ColorLibrary.Green, 3.5f);

                // 添加绿色治愈特效
                FleckMaker.ThrowMetaIcon(this.pawn.Position, this.pawn.Map, FleckDefOf.HealingCross);
            }

            if (this.targetPawn != null && this.targetPawn.Spawned && this.targetPawn.Map != null)
            {
                MoteMaker.ThrowText(this.targetPawn.DrawPos, this.targetPawn.Map,
                    "PainGraft_ConnectionBroken".Translate(),
                    ColorLibrary.Red, 3.5f);

                // 添加红色伤害特效
                if (FleckDefOf.ExplosionFlash != null)
                {
                    FleckMaker.Static(this.targetPawn.DrawPos, this.targetPawn.Map,
                        FleckDefOf.ExplosionFlash, 0.5f);
                }
            }
        }
    }
}
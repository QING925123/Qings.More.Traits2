using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 神经接口插槽腰带 - 自定义装备类
    /// 参考 Vanya Shield 的实现方式，使用 GetWornGizmos() 显示 UI 控件
    /// 
    /// 行为模式：
    /// 1. 未研究【神经接口精准适配(QING_TraitTech_T5_EnhancedSlot)】时（原始模式）：
    ///    脱下腰带/手动移除映射 → 只要佩戴者身上有相同特性就直接删除（粗犷设计，可能误伤天生特性）
    /// 2. 已研究后（增强模式）：
    ///    通过 traitWasAddedByThisSlot 标记精确跟踪"特性是不是这条腰带亲自赋予的"
    ///    只删除自己加过的，不碰小人天生自带或其他来源的同名特性
    /// </summary>
    [StaticConstructorOnStartup]
    public class Apparel_NeuralInterfaceSlot : Apparel
    {
        // =====================================================
        // 增强科技：神经接口精准适配（QING_TraitTech_T5_EnhancedSlot）
        // 通过静态字段缓存，避免每次都去 DefDatabase 查找
        // =====================================================
        private static readonly ResearchProjectDef _enhancedSlotTech
            = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("QING_TraitTech_T5_EnhancedSlot");

        // =====================================================
        // 单向缓存锁（针对"研究只会完成一次，完成后永远不反悔"这个事实优化）
        // null = 还没初始化/没研究完，需要实时查询
        // 0    = 暂时没研究完（只是瞬时快照，下一帧会重新查，避免缓存了玩家正在研究的进度）
        // 1    = 研究已完成！永久缓存，之后所有调用直接 return true，0 GC、0 查字典
        // =====================================================
        private static int? _cachedEnhancedTechState = null;

        /// <summary>
        /// 当前存档是否已研究"增强模式腰带科技"
        /// true  = 增强模式：只删自己加过的特性
        /// false = 原始模式：身上有就删（粗犷设计）
        /// 
        /// 性能说明：
        /// - 研究完成前：每次读 ResearchProjectDef.IsFinished（只是查一下内部bool，开销极低）
        /// - 一旦研究完成 → _cachedEnhancedTechState 永久锁定为 1，之后所有调用都是一次 nullable 比较+直接返回，零额外开销
        /// </summary>
        private static bool IsEnhancedTechUnlocked
        {
            get
            {
                // -------- 缓存命中（研究已完成）：永久短路 --------
                if (_cachedEnhancedTechState.HasValue && _cachedEnhancedTechState.Value == 1)
                {
                    return true;
                }

                // -------- 防御性：主菜单/加载中 Current.Game 还没好，直接跳过不缓存 --------
                if (Current.Game == null)
                {
                    return false;
                }

                // -------- Def都找不到的情况（比如旧存档无该科技）：锁死 0 永不回查 --------
                if (_enhancedSlotTech == null)
                {
                    _cachedEnhancedTechState = 0;
                    return false;
                }

                // -------- 真正去查询一次状态 --------
                bool finished = _enhancedSlotTech.IsFinished;
                if (finished)
                {
                    // ⭐ 研究一旦完成，单向锁定为 1 — 之后再也不会进这段代码了
                    _cachedEnhancedTechState = 1;
                }
                else
                {
                    // 没研究完 → 不缓存（留 null）
                    // 因为玩家可能正在研究这个科技，下一帧查可能就变成 true 了
                    _cachedEnhancedTechState = null;
                }

                return finished;
            }
        }

        // 存储复刻的特性数据 (持久化)
        public TraitDef traitDef;
        public int traitDegree;

        // 存储技能加成数据，用于应用时恢复
        public Dictionary<SkillDef, int> storedSkillGains;

        // 存储强制热情数据，用于应用时恢复
        public List<SkillDef> storedForcedPassions;

        // 冷却时间管理 - 从移除特性时开始计时
        public long lastUsedTick;

        // 工作列表 (用于序列化)
        private List<SkillDef> workingKeys = [];
        private List<int> workingValues = [];

        // 冷却时间 (天) - 通过 XML 配置冷却时间字段
        public float cooldownDays = 15f;

        // 是否处于冷却中
        public bool IsOnCooldown => this.hasBeenUsed && !this.IsCooldownReady;

        // 是否曾经使用过（用于判断是否应该应用冷却逻辑）
        private bool hasBeenUsed = false;

        // =====================================================
        // 特性来源标记（增强科技的核心字段）
        // true  = 这条腰带"亲自"给当前佩戴者加上了这个特性 → 脱下时应该删除
        // false = 这个特性是佩戴者本来就有的（或其他来源加的） → 增强模式下脱下不删
        // 
        // 注：每次换新佩戴者时 ApplyTraitToWearer 会重新计算这个值
        // =====================================================
        private bool traitWasAddedByThisSlot = false;

        // 图标缓存 - 使用游戏内置图标
        private static readonly Texture2D CopyIcon = TexCommand.Attack;
        private static readonly Texture2D RemoveIcon = TexCommand.ForbidOn;

        /// <summary>
        /// 是否为空置状态
        /// </summary>
        public bool IsEmpty => this.traitDef == null;

        /// <summary>
        /// 冷却是否已结束
        /// </summary>
        public bool IsCooldownReady => !this.hasBeenUsed || Find.TickManager.TicksGame - this.lastUsedTick >= this.cooldownDays * 60000L;

        /// <summary>
        /// 获取当前佩戴者
        /// </summary>
        public new Pawn Wearer => base.Wearer;

        /// <summary>
        /// 动态Label生成
        /// 格式："基础Label (动态标签)"
        /// 增强科技研究后 → 额外显示「增强型」字样
        /// </summary>
        public override string Label
        {
            get
            {
                string baseLabel = base.Label;

                if (this.IsEmpty)
                {
                    if (IsEnhancedTechUnlocked)
                    {
                        return $"{baseLabel} {"QING_Slot_EnhancedMode".Translate()} ({"QING_Status_Empty".Translate()})";
                    }
                    return $"{baseLabel} ({ "QING_Status_Empty".Translate() })";
                }

                TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
                string rawLabel = data?.LabelCap ?? this.traitDef.LabelCap;
                string cleanLabel = rawLabel.StripTags();

                // 尝试获取自定义颜色
                string key = $"{this.traitDef.defName}_{this.traitDegree}";
                if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    cleanLabel = cleanLabel.Colorize(customColor);
                }

                if (IsEnhancedTechUnlocked)
                {
                    return $"{baseLabel} {"QING_Slot_EnhancedMode".Translate()} ({cleanLabel})";
                }

                return $"{baseLabel} ({cleanLabel})";
            }
        }

        /// <summary>
        /// 序列化/反序列化
        /// 新增 traitWasAddedByThisSlot 字段保存来源标记
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref this.traitDef, "traitDef");
            Scribe_Values.Look(ref this.traitDegree, "traitDegree", 0);
            Scribe_Values.Look(ref this.lastUsedTick, "lastUsedTick", 0L);
            Scribe_Values.Look(ref this.hasBeenUsed, "hasBeenUsed", false);
            Scribe_Values.Look(ref this.cooldownDays, "cooldownDays", 15f);
            // 新增：特性是否由本条腰带赋予的来源标记（增强科技用）
            Scribe_Values.Look(ref this.traitWasAddedByThisSlot, "traitWasAddedByThisSlot", false);

            // 序列化技能加成数据
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.storedSkillGains ??= [];
            }
            Scribe_Collections.Look(ref this.storedSkillGains, "storedSkillGains", LookMode.Def, LookMode.Value, ref this.workingKeys, ref this.workingValues);

            // 序列化强制热情数据
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                this.storedForcedPassions ??= [];
            }
            Scribe_Collections.Look(ref this.storedForcedPassions, "storedForcedPassions", LookMode.Def);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                this.storedSkillGains ??= [];
                this.storedForcedPassions ??= [];
            }
        }

        /// <summary>
        /// 禁止生成品质（对标原版神器机制，类似精神冲击枪）
        /// 通过移除CompQuality组件实现无品质
        /// </summary>
        public override void PostMake()
        {
            base.PostMake();
            var compQuality = this.TryGetComp<CompQuality>();
            if (compQuality != null)
            {
                this.AllComps.Remove(compQuality);
            }
        }

        /// <summary>
        /// 扩展检视面板信息
        /// 增强模式：显示"增强模式激活"提示
        /// </summary>
        public override string GetInspectString()
        {
            System.Text.StringBuilder sb = new();

            string baseString = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseString))
            {
                sb.Append(baseString);
            }

            // 增强科技研究完成 → 显示"增强模式激活"
            if (IsEnhancedTechUnlocked)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append("QING_Slot_EnhancedModeActivated".Translate().Colorize(new Color(0.53f, 1f, 0.53f)));
            }

            if (this.IsEmpty)
            {
                if (!string.IsNullOrEmpty(baseString) || IsEnhancedTechUnlocked)
                {
                    sb.AppendLine();
                }
                sb.Append("QING_Status_Empty".Translate());
            }
            else
            {
                TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
                if (data != null)
                {
                    if (!string.IsNullOrEmpty(baseString) || IsEnhancedTechUnlocked)
                    {
                        sb.AppendLine();
                    }
                    sb.Append("QING_Inspector_CopiedTraitLabel".Translate());
                    sb.Append(": ");

                    string cleanName = data.LabelCap.StripTags();
                    string key = $"{this.traitDef.defName}_{this.traitDegree}";

                    Color displayColor = new(0.53f, 1f, 0.53f); // 默认淡绿色
                    if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                    {
                        displayColor = customColor;
                    }

                    sb.Append(cleanName.Colorize(displayColor));
                }
            }

            // 冷却中显示剩余时间
            if (this.IsOnCooldown)
            {
                long ticksRemaining = (long)(this.cooldownDays * 60000L) - (Find.TickManager.TicksGame - this.lastUsedTick);

                if (!string.IsNullOrEmpty(sb.ToString()))
                {
                    sb.AppendLine();
                }
                sb.Append("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(ticksRemaining)));
            }

            return sb.ToString().TrimEndNewlines();
        }

        /// <summary>
        /// 获取穿戴时显示的 Gizmos (参考 Vanya Shield 的实现)
        /// </summary>
        public override IEnumerable<Gizmo> GetWornGizmos()
        {
            // 只有佩戴者是玩家殖民者时才显示按钮
            if (this.Wearer?.Faction != Faction.OfPlayer)
            {
                foreach (var gizmo in base.GetWornGizmos())
                {
                    yield return gizmo;
                }
                yield break;
            }

            // 空置状态：显示复制特性按钮
            if (this.IsEmpty)
            {
                Command_Action copyTraitCmd = new()
                {
                    defaultLabel = "QING_Action_CopyTrait".Translate(),
                    defaultDesc = "QING_Action_CopyTrait_Desc".Translate(),
                    icon = CopyIcon,
                    action = () => this.TryStartCopyTrait(this.Wearer)
                };

                // 只有在冷却中才禁用按钮
                if (this.IsOnCooldown)
                {
                    long ticksRemaining = (long)(this.cooldownDays * 60000L) - (Find.TickManager.TicksGame - this.lastUsedTick);
                    copyTraitCmd.Disable("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(ticksRemaining)));
                }

                yield return copyTraitCmd;
            }
            else
            {
                // 搭载状态：显示移除特性按钮
                Command_Action removeTraitCmd = new()
                {
                    defaultLabel = "QING_Action_RemoveMappedTrait".Translate(),
                    defaultDesc = "QING_Action_RemoveMappedTrait_Desc".Translate(),
                    icon = RemoveIcon,
                    action = () => this.TryRemoveMappedTrait(this.Wearer)
                };

                yield return removeTraitCmd;
            }

            // 返回默认的 Gizmos
            foreach (var gizmo in base.GetWornGizmos())
            {
                yield return gizmo;
            }
        }

        /// <summary>
        /// 检查是否为基因特性
        /// </summary>
        private bool IsGeneTrait(Pawn pawn, Trait trait)
        {
            if (pawn.genes == null) return false;

            foreach (var gene in pawn.genes.GenesListForReading)
            {
                if (gene.Active && gene.def.forcedTraits != null)
                {
                    foreach (var gt in gene.def.forcedTraits)
                    {
                        if (gt.def == trait.def && gt.degree == trait.Degree) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 开始复制特性流程
        /// </summary>
        public void TryStartCopyTrait(Pawn user)
        {
            if (!this.IsEmpty)
            {
                Messages.Message("QING_Message_NotEmpty".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            if (this.IsOnCooldown)
            {
                long ticksRemaining = (long)(this.cooldownDays * 60000L) - (Find.TickManager.TicksGame - this.lastUsedTick);
                Messages.Message("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(ticksRemaining)), MessageTypeDefOf.RejectInput);
                return;
            }

            // 需要选择目标 Pawn
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetPawns = true,
                canTargetHumans = true,
                canTargetSelf = true,
                validator = t =>
                {
                    if (t.Thing is not Pawn targetPawn) return false;
                    if (!targetPawn.RaceProps.Humanlike) return false;
                    if (targetPawn.story?.traits?.allTraits == null || targetPawn.story.traits.allTraits.Count == 0)
                        return false;
                    return true;
                }
            }, delegate (LocalTargetInfo t)
            {
                Pawn targetPawn = t.Pawn;
                if (targetPawn == null) return;

                // 过滤可复制的特性
                var validTraits = targetPawn.story.traits.allTraits
                    .Where(trait => !this.IsGeneTrait(targetPawn, trait))
                    .ToList();

                if (validTraits.Count == 0)
                {
                    Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                // 打开特性选择窗口
                Find.WindowStack.Add(new Dialog_TraitSelect(
                    targetPawn,
                    validTraits,
                    this.LabelCapNoCount,
                    "QING_Action_Copy".Translate(),
                    (trait) => this.ExecuteCopyTrait(user, targetPawn, trait)
                ));
            });
        }

        /// <summary>
        /// 直接执行特性复制 (选择特性后立即调用，不需要 Job)
        /// 注意：复制特性时不立即更新 traitWasAddedByThisSlot 标记
        /// 因为复制只是"把特性数据存进腰带"，真正的"腰带给小人加特性"发生在 ApplyTraitToWearer()
        /// </summary>
        private void ExecuteCopyTrait(Pawn user, Pawn target, Trait trait)
        {
            if (trait == null) return;

            // 记录数据
            this.traitDef = trait.def;
            this.traitDegree = trait.Degree;

            // 保存技能加成数据
            var traitData = trait.CurrentData;
            if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
            {
                this.storedSkillGains = [];
                foreach (var skillGain in traitData.skillGains)
                {
                    this.storedSkillGains[skillGain.skill] = skillGain.amount;
                }
            }
            else
            {
                this.storedSkillGains = [];
            }

            // 保存强制热情数据
            if (trait.def.forcedPassions != null && trait.def.forcedPassions.Count > 0)
            {
                this.storedForcedPassions = [.. trait.def.forcedPassions];
            }
            else
            {
                this.storedForcedPassions = [];
            }

            // 注意：复制行为本身不标记 traitWasAddedByThisSlot
            // 因为"复制"只是读取数据，真正"腰带给小人加特性"是在 ApplyTraitToWearer 中做的
            // 重置来源标记，让下次 Apply 时重新计算
            this.traitWasAddedByThisSlot = false;

            string label = this.traitDef.DataAtDegree(this.traitDegree)?.LabelCap ?? this.traitDef.LabelCap;
            Messages.Message("QING_Message_CopySuccess".Translate(user.LabelShort, target.LabelShort, label), MessageTypeDefOf.PositiveEvent);

            // 立即应用特性到佩戴者
            this.ApplyTraitToWearer();
        }

        /// <summary>
        /// 应用特性到佩戴者 (参考特性提取剂的注入逻辑)
        /// 【增强模式核心改动】：先记录佩戴者是否原本就有该特性，再执行应用
        /// 根据结果给 traitWasAddedByThisSlot 写入来源水印
        /// </summary>
        /// <param name="wearer">佩戴者（可选，默认为当前佩戴者）</param>
        public void ApplyTraitToWearer(Pawn wearer = null)
        {
            // 使用传入的佩戴者，如果没有传入则使用当前佩戴者
            Pawn targetPawn = wearer ?? this.Wearer;

            if (this.IsEmpty || targetPawn == null) return;

            // ============ 增强模式：先快照"应用前有没有" ============
            bool hadTraitBefore = targetPawn.story?.traits?.HasTrait(this.traitDef) == true;

            // 检查是否已有该特性
            if (targetPawn.story.traits.HasTrait(this.traitDef))
            {
                // 特性本来就有 → 这条腰带"没有亲自加过" → 标记 false，增强模式下脱下时不动他
                this.traitWasAddedByThisSlot = false;

                if (Qing_Mod.Settings.ShowDebugLog)
                {
                    LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 已有特性 {this.traitDef.defName}，跳过应用（来源标记 = false）");
                }
                return;
            }

            // 检查冲突特性
            if (this.traitDef.conflictingTraits != null)
            {
                foreach (var conflictingDef in this.traitDef.conflictingTraits)
                {
                    if (targetPawn.story.traits.HasTrait(conflictingDef))
                    {
                        // 冲突无法应用 → 同样没加成功 → 标记 false
                        this.traitWasAddedByThisSlot = false;
                        if (Qing_Mod.Settings.ShowDebugLog)
                        {
                            LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 有冲突特性 {conflictingDef.defName}，跳过应用");
                        }
                        return;
                    }
                }
            }

            // 创建特性实例
            Trait newTrait = new(this.traitDef, this.traitDegree);

            // 使用官方 API 添加特性
            targetPawn.story.traits.GainTrait(newTrait);

            // 恢复技能加成
            if (this.storedSkillGains != null && this.storedSkillGains.Count > 0)
            {
                foreach (var kvp in this.storedSkillGains)
                {
                    SkillDef skillDef = kvp.Key;
                    int amount = kvp.Value;

                    if (targetPawn.skills != null)
                    {
                        SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                        if (skill != null)
                        {
                            // 直接修改技能等级
                            skill.Level += amount;
                            // 确保技能等级不小于0
                            if (skill.Level < 0)
                            {
                                skill.Level = 0;
                            }
                        }
                    }
                }
            }

            // 恢复强制热情 - 只提升一级热情，而不是直接设置为Major
            if (this.storedForcedPassions != null && this.storedForcedPassions.Count > 0)
            {
                foreach (var skillDef in this.storedForcedPassions)
                {
                    if (targetPawn.skills != null)
                    {
                        SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                        if (skill != null && skill.passion < Passion.Major)
                        {
                            // 只提升一级热情，因为特性本身的forcedPassions已经自动应用了一级
                            skill.passion++;
                        }
                    }
                }
            }

            // ============ 应用成功 → 更新来源标记 ============
            // 应用之前没有（hadTraitBefore=false），现在有了 → 这条腰带亲自加的 → true
            this.traitWasAddedByThisSlot = !hadTraitBefore;

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 获得了特性 {newTrait.LabelCap}（来源标记 = {this.traitWasAddedByThisSlot}）");
            }
        }

        /// <summary>
        /// 从佩戴者移除特性 (参考特性移除剂的逻辑)
        /// 【增强模式核心】：根据 IsEnhancedTechUnlocked + traitWasAddedByThisSlot 决定要不要删
        /// - 原始模式（未研究科技）：保持原有行为 —— 身上有就删
        /// - 增强模式（已研究科技）：只有 traitWasAddedByThisSlot=true 时才删
        /// </summary>
        /// <param name="wearer">佩戴者（可选，默认为当前佩戴者）</param>
        public void RemoveTraitFromWearer(Pawn wearer = null)
        {
            // 使用传入的佩戴者，如果没有传入则使用当前佩戴者
            Pawn targetPawn = wearer ?? this.Wearer;

            if (this.IsEmpty || targetPawn == null) return;

            // =====================================================
            // 【分支1】增强模式（研究完精准适配科技）
            // 只删除这条腰带亲自赋予过的特性，不误伤小人天生自带的
            // =====================================================
            if (IsEnhancedTechUnlocked)
            {
                if (!this.traitWasAddedByThisSlot)
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                    {
                        LogUtil.Message($"[神经接口插槽·增强模式] {targetPawn.LabelShort} 的特性 {this.traitDef.defName} 不是本条腰带赋予的（标记=false），跳过移除");
                    }
                    // 保险：不管标记，再检查一次"原来就有"（防御性判断，应对脏数据或极端情况）
                    // 我们无法再知道"原来就有没有"，所以直接信任来源标记即可
                    return;
                }
            }
            // 【分支2】原始模式：直接往下走，保持原有的粗犷逻辑

            // 检查是否有该特性
            if (!targetPawn.story.traits.HasTrait(this.traitDef))
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                {
                    LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 没有特性 {this.traitDef.defName}，跳过移除");
                }
                return;
            }

            Trait traitToRemove = targetPawn.story.traits.GetTrait(this.traitDef);

            // 降低由特性添加的技能等级
            if (this.storedSkillGains != null && this.storedSkillGains.Count > 0)
            {
                foreach (var kvp in this.storedSkillGains)
                {
                    SkillRecord skill = targetPawn.skills?.GetSkill(kvp.Key);
                    if (skill != null)
                    {
                        skill.Level -= kvp.Value;
                        if (skill.Level < 0) skill.Level = 0;
                    }
                }
            }

            // 移除由特性添加的强制热情
            if (this.storedForcedPassions != null && this.storedForcedPassions.Count > 0)
            {
                foreach (var skillDef in this.storedForcedPassions)
                {
                    SkillRecord skill = targetPawn.skills?.GetSkill(skillDef);
                    if (skill != null && skill.passion > Passion.None)
                    {
                        // 只移除一层热情
                        skill.passion--;
                    }
                }
            }

            // 使用官方 API 移除特性
            targetPawn.story.traits.RemoveTrait(traitToRemove);

            // 成功移除 → 把"我加过的"标记重置回 false
            this.traitWasAddedByThisSlot = false;

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                string mode = IsEnhancedTechUnlocked ? "增强模式" : "原始模式";
                LogUtil.Message($"[神经接口插槽·{mode}] {targetPawn.LabelShort} 移除了特性 {traitToRemove.LabelCap}");
            }
        }

        /// <summary>
        /// 尝试移除映射特性 (通过 UI 按钮)
        /// </summary>
        public void TryRemoveMappedTrait(Pawn wearer)
        {
            if (this.IsEmpty) return;
            if (this.IsOnCooldown)
            {
                long ticksRemaining = (long)(this.cooldownDays * 60000L) - (Find.TickManager.TicksGame - this.lastUsedTick);
                Messages.Message("QING_Message_CooldownActive".Translate(TranslationFormatUtility_翻译格式化工具.FormatTicks_GiveHediffStyle(ticksRemaining)), MessageTypeDefOf.RejectInput);
                return;
            }

            // 确认对话框
            TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
            string traitLabel = data?.LabelCap ?? this.traitDef.LabelCap;

            // 增强模式：给用户加一句友好提示"增强模式已激活，只会移除腰带赋予的特性"
            string confirmMsg = "QING_Confirm_RemoveMappedTrait".Translate(traitLabel);
            if (IsEnhancedTechUnlocked)
            {
                confirmMsg = confirmMsg + "\n\n" + "QING_Slot_EnhancedModeActivated".Translate().Colorize(new Color(0.53f, 1f, 0.53f));
            }

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                confirmMsg,
                () =>
                {
                    this.RemoveTraitFromWearer();

                    // 清空存储的特性数据
                    this.traitDef = null;
                    this.traitDegree = 0;
                    this.storedSkillGains = null;
                    this.storedForcedPassions = null;
                    // 腰带已被清空 → 来源标记也重置
                    this.traitWasAddedByThisSlot = false;

                    // 标记曾使用过，并设置冷却时间起点
                    this.hasBeenUsed = true;
                    this.lastUsedTick = Find.TickManager.TicksGame;

                    Messages.Message("QING_Message_RemoveMappedTraitSuccess".Translate(wearer.LabelShort, traitLabel), MessageTypeDefOf.PositiveEvent);
                }
            ));
        }

        /// <summary>
        /// 装备被穿上时调用
        /// </summary>
        public void OnWorn(Pawn wearer)
        {
            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[神经接口插槽] {wearer.LabelShort} 穿上了装备");
            }

            // 如果已搭载特性，立即应用（会更新来源标记 traitWasAddedByThisSlot）
            if (!this.IsEmpty)
            {
                this.ApplyTraitToWearer();
            }
        }

        /// <summary>
        /// 装备被脱下时调用
        /// </summary>
        public void OnDropped(Pawn wearer)
        {
            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[神经接口插槽] {wearer.LabelShort} 脱下了装备");
            }

            // 如果已搭载特性，移除特性（传递 wearer 参数，因为 this.Wearer 此时已经为 null）
            // 【增强模式】RemoveTraitFromWearer 内部会根据 traitWasAddedByThisSlot 判断是否真的删
            if (!this.IsEmpty)
            {
                this.RemoveTraitFromWearer(wearer);
            }
        }

    }
}

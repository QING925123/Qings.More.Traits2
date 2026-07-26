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
    /// </summary>
    [StaticConstructorOnStartup]
    public class Apparel_NeuralInterfaceSlot : Apparel
    {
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
        /// </summary>
        public override string Label
        {
            get
            {
                string baseLabel = base.Label;

                if (this.IsEmpty)
                {
                    return $"{baseLabel} ({ "QING_Status_Empty".Translate() })";
                }

                TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
                string rawLabel = data?.LabelCap ?? this.traitDef.LabelCap;
                string cleanLabel = rawLabel.StripTags();

                // 尝试获取自定义颜色
                string key = $"{this.traitDef.defName}_{this.traitDegree}";
                if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    return $"{baseLabel} ({cleanLabel.Colorize(customColor)})";
                }

                return $"{baseLabel} ({rawLabel})";
            }
        }

        /// <summary>
        /// 序列化/反序列化
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref this.traitDef, "traitDef");
            Scribe_Values.Look(ref this.traitDegree, "traitDegree", 0);
            Scribe_Values.Look(ref this.lastUsedTick, "lastUsedTick", 0L);
            Scribe_Values.Look(ref this.hasBeenUsed, "hasBeenUsed", false);
            Scribe_Values.Look(ref this.cooldownDays, "cooldownDays", 15f);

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
        /// </summary>
        public override string GetInspectString()
        {
            System.Text.StringBuilder sb = new();

            string baseString = base.GetInspectString();
            if (!string.IsNullOrEmpty(baseString))
            {
                sb.Append(baseString);
            }

            if (this.IsEmpty)
            {
                if (!string.IsNullOrEmpty(baseString))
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
                    if (!string.IsNullOrEmpty(baseString))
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
                float daysRemaining = ticksRemaining / 60000f;

                if (!string.IsNullOrEmpty(sb.ToString()))
                {
                    sb.AppendLine();
                }
                sb.Append("QING_Message_CooldownActive".Translate(daysRemaining.ToString("F1")));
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
                    float daysRemaining = ticksRemaining / 60000f;
                    copyTraitCmd.Disable("QING_Message_CooldownActive".Translate(daysRemaining.ToString("F1")));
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
                float daysRemaining = ticksRemaining / 60000f;
                Messages.Message("QING_Message_CooldownActive".Translate(daysRemaining.ToString("F1")), MessageTypeDefOf.RejectInput);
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

            string label = this.traitDef.DataAtDegree(this.traitDegree)?.LabelCap ?? this.traitDef.LabelCap;
            Messages.Message("QING_Message_CopySuccess".Translate(user.LabelShort, target.LabelShort, label), MessageTypeDefOf.PositiveEvent);

            // 立即应用特性到佩戴者
            this.ApplyTraitToWearer();
        }

        /// <summary>
        /// 应用特性到佩戴者 (参考特性提取剂的注入逻辑)
        /// </summary>
        /// <param name="wearer">佩戴者（可选，默认为当前佩戴者）</param>
        public void ApplyTraitToWearer(Pawn wearer = null)
        {
            // 使用传入的佩戴者，如果没有传入则使用当前佩戴者
            Pawn targetPawn = wearer ?? this.Wearer;
            
            if (this.IsEmpty || targetPawn == null) return;

            // 检查是否已有该特性
            if (targetPawn.story.traits.HasTrait(this.traitDef))
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                {
                    LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 已有特性 {this.traitDef.defName}，跳过应用");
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

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 获得了特性 {newTrait.LabelCap}");
            }
        }

        /// <summary>
        /// 从佩戴者移除特性 (参考特性移除剂的逻辑)
        /// </summary>
        /// <param name="wearer">佩戴者（可选，默认为当前佩戴者）</param>
        public void RemoveTraitFromWearer(Pawn wearer = null)
        {
            // 使用传入的佩戴者，如果没有传入则使用当前佩戴者
            Pawn targetPawn = wearer ?? this.Wearer;
            
            if (this.IsEmpty || targetPawn == null) return;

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

            if (Qing_Mod.Settings.ShowDebugLog)
            {
                LogUtil.Message($"[神经接口插槽] {targetPawn.LabelShort} 移除了特性 {traitToRemove.LabelCap}");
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
                float daysRemaining = ticksRemaining / 60000f;
                Messages.Message("QING_Message_CooldownActive".Translate(daysRemaining.ToString("F1")), MessageTypeDefOf.RejectInput);
                return;
            }

            // 确认对话框
            TraitDegreeData data = this.traitDef.DataAtDegree(this.traitDegree);
            string traitLabel = data?.LabelCap ?? this.traitDef.LabelCap;

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                "QING_Confirm_RemoveMappedTrait".Translate(traitLabel),
                () =>
                {
                    this.RemoveTraitFromWearer();

                    // 清空存储的特性数据
                    this.traitDef = null;
                    this.traitDegree = 0;
                    this.storedSkillGains = null;
                    this.storedForcedPassions = null;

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

            // 如果已搭载特性，立即应用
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
            if (!this.IsEmpty)
            {
                this.RemoveTraitFromWearer(wearer);
            }
        }

    }
}

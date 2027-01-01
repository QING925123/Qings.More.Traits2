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

        // 研究进度属于当前存档，不能在切换存档后沿用上一局的解锁标记。
        private static bool IsEnhancedTechUnlocked => Current.Game != null && _enhancedSlotTech?.IsFinished == true;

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

        // 模板与本次佩戴分开存。旧档没有增量时保持 null，绝不拿理论值补扣。
        private TraitSkillChanges appliedChanges;
        private int appliedWearerId = -1;
        private Trait appliedTrait; // 运行时区分同名替换。读档后用佩戴者、定义和等级重新定位。

        // 复刻使用专属图标，移除沿用原版图标。
        private static readonly Texture2D CopyIcon = ContentFinder<Texture2D>.Get("UI/Commands/CopyTrait", true);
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

            Scribe_Values.Look(ref appliedWearerId, "appliedWearerId", -1);
            Scribe_Deep.Look(ref appliedChanges, "appliedChanges");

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
                if (traitWasAddedByThisSlot && Wearer is { } pawn && IsRecordedWearer(pawn))
                    appliedTrait = FindMappedTrait(pawn);
                if (TraitCopyPolicy.IsUnique(traitDef))
                    UniqueCopyMigration.Schedule(ClearUniqueCopy);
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
                    .Where(trait => TraitCopyPolicy.CanCopy(trait.def) && !this.IsGeneTrait(targetPawn, trait))
                    .ToList();

                if (validTraits.Count == 0)
                {
                    if (targetPawn.story.traits.allTraits.Any(t => TraitCopyPolicy.IsUnique(t.def)))
                        TraitCopyPolicy.Reject();
                    else Messages.Message("QING_TraitItem_NoValidTraits".Translate(), MessageTypeDefOf.RejectInput);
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

            if (!TraitCopyPolicy.CanCopy(trait.def))
            {
                TraitCopyPolicy.Reject();
                return;
            }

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
        /// 确认添加成功后才记录来源。重复穿戴通知不能把有效的来源标记覆盖成 false。
        /// </summary>
        public void ApplyTraitToWearer(Pawn wearer = null)
        {
            Pawn pawn = wearer ?? Wearer;
            if (IsEmpty || pawn?.story?.traits?.allTraits == null || Scribe.mode != LoadSaveMode.Inactive) return;
            if (!TraitCopyPolicy.CanCopy(traitDef)) return;
            if (traitWasAddedByThisSlot && IsRecordedWearer(pawn)) return;

            ClearApplication();
            var added = TraitTransfer.TryGain(pawn, traitDef, traitDegree);
            if (added == null) return;

            appliedTrait = added;
            appliedWearerId = pawn.thingIDNumber;
            traitWasAddedByThisSlot = true;
            var template = new TraitSkillChanges { levels = storedSkillGains ?? [], passions = storedForcedPassions ?? [] };
            appliedChanges = template.Apply(pawn);
        }

        // 旧档迁移不能走普通腰带的同名移除逻辑，只有明确记录为本插槽发放的实例才能撤回。
        private void ClearUniqueCopy()
        {
            if (!TraitCopyPolicy.IsUnique(traitDef)) return;
            var pawn = Wearer;
            bool owned = pawn != null && traitWasAddedByThisSlot && IsRecordedWearer(pawn);
            var granted = owned ? FindMappedTrait(pawn) : null;
            var changes = owned ? appliedChanges : null;
            ClearApplication();
            traitDef = null;
            traitDegree = 0;
            storedSkillGains = null;
            storedForcedPassions = null;
            changes?.Undo(pawn);
            if (granted != null) pawn.story.traits.RemoveTrait(granted);
        }

        private bool IsRecordedWearer(Pawn pawn) =>
            appliedWearerId == pawn.thingIDNumber || (appliedWearerId == -1 && appliedChanges == null);

        private Trait FindMappedTrait(Pawn pawn) =>
            pawn.story?.traits?.allTraits?.Find(t => t?.def == traitDef && t.Degree == traitDegree && t.sourceGene == null);

        private void ClearApplication()
        {
            appliedChanges = null;
            appliedWearerId = -1;
            appliedTrait = null;
            traitWasAddedByThisSlot = false;
        }

        /// <summary>
        /// 原始模式保留移除同名特性的代价，增强模式只移除本次授予的实例。
        /// 两种模式都只撤销实际增量，保留佩戴期间学到的等级。旧档的未知增量不做推算。
        /// </summary>
        public void RemoveTraitFromWearer(Pawn wearer = null)
        {
            Pawn pawn = wearer ?? Wearer;
            if (IsEmpty || pawn?.story?.traits?.allTraits == null || !IsRecordedWearer(pawn)) return;
            bool owned = traitWasAddedByThisSlot;
            if (!owned && IsEnhancedTechUnlocked) return;

            var traits = pawn.story.traits;
            var mapped = FindMappedTrait(pawn);
            var remove = IsEnhancedTechUnlocked
                ? (appliedTrait == null || appliedTrait == mapped ? mapped : null)
                : traits.allTraits.Find(t => t?.def == traitDef);
            var changes = owned ? appliedChanges : null;
            // 先解除本次记账，防止后续回调重入时再扣一次。
            ClearApplication();
            changes?.Undo(pawn);
            if (remove != null) traits.RemoveTrait(remove);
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
                    if (Wearer != wearer || IsEmpty) return;
                    this.RemoveTraitFromWearer(wearer);

                    // 清空存储的特性数据
                    this.traitDef = null;
                    this.traitDegree = 0;
                    this.storedSkillGains = null;
                    this.storedForcedPassions = null;
                    ClearApplication();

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

            // 如果已搭载特性，移除特性（传递 wearer 参数，因为 this.Wearer 此时已经为 null）
            // 【增强模式】RemoveTraitFromWearer 内部会根据 traitWasAddedByThisSlot 判断是否真的删
            if (!this.IsEmpty)
            {
                this.RemoveTraitFromWearer(wearer);
            }
        }

    }
}

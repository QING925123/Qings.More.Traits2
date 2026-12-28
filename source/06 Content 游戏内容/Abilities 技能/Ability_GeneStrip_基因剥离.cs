using QING_Traits.Utilities;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 基因剥离技能组件属性
    /// 配置技能的各项参数
    /// </summary>
    public class CompProperties_AbilityGeneStrip : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 是否显示移除成功的消息
        /// </summary>
        public bool showMessage = true;

        /// <summary>
        /// 移除基因时的特效
        /// </summary>
        public FleckDef effectFleck;

        public CompProperties_AbilityGeneStrip()
        {
            this.compClass = typeof(CompAbilityEffect_GeneStrip);
        }
    }

    /// <summary>
    /// 基因剥离技能效果实现
    /// 只能对自身使用，弹出基因选择对话框，选择后移除该基因
    /// </summary>
    public class CompAbilityEffect_GeneStrip : CompAbilityEffect
    {
        /// <summary>
        /// 获取组件属性
        /// </summary>
        private new CompProperties_AbilityGeneStrip Props => (CompProperties_AbilityGeneStrip)this.props;

        /// <summary>
        /// 验证目标是否有效
        /// 只能对自身使用
        /// </summary>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            // 检查Biotech DLC是否激活
            if (!ModDetectionUtility.IsBiotechActive)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_GeneStrip_RequireBiotech".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            Pawn caster = this.parent.pawn;

            // 检查施法者是否有效
            if (caster == null || caster.Dead)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_GeneStrip_CasterDead".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查目标是否为施法者自己
            Pawn targetPawn = target.Pawn;
            if (targetPawn != caster)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_GeneStrip_SelfOnly".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查是否有基因系统
            if (caster.genes == null)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_GeneStrip_NoGeneSystem".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 检查是否有可移除的基因（检查异种基因和内源基因）
            int totalGenes = (caster.genes.Xenogenes?.Count ?? 0) + (caster.genes.Endogenes?.Count ?? 0);
            if (totalGenes == 0)
            {
                if (throwMessages)
                {
                    Messages.Message("QING_GeneStrip_NoGenes".Translate(), MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            return base.Valid(target, throwMessages);
        }

        /// <summary>
        /// 应用技能效果
        /// 打开基因选择对话框
        /// </summary>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = this.parent.pawn;
            if (caster == null || caster.genes == null)
                return;

            // 打开基因选择对话框，传入技能引用以便在移除基因后触发冷却
            Find.WindowStack.Add(new Dialog_SelectGeneToRemove(caster, this.Props, this.parent));
        }

        /// <summary>
        /// 获取技能额外描述
        /// </summary>
        public override string ExtraLabelMouseAttachment(LocalTargetInfo target)
        {
            return "QING_GeneStrip_Tooltip".Translate();
        }
    }

    /// <summary>
    /// 基因选择对话框
    /// 显示当前角色的所有基因，选择后移除
    /// </summary>
    public class Dialog_SelectGeneToRemove : Window_QingBase
    {
        /// <summary>
        /// 目标角色
        /// </summary>
        private readonly Pawn targetPawn;

        /// <summary>
        /// 技能属性
        /// </summary>
        private readonly CompProperties_AbilityGeneStrip props;

        /// <summary>
        /// 技能实例引用，用于触发冷却
        /// </summary>
        private readonly Ability ability;

        /// <summary>
        /// 当前显示的基因类型（true=异种基因，false=内源基因）
        /// </summary>
        private bool showXenogenes = true;

        /// <summary>
        /// 标记是否成功移除了基因
        /// </summary>
        private bool geneRemoved = false;

        /// <summary>
        /// 窗口初始大小
        /// </summary>
        public override Vector2 InitialSize => new(600f, 500f);

        /// <summary>
        /// 构造函数
        /// 标准窗口行为由基类 Window_QingBase 统一处理（forcePause/doCloseX/draggable/resizeable）
        /// </summary>
        public Dialog_SelectGeneToRemove(Pawn pawn, CompProperties_AbilityGeneStrip props, Ability ability) : base()
        {
            this.targetPawn = pawn;
            this.props = props;
            this.ability = ability;
            this.absorbInputAroundWindow = true;
            this.closeOnClickedOutside = true;
        }

        /// <summary>
        /// 窗口关闭时调用
        /// 如果没有移除基因，清除技能冷却
        /// </summary>
        public override void PostClose()
        {
            base.PostClose();

            // 如果没有移除基因，清除技能冷却
            if (!this.geneRemoved && this.ability != null)
            {
                this.ability.ResetCooldown();
            }
        }

        /// <summary>
        /// 绘制窗口内容
        /// </summary>
        public override void DoWindowContents(Rect inRect)
        {
            // 标题
            Text.Font = GameFont.Medium;
            string title = "QING_GeneStrip_DialogTitle".Translate(targetPawn.LabelShort);
            Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), title);
            Text.Font = GameFont.Small;

            // 基因类型切换按钮
            float buttonY = 40f;
            float buttonWidth = 150f;

            // 异种基因按钮 - 使用选中状态高亮
            Rect xenoButtonRect = new(0f, buttonY, buttonWidth, 30f);
            bool isXenoSelected = this.showXenogenes;
            DrawTabButton(xenoButtonRect, "QING_GeneStrip_Xenogenes".Translate(), isXenoSelected, () =>
            {
                this.showXenogenes = true;
            });

            // 内源基因按钮
            Rect endoButtonRect = new(buttonWidth + 10f, buttonY, buttonWidth, 30f);
            bool isEndoSelected = !this.showXenogenes;
            DrawTabButton(endoButtonRect, "QING_GeneStrip_Endogenes".Translate(), isEndoSelected, () =>
            {
                this.showXenogenes = false;
            });

            // 获取当前显示的基因列表
            // 使用 GenesListForReading 并手动筛选，因为 Xenogenes/Endogenes 属性可能不可用
            List<Gene> allGenes = this.targetPawn.genes.GenesListForReading ?? [];
            List<Gene> geneList;
            if (this.showXenogenes)
            {
                // 异种基因：通过检查基因是否在原始异种基因列表中
                geneList = [.. allGenes.Where(g => this.targetPawn.genes.Xenogenes.Contains(g))];
            }
            else
            {
                // 系谱基因：不在异种基因列表中的基因
                geneList = [.. allGenes.Where(g => !this.targetPawn.genes.Xenogenes.Contains(g))];
            }

            // 基因数量显示
            string countText = "QING_GeneStrip_GeneCount".Translate(geneList.Count);
            Widgets.Label(new Rect(0f, buttonY + 35f, inRect.width, 20f), countText);

            // 基因列表区域
            Rect listRect = new(0f, buttonY + 60f, inRect.width, inRect.height - buttonY - 100f);
            DrawGeneList(listRect, geneList);

            // 底部关闭按钮
            float bottomY = inRect.height - 30f;
            if (Widgets.ButtonText(new Rect(inRect.width / 2f - 50f, bottomY, 100f, 30f), "Close".Translate()))
            {
                this.Close();
            }
        }

        /// <summary>
        /// 绘制标签按钮（带选中状态高亮）
        /// </summary>
        private void DrawTabButton(Rect rect, string label, bool selected, Action onClick)
        {
            // 选中状态使用不同颜色
            Color bgColor = selected ? new Color(0.3f, 0.5f, 0.8f) : new Color(0.2f, 0.2f, 0.2f);
            Color textColor = selected ? Color.white : new Color(0.7f, 0.7f, 0.7f);

            // 绘制背景
            Widgets.DrawBoxSolid(rect, bgColor);
            Widgets.DrawBox(rect, 1);

            // 绘制文字
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = textColor;
            Widgets.Label(rect, label);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            // 鼠标悬停效果
            if (Mouse.IsOver(rect))
            {
                Widgets.DrawHighlight(rect);
                if (Event.current.type == EventType.MouseUp && Event.current.button == 0)
                {
                    onClick();
                    Event.current.Use();
                }
            }

            // 鼠标悬停时的提示
            if (Mouse.IsOver(rect))
            {
                GUI.color = GenUI.MouseoverColor;
                Widgets.DrawBox(rect, 2);
                GUI.color = Color.white;
            }
        }

        /// <summary>
        /// 绘制基因列表
        /// </summary>
        private void DrawGeneList(Rect rect, List<Gene> geneList)
        {
            if (geneList.NullOrEmpty())
            {
                Widgets.Label(rect, "QING_GeneStrip_NoGenesOfType".Translate());
                return;
            }

            // 计算列表高度
            float rowHeight = 60f;
            float viewHeight = geneList.Count * rowHeight;
            Rect viewRect = new(0f, 0f, rect.width - 16f, viewHeight);

            // 开始滚动视图
            Widgets.BeginScrollView(rect, ref this.scrollPosition, viewRect);

            float curY = 0f;
            Gene geneToRemove = null;
            foreach (Gene gene in geneList)
            {
                Rect rowRect = new(0f, curY, viewRect.width, rowHeight - 4f);

                // 绘制背景（交替颜色）
                if (curY % (rowHeight * 2) < rowHeight)
                {
                    Widgets.DrawAltRect(rowRect);
                }

                // 绘制基因图标
                Rect iconRect = new(4f, curY + 4f, 52f, 52f);
                DrawGeneIcon(iconRect, gene);

                // 绘制基因名称
                Rect labelRect = new(64f, curY + 4f, viewRect.width - 170f, 24f);
                Text.Font = GameFont.Small;
                Widgets.Label(labelRect, gene.LabelCap);

                // 绘制基因描述
                Rect descRect = new(64f, curY + 28f, viewRect.width - 170f, 28f);
                Text.Font = GameFont.Tiny;
                string desc = gene.def.description?.Truncate(100) ?? "";
                GUI.color = Color.gray;
                Widgets.Label(descRect, desc);
                GUI.color = Color.white;
                Text.Font = GameFont.Small;

                // 绘制移除按钮
                Rect buttonRect = new(viewRect.width - 90f, curY + 15f, 80f, 30f);
                if (Widgets.ButtonText(buttonRect, "QING_GeneStrip_Remove".Translate()))
                {
                    geneToRemove = gene;
                }

                curY += rowHeight;
            }

            // 必须先结束滚动视图，再执行移除操作
            Widgets.EndScrollView();

            // 执行移除（如果有）
            if (geneToRemove != null)
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "QING_GeneStrip_ConfirmRemoval".Translate(targetPawn.LabelShort, geneToRemove.LabelCap),
                    () => RemoveGene(geneToRemove), destructive: true));
            }
        }

        /// <summary>
        /// 绘制基因图标
        /// </summary>
        private void DrawGeneIcon(Rect rect, Gene gene)
        {
            // 获取基因背景色
            Color bgColor = gene.def.biostatArc > 0 ?
                new Color(0.6f, 0.2f, 0.6f) : // 架空基因
                (this.showXenogenes ?
                    new Color(0.2f, 0.4f, 0.8f) : // 异种基因
                    new Color(0.2f, 0.6f, 0.4f)); // 内源基因

            // 绘制背景
            Widgets.DrawBoxSolid(rect, bgColor);

            // 绘制基因图标
            if (gene.def.Icon != null)
            {
                GUI.color = gene.def.IconColor;
                Widgets.DrawTextureFitted(rect.ContractedBy(4f), gene.def.Icon, 1f);
                GUI.color = Color.white;
            }
        }

        /// <summary>
        /// 移除基因
        /// </summary>
        private void RemoveGene(Gene gene)
        {
            if (geneRemoved || !IsOpen || gene == null || targetPawn?.genes == null ||
                targetPawn.Dead || targetPawn.Destroyed || ability == null ||
                targetPawn.abilities?.GetAbility(ability.def) != ability ||
                !targetPawn.genes.GenesListForReading.Contains(gene))
                return;

            string geneLabel = gene.LabelCap;
            bool wasXenogene = targetPawn.genes.Xenogenes.Contains(gene);
            // 原版按 sourceGene 清理并解除压制。按定义删除会误伤同名特性。
            var traits = targetPawn.story?.traits.allTraits;
            var granted = traits?.Where(t => t.sourceGene == gene).ToList();
            targetPawn.genes.RemoveGene(gene);
            if (targetPawn.genes.GenesListForReading.Contains(gene)) return;
            List<string> removedTraits = [];
            if (granted != null)
                foreach (var trait in granted)
                    if (!traits.Contains(trait) && !traits.Any(t => t.def == trait.def && !t.Suppressed))
                        removedTraits.Add(trait.LabelCap);

            // 标记已移除基因
            this.geneRemoved = true;
            AbilityAudio.Play(ability, targetPawn);

            // 显示消息
            if (this.props.showMessage)
            {
                string typeText = wasXenogene ?
                    "QING_GeneStrip_Xenogene".Translate() :
                    "QING_GeneStrip_Endogene".Translate();

                // 如果移除了特性，显示额外信息
                if (removedTraits.Count > 0)
                {
                    string traitsText = string.Join(", ", removedTraits);
                    Messages.Message(
                        "QING_GeneStrip_RemovedWithTraits".Translate(this.targetPawn.LabelShort, geneLabel, typeText, traitsText),
                        MessageTypeDefOf.PositiveEvent
                    );
                }
                else
                {
                    Messages.Message(
                        "QING_GeneStrip_Removed".Translate(this.targetPawn.LabelShort, geneLabel, typeText),
                        MessageTypeDefOf.PositiveEvent
                    );
                }
            }

            // 显示特效
            if (this.props.effectFleck != null && this.targetPawn.Map != null)
            {
                FleckMaker.Static(
                    this.targetPawn.DrawPos,
                    this.targetPawn.Map,
                    this.props.effectFleck,
                    1.0f
                );
            }
            else if (this.targetPawn.Map != null)
            {
                // 默认特效
                FleckMaker.ThrowMetaIcon(
                    this.targetPawn.Position,
                    this.targetPawn.Map,
                    FleckDefOf.PsycastAreaEffect
                );
            }

            // 触发技能冷却
            // 联机兼容：原 IntRange.RandomInRange 内部是 Rand.RangeInclusive，改为确定性随机
            if (this.ability != null)
            {
                IntRange cooldownRange = this.ability.def.cooldownTicksRange;
                this.ability.StartCooldown(MPSafeRandom.RangeInclusive(
                    cooldownRange.min, cooldownRange.max, this.targetPawn, "GeneStripCooldown"));
            }

            // 关闭对话框
            this.Close();
        }
    }
}

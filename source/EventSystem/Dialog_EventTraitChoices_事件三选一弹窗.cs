using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件特性三选一弹窗（Dialog_EventTraitChoices）
    ///
    /// 【定位】
    /// "特性三选一"事件的选择界面。由 QING_EventTraitLetter.OpenLetter() 弹出。
    /// 显示：信件标题 + 原因美化文案（信封正文）+ 三个候选特性（radio 单选）+ 确认/取消按钮。
    ///
    /// 【行为】
    ///   - 确认：通过 QING_TraitRewardExecutor（TraitGive）发放所选特性 → 移除信件 → 关闭
    ///   - 取消：关闭弹窗，信件保留（候选不丢失，可稍后再开）
    /// </summary>
    public class Dialog_EventTraitChoices : Window
    {
        /// <summary>关联的事件信（持有 pawn / 候选列表 / 事件 key）</summary>
        private readonly QING_EventTraitLetter letter;

        /// <summary>当前选中的特性</summary>
        private Trait chosenTrait;

        /// <summary>滚动条相关</summary>
        private Vector2 scrollPosition;

        /// <summary>弹窗初始尺寸</summary>
        public override Vector2 InitialSize => new(460f, 480f);

        public Dialog_EventTraitChoices(QING_EventTraitLetter letter)
        {
            this.letter = letter;
            chosenTrait = letter.choices?.FirstOrDefault();

            // 弹窗强制暂停游戏，保证玩家从容选择
            forcePause = true;
            absorbInputAroundWindow = true;

            // 确认由 OK 按钮手动处理
            closeOnAccept = false;
            // 取消行为由 choiceAllowCancel 决定：允许取消则关闭弹窗保留信；否则不可关闭必须选择
            closeOnCancel = letter.allowCancel;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (letter?.pawn == null || letter.choices == null || letter.choices.Count == 0)
            {
                // 防御：数据失效（如信被异常清理），直接关闭
                Close();
                return;
            }

            float curY = 0f;

            // ---- 标题（信件标题） ----
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, curY, inRect.width, 30f), letter.Label);
            curY += 36f;

            // ---- 原因说明文案（信封正文，语言美化） ----
            Text.Font = GameFont.Small;
            string descText = letter.Text.Resolve();
            float descHeight = Text.CalcHeight(descText, inRect.width - 12f);
            Widgets.Label(new Rect(inRect.x, curY, inRect.width - 12f, descHeight), descText);
            curY += descHeight + 14f;

            // ---- 选择提示（通用文案，位于说明文字之后一行；随机模式不显示） ----
            string promptText = "QING_Event_ChooseTraitPrompt".Translate(letter.pawn.Named("PAWN")).Resolve();
            Text.Font = GameFont.Small;
            GUI.color = new Color(1f, 1f, 1f, 0.72f);
            float promptHeight = Text.CalcHeight(promptText, inRect.width - 12f);
            Widgets.Label(new Rect(inRect.x, curY, inRect.width - 12f, promptHeight), promptText);
            GUI.color = Color.white;
            curY += promptHeight + 10f;

            // ---- 候选特性列表（radio 单选，带滚动） ----
            // 滚动区从说明文字下方延伸到按钮区上方
            float listBottom = inRect.height - 50f; // 给底部按钮留出空间
            Rect outRect = new(inRect.x, curY, inRect.width, Mathf.Max(0f, listBottom - curY));
            float viewWidth = outRect.width - 16f;

            // 直接计算内容总高度，不依赖 Layout 事件时序，保证首帧即可正确渲染
            const float itemHeight = 36f;
            float contentHeight = Mathf.Max(letter.choices.Count * itemHeight, outRect.height);

            // 滚动内容使用内容坐标系（原点 0,0），由 BeginScrollView 内部平移
            Rect viewRect = new(0f, 0f, viewWidth, contentHeight);
            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);

            float itemY = 0f;
            foreach (var trait in letter.choices)
            {
                Rect rowRect = new(0f, itemY, viewWidth, 32f);
                if (Widgets.RadioButtonLabeled(rowRect, trait.LabelCap, chosenTrait == trait))
                {
                    chosenTrait = trait;
                }
                // 悬停显示特性详细描述
                TooltipHandler.TipRegion(rowRect, trait.TipString(letter.pawn));
                itemY += itemHeight;
            }

            Widgets.EndScrollView();
            curY = outRect.yMax;

            // ---- 操作按钮 ----
            float buttonWidth = 120f;
            float buttonHeight = 34f;

            // 延迟按钮（允许延迟时显示）：关闭弹窗，信件保留，可稍后再开选择
            if (letter.allowCancel)
            {
                Rect cancelRect = new(inRect.x, curY + 6f, buttonWidth, buttonHeight);
                if (Widgets.ButtonText(cancelRect, "QING_Event_Delay".Translate()))
                {
                    CancelSelection();
                }
                TooltipHandler.TipRegion(cancelRect, "QING_Event_Delay_Desc".Translate());
            }

            // 确认按钮
            Rect okRect = new(inRect.xMax - buttonWidth, curY + 6f, buttonWidth, buttonHeight);
            if (Widgets.ButtonText(okRect, "OK".Translate()))
            {
                ConfirmSelection();
            }
        }

        /// <summary>
        /// 确认选择：桥接通用奖励执行器发放所选特性，移除信件，关闭弹窗
        /// </summary>
        private void ConfirmSelection()
        {
            if (chosenTrait?.def == null || letter?.pawn == null)
            {
                Close();
                return;
            }

            // 防御：目标在弹窗打开期间死亡/销毁则放弃发放并移除信
            if (letter.pawn.Dead || letter.pawn.Destroyed)
            {
                Find.LetterStack.RemoveLetter(letter);
                Close();
                return;
            }

            try
            {
                // 构造 TraitGive 奖励，桥接 QING_TraitRewardExecutor 统一发放（含防重复/日志/消息）
                var rewards = new List<TraitRewardConfig>
                {
                    new() {
                        rewardType = TraitRewardType.TraitGive,
                        target = TraitRewardTarget.Self,
                        traitDef = chosenTrait.def,
                        traitDegree = chosenTrait.Degree
                    }
                };
                QING_TraitRewardExecutor.ExecuteRewardListSimple(rewards, letter.pawn);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 事件特性发放异常: {ex.Message}\n{ex.StackTrace}");
            }

            // 已处理完：标记信为已处理（历史中再点开仅只读展示），并移除信件
            letter.processed = true;
            Find.LetterStack.RemoveLetter(letter);
            Close();
        }

        /// <summary>
        /// 取消选择：关闭弹窗，信件保留（可稍后再开）
        /// </summary>
        private void CancelSelection()
        {
            Close();
        }
    }
}

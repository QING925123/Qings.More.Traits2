using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QING_Traits.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;
using RimWorld;
using HarmonyLib;

namespace QING_Traits
{
    public partial class Qing_Mod
    {
        /// <summary>
        /// 绘制任务列表（本Mod的 QuestScriptDef），行高按描述文本长度自适应，保证描述完整显示
        /// </summary>
        private void DoTasksSettings(Rect inRect)
        {
            var allModTasks = Qing_ModSettings.GetAllModTasks();
            if (allModTasks == null || allModTasks.Count == 0)
            {
                Widgets.Label(inRect, "QING_Settings_Tasks_NoTasks".Translate());
                return;
            }

            // 计算总高度：每个任务一行，行高由标题 + 自动换行后的描述高度决定
            float rowWidth = inRect.width - 20f;
            float totalHeight = 0f;
            foreach (var questDef in allModTasks)
            {
                totalHeight += GetTaskRowHeight(questDef, rowWidth) + 5f;
            }

            Rect viewRect = new(0f, 0f, rowWidth, totalHeight);
            QingUIScroll.Begin(inRect, ref scrollPositionTasks, viewRect, QingUIScroll.IdTasks);

            float y = 0f;
            foreach (var questDef in allModTasks)
            {
                float rowHeight = GetTaskRowHeight(questDef, rowWidth);
                Rect rowRect = new(0f, y, rowWidth, rowHeight);
                DrawTaskRow(rowRect, questDef);
                y += rowHeight + 5f;
            }

            QingUIScroll.End();
        }

        /// <summary>
        /// 计算任务行高度（标题区 + 自动换行后的描述高度 + 底部留白），确保描述不被截断
        /// </summary>
        private float GetTaskRowHeight(QuestScriptDef questDef, float rowWidth)
        {
            float descWidth = rowWidth - TaskLabelOffset - 5f; // 与描述绘制宽度保持一致
            float descHeight = 0f;
            if (!string.IsNullOrEmpty(questDef.description))
            {
                descHeight = Text.CalcHeight(questDef.description, descWidth);
            }
            // 标题区 30 + 描述高度 + 底部留白 5，最小行高 50
            return Mathf.Max(50f, 30f + descHeight + 5f);
        }

        /// <summary>
        /// 绘制单个任务行
        /// </summary>
        private void DrawTaskRow(Rect rowRect, QuestScriptDef questDef)
        {
            // 背景
            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawHighlight(rowRect);
            }

            // 悬停提示
            TooltipHandler.TipRegion(rowRect, "QING_Settings_Task_Tooltip".Translate());

            // 任务启用开关：原版 24×24 方框换自绘胶囊。
            // 胶囊宽 44（比原方框宽 20），所以名称起点从 x+40 挪到 x+56，
            // 描述宽度相应从 -45 收到 -61 —— GetTaskRowHeight 里的 descWidth 必须同步，
            // 否则换行高度算得比实际宽，描述末行会被裁掉。
            Rect switchRect = new(rowRect.x, rowRect.y + 5f, QingUIControls.ToggleW, 30f);
            bool isEnabled = Settings.IsTaskEnabled(questDef.defName);
            bool newEnabled = isEnabled;
            QingUIControls.ToggleSwitch(switchRect, ref newEnabled, questDef.defName.GetHashCode());
            if (newEnabled != isEnabled)
            {
                Settings.SetTaskEnabled(questDef.defName, newEnabled);
                // 立即生效：禁用后任务不再被游戏自然任务选择器生成
                Settings.ApplyTaskSettings();
            }

            // 任务名称
            Rect labelRect = new(rowRect.x + TaskLabelOffset, rowRect.y + 5f, rowRect.width - TaskLabelOffset - 5f, 25f);
            Widgets.Label(labelRect, questDef.LabelCap);

            // 任务描述（自动换行，占满剩余行高，确保完整显示）
            if (!string.IsNullOrEmpty(questDef.description))
            {
                Rect descRect = new(rowRect.x + TaskLabelOffset, rowRect.y + 30f,
                    rowRect.width - TaskLabelOffset - 5f, rowRect.height - 35f);
                using (QingUI.WithColor(Color.grey))
                {
                    Widgets.Label(descRect, questDef.description);
                }
            }
        }
    }
}

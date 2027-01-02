using System.Collections.Generic;
using System.Linq;
using QING_Traits.EventSystem;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>绘制原版事件和模组事件列表，并处理自定义事件的标签选择。</summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 绘制游戏事件列表（按来源Mod分组展示，学习自 Vanilla Events Expanded）
        /// 包含：原版事件系统（IncidentDef）+ 本Mod自定义事件框架（QING_EventDef）
        /// </summary>
        private void DoGameEventsSettings(Rect inRect)
        {
            var allModEvents = Qing_ModSettings.GetAllModEvents();
            var allQingEvents = Qing_ModSettings.GetAllQingEvents();
            bool hasIncidents = allModEvents != null && allModEvents.Count > 0;
            bool hasQingEvents = allQingEvents != null && allQingEvents.Count > 0;

            if (!hasIncidents && !hasQingEvents)
            {
                Widgets.Label(inRect, "QING_Settings_Events_NoEvents".Translate());
                return;
            }

            // 计算总行高：每个事件一行 + 每个来源Mod一个分组标题 + QING事件分组标题
            const float rowHeight = 50f;
            const float headerHeight = 26f;
            float totalHeight = 0f;
            if (hasIncidents)
            {
                string lastMod = null;
                foreach (var incidentDef in allModEvents)
                {
                    string modName = incidentDef.modContentPack?.Name ?? "QING_Traits";
                    if (lastMod != modName)
                    {
                        totalHeight += headerHeight;
                        lastMod = modName;
                    }
                    totalHeight += rowHeight;
                }
            }
            if (hasQingEvents)
            {
                foreach (var qingEvent in allQingEvents)
                {
                    totalHeight += GetQingEventRowHeight(qingEvent, inRect.width - 20f) + 5f;
                }
            }

            Rect viewRect = new(0f, 0f, inRect.width - 20f, totalHeight);
            QingUIScroll.Begin(inRect, ref scrollPositionEvents, viewRect, QingUIScroll.IdGameEvents);

            float y = 0f;

            // ---- 原版事件系统（IncidentDef） ----
            if (hasIncidents)
            {
                string groupMod = null;
                foreach (var incidentDef in allModEvents)
                {
                    string modName = incidentDef.modContentPack?.Name ?? "QING_Traits";
                    if (groupMod != modName)
                    {
                        // 分组标题（来源Mod名称）
                        Rect headerRect = new(0f, y, viewRect.width, headerHeight);
                        using (QingUI.With(QingTheme.TextDim, GameFont.Tiny, TextAnchor.MiddleCenter))
                        {
                            Widgets.Label(headerRect, modName);
                        }
                        y += headerHeight;
                        groupMod = modName;
                    }

                    Rect rowRect = new(0f, y, viewRect.width, 45f);
                    DrawEventRow(rowRect, incidentDef);
                    y += rowHeight;
                }
            }

            // ---- 本Mod自定义事件框架（QING_EventDef，直接平铺，不设分组标题） ----
            if (hasQingEvents)
            {
                foreach (var qingEvent in allQingEvents)
                {
                    float qingRowHeight = GetQingEventRowHeight(qingEvent, viewRect.width);
                    Rect rowRect = new(0f, y, viewRect.width, qingRowHeight);
                    DrawQingEventRow(rowRect, qingEvent);
                    y += qingRowHeight + 5f;
                }
            }

            QingUIScroll.End();
        }

        /// <summary>
        /// 绘制单个自定义事件行（QING_EventDef，事件触发框架）
        /// 布局对齐任务列表：开关 + 标题 + 描述（描述自动换行，行高动态）
        /// 开关状态复用 EventEnabledStatus（与 IncidentDef 事件同一套开关数据）
        /// </summary>
        private void DrawQingEventRow(Rect rowRect, QING_Traits.EventSystem.QING_EventDef eventDef)
        {
            if (eventDef == null) return;

            // 背景
            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawBoxSolid(rowRect, QingTheme.RowHoverBg);
            }

            // 整行悬停说明（2026-10：每个可选项都要有说明）
            float tagsHeight = EventTagHeight(eventDef);
            TooltipHandler.TipRegion(new Rect(rowRect.x, rowRect.y, rowRect.width, rowRect.height - tagsHeight),
                "QING_Settings_Event_Tooltip".Translate());

            // 事件启用开关（自绘胶囊，2026-10 统一控件层）
            Rect switchRect = new(rowRect.x, rowRect.y + 5f, QingUIControls.ToggleW, 30f);
            bool isEnabled = Settings.IsEventEnabled(eventDef.defName);
            bool newEnabled = isEnabled;
            QingUIControls.ToggleSwitch(switchRect, ref newEnabled, eventDef.defName.GetHashCode());
            if (newEnabled != isEnabled)
            {
                Settings.SetEventEnabled(eventDef.defName, newEnabled);
            }

            // 事件名称（label 为空时回退到 defName）
            Rect labelRect = new(rowRect.x + TaskLabelOffset, rowRect.y + 5f,
                rowRect.width - TaskLabelOffset - 5f, 25f);
            string displayLabel = !eventDef.label.NullOrEmpty() ? eventDef.label : eventDef.defName;
            Widgets.Label(labelRect, displayLabel);

            if (tagsHeight > 0f)
                DrawEventTags(eventDef, new Rect(labelRect.x, rowRect.y + rowRect.height - tagsHeight,
                    labelRect.width, tagsHeight - 5f));
            if (!string.IsNullOrEmpty(eventDef.description))
            {
                Rect descRect = new(rowRect.x + TaskLabelOffset, rowRect.y + 30f,
                    rowRect.width - TaskLabelOffset - 5f, rowRect.height - 35f - tagsHeight);
                using (QingUI.WithColor(QingTheme.TextDim))
                {
                    Widgets.Label(descRect, eventDef.description);
                }
            }
        }

        /// <summary>
        /// 计算自定义事件行高度（标题区 + 自动换行后的描述高度 + 底部留白），
        /// 与任务列表 GetTaskRowHeight 保持一致，保证描述完整显示不被截断
        /// </summary>
        private float GetQingEventRowHeight(QING_Traits.EventSystem.QING_EventDef eventDef, float rowWidth)
        {
            float descWidth = rowWidth - TaskLabelOffset - 5f; // 与描述绘制宽度保持一致
            float descHeight = 0f;
            if (!string.IsNullOrEmpty(eventDef.description))
            {
                descHeight = Text.CalcHeight(eventDef.description, descWidth);
            }
            // 标题区 30 + 描述高度 + 底部留白 5，最小行高 50
            return Mathf.Max(50f, 30f + descHeight + 5f) + EventTagHeight(eventDef);
        }

        private static float EventTagHeight(QING_EventDef def) =>
            def.choiceTagRules is { Count: > 0 } && def.traitChoicesCount > 0 ? 34f : 0f;

        private void DrawEventTags(QING_EventDef def, Rect rect)
        {
            string[] slots = Qing_EventTraitChoicesHelper.ResolveSlots(def, null);
            bool dynamicTags = def.choiceTagRules.Any(r => !string.IsNullOrEmpty(r?.context));
            float width = (rect.width - 90f) / slots.Length;
            var overrides = Settings.EventTagSlots;
            for (int i = 0; i < slots.Length; i++)
            {
                string key = Qing_EventTraitChoicesHelper.SlotKey(def, i);
                Rect button = new(rect.x + width * i, rect.y, width - 4f, rect.height);
                bool custom = overrides.TryGetValue(key, out string saved) && !saved.NullOrEmpty()
                    && TraitPool.TraitPoolRegistry.GetTagDef(saved) != null;
                string label = !custom && dynamicTags ? "QING_EventTags_Auto".Translate().ToString()
                    : TraitPool.TraitPoolUtility.GetTagLabel(slots[i]);
                if (Mouse.IsOver(button))
                {
                    string tip = "QING_EventTags_Help".Translate(label).ToString();
                    if (!custom && dynamicTags)
                    {
                        foreach (string context in def.choiceTagRules.Select(r => r?.context).Distinct())
                        {
                            string source = context switch
                            {
                                null or "" => "QING_EventTags_Other".Translate().ToString(),
                                "MechCluster" => "QING_EventTags_Mech".Translate().ToString(),
                                "InsectHive" => "QING_EventTags_Hive".Translate().ToString(),
                                _ => DefDatabase<InspirationDef>.GetNamedSilentFail(context)?.label ?? context
                            };
                            string tag = Qing_EventTraitChoicesHelper.ResolveSlots(def, context)[i];
                            tip += $"\n{source} → {TraitPool.TraitPoolUtility.GetTagLabel(tag)}";
                        }
                    }
                    TooltipHandler.TipRegion(button, tip);
                }
                if (!QingUIControls.Button(button, $"{i + 1} · {label}")) continue;
                List<FloatMenuOption> options = [
                    new FloatMenuOption("QING_EventTags_Default".Translate(), () => overrides.Remove(key))
                ];
                foreach (var tag in TraitPool.TraitPoolRegistry.GetAllTagsSorted())
                {
                    string name = tag.defName;
                    if (TraitPool.TraitPoolUtility.IsPoolEnabled(TraitPool.TraitPoolUtility.MakeTagPoolKey(name)))
                        options.Add(new FloatMenuOption(TraitPool.TraitPoolUtility.GetTagLabel(name), () => overrides[key] = name));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            if (QingUIControls.Button(new Rect(rect.x + rect.width - 90f, rect.y, 90f, rect.height),
                "QING_EventTags_Reset".Translate()))
                for (int i = 0; i < slots.Length; i++)
                    overrides.Remove(Qing_EventTraitChoicesHelper.SlotKey(def, i));
        }

        /// <summary>
        /// 绘制单个事件行
        /// </summary>
        private void DrawEventRow(Rect rowRect, IncidentDef incidentDef)
        {
            // 背景
            if (Mouse.IsOver(rowRect))
            {
                Widgets.DrawBoxSolid(rowRect, QingTheme.RowHoverBg);
            }

            // 整行悬停说明（2026-10：每个可选项都要有说明）
            TooltipHandler.TipRegion(rowRect, "QING_Settings_Event_Tooltip".Translate());

            // 事件启用开关（自绘胶囊，2026-10 统一控件层）
            Rect switchRect = new(rowRect.x, rowRect.y + 5f, QingUIControls.ToggleW, 30f);
            bool isEnabled = Settings.IsEventEnabled(incidentDef.defName);
            bool newEnabled = isEnabled;
            QingUIControls.ToggleSwitch(switchRect, ref newEnabled, incidentDef.defName.GetHashCode());
            if (newEnabled != isEnabled)
            {
                Settings.SetEventEnabled(incidentDef.defName, newEnabled);
            }

            // 事件名称
            Rect labelRect = new(rowRect.x + TaskLabelOffset, rowRect.y + 5f,
                rowRect.width - TaskLabelOffset - 5f, 25f);
            Widgets.Label(labelRect, incidentDef.LabelCap);

            // 事件描述
            if (!string.IsNullOrEmpty(incidentDef.description))
            {
                Rect descRect = new(rowRect.x + TaskLabelOffset, rowRect.y + 28f,
                    rowRect.width - TaskLabelOffset - 5f, 15f);
                using (QingUI.WithColor(QingTheme.TextDim))
                {
                    Widgets.Label(descRect, incidentDef.description);
                }
            }
        }
    }
}

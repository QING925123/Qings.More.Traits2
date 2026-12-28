using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits;

internal sealed partial class Window_AdventurerJournal
{
    private sealed record Row(string label, string tip, string value, string change, Color color, AbilityDef skill = null);
    private readonly List<Row> rows = [];
    private int shown = -1, baseline = -1;

    // 预览时同时比较失去与新增的项目。只在切换称号时格式化属性。
    private void BuildRows(AdventurerStage actual, AdventurerStage preview)
    {
        rows.Clear();
        void Add(string label, string tip, float from, float to, Func<float, string> format, bool lower = false)
        {
            float delta = to - from;
            string change = Math.Abs(delta) < 0.00001f ? "" : format(delta);
            rows.Add(new Row(label, tip, format(to), change, (delta < 0) == lower ? Jade : Red));
        }
        foreach (bool factor in new[] { false, true })
        {
            var before = factor ? actual.statFactors : actual.statOffsets;
            var after = factor ? preview.statFactors : preview.statOffsets;
            var stats = new HashSet<StatDef>();
            foreach (var m in after ?? []) if (m.stat != null) stats.Add(m.stat);
            foreach (var m in before ?? []) if (m.stat != null) stats.Add(m.stat);
            foreach (var stat in stats)
            {
                float neutral = factor ? 1 : 0;
                float from = before?.Find(m => m.stat == stat)?.value ?? neutral;
                float to = after?.Find(m => m.stat == stat)?.value ?? neutral;
                bool lower = stat.defName is "IncomingDamageFactor" or "RestFallRateFactor" or
                    "JoyFallRateFactor" or "QING_SkillForgetRateFactor" or "MentalBreakThreshold";
                if (!factor)
                    Add(stat.LabelCap.ToString(), stat.description, from, to,
                        x => stat.ValueToString(x, ToStringNumberSense.Offset), lower);
                else AddFactor(stat.LabelCap.ToString(), stat.description, from, to, lower);
            }
        }
        var capacities = new HashSet<PawnCapacityDef>();
        foreach (var mod in preview.capMods ?? []) capacities.Add(mod.capacity);
        foreach (var mod in actual.capMods ?? []) capacities.Add(mod.capacity);
        foreach (var cap in capacities)
        {
            if (cap == null) continue;
            Add(cap.LabelCap.ToString(), cap.description, actual.capMods?.Find(m => m.capacity == cap)?.offset ?? 0,
                preview.capMods?.Find(m => m.capacity == cap)?.offset ?? 0, x => x.ToString("+0.#%;-0.#%;0%"));
        }
        if (actual.hungerRateFactor != 1 || preview.hungerRateFactor != 1)
            AddFactor(T("Hunger"), null, actual.hungerRateFactor, preview.hungerRateFactor, true);
        if (rows.Count == 0) rows.Add(new Row(T("None"), null, "", "", Muted));

        void AddFactor(string label, string tip, float from, float to, bool lower)
        {
            rows.Add(new Row(label, tip, "×" + to.ToString("0.##"),
                from == to ? "" : (to - from).ToString("+0.##;-0.##;0"), (to < from) == lower ? Jade : Red));
        }
        foreach (var skill in preview.unlocked)
            rows.Add(new Row(skill.LabelCap.ToString(), skill.description,
                preview.rankOnlyAbilities?.Contains(skill) == true ? T("Only") : "", actual.unlocked.Contains(skill) ? "" : "+", Jade, skill));
        foreach (var skill in actual.unlocked)
            if (!preview.unlocked.Contains(skill))
                rows.Add(new Row(skill.LabelCap.ToString(), skill.description, T("Lost"), "−", Red, skill));
    }

    private void DrawDetails(Rect area, int current)
    {
        var rank = ranks[selected];
        if (shown != selected || baseline != current)
        {
            BuildRows(ranks[current], rank);
            shown = selected;
            baseline = current;
        }
        Widgets.DrawBoxSolid(area, Panel);
        area = area.ContractedBy(10);
        float w = area.width - 18;
        float story = Text.CalcHeight(rank.description, w) + 10;
        bool hasSkills = rows[^1].skill != null;
        var canvas = new Rect(0, 0, w, 66 + story + rows.Count * 31 + (hasSkills ? 32 : 0));
        Widgets.BeginScrollView(area, ref rightScroll, canvas);
        try
        {
            Line(new Rect(0, 0, w, 30), rank.label + "   /   " +
                T(selected == current ? "Current" : selected > current ? "Preview" : "Earned"), Gold);
            Widgets.Label(new Rect(0, 32, w, story), rank.description.Colorize(Muted));
            float y = 32 + story;
            Line(new Rect(0, y, w, 30), T("Stats") + (current == selected ? "" : "    /    " + T("Compare")), Jade);
            y += 32;
            bool skills = false;
            foreach (var row in rows)
            {
                if (row.skill != null && !skills)
                {
                    skills = true;
                    Line(new Rect(0, y, w, 30), T("Skills"), Jade);
                    y += 32;
                }
                if (row.skill?.uiIcon != null) GUI.DrawTexture(new Rect(0, y + 2, 26, 26), row.skill.uiIcon);
                float x = skills ? 32 : 0;
                Line(new Rect(x, y, w * 0.55f - x, 30), row.label, Color.white, row.label + "\n" + row.tip);
                Line(new Rect(w * 0.56f, y, w * 0.24f, 30), row.value, Muted);
                Line(new Rect(w * 0.81f, y, w * 0.19f, 30), row.change, row.color);
                y += 31;
            }
        }
        finally { Widgets.EndScrollView(); }
    }
}

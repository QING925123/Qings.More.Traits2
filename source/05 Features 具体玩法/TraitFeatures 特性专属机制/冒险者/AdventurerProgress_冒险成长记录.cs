#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

internal sealed class AdventurerHistoryEntry : IExposable
{
    internal string name = "";
    internal int ticksAbs;
    internal bool success;
    internal string? promotion;
    public void ExposeData()
    {
        Scribe_Values.Look(ref name, "name", "");
        Scribe_Values.Look(ref ticksAbs, "ticksAbs");
        Scribe_Values.Look(ref success, "success");
        Scribe_Values.Look(ref promotion, "promotion");
    }
}

/// <summary>世界存档中的个人记录。抑制期间冻结，实际失去特性时丢弃。</summary>
internal sealed class AdventurerProgress : IExposable
{
    internal Pawn? owner;
    internal int wins, losses, legacyWins;
    internal List<AdventurerHistoryEntry> history = [];
    private List<string> announced = [];

    internal void Trim(int limit)
    {
        limit = Math.Max(0, limit);
        if (history.Count > limit) history.RemoveRange(limit, history.Count - limit);
    }

    internal AdventurerStage? Record(HediffCompProperties_QuestProgress config, string name, bool success, int time)
    {
        int previous = config.RankFor(wins);
        if (success) wins++; else losses++;
        int current = config.RankFor(wins);
        var promoted = current > previous ? config.Ranks[current] : null;
        history.Insert(0, new AdventurerHistoryEntry
        {
            name = name, ticksAbs = time, success = success, promotion = promoted?.rankId
        });
        Trim(config.historyLimit);
        if (promoted == null || announced.Contains(promoted.rankId)) return null;
        announced.Add(promoted.rankId);
        return promoted;
    }

    public void ExposeData()
    {
        Scribe_References.Look(ref owner, "owner");
        Scribe_Values.Look(ref wins, "wins");
        Scribe_Values.Look(ref losses, "losses");
        Scribe_Values.Look(ref legacyWins, "legacyWins");
        Scribe_Collections.Look(ref history, "history", LookMode.Deep);
        Scribe_Collections.Look(ref announced, "announced", LookMode.Value);
        history ??= [];
        announced ??= [];
    }
}

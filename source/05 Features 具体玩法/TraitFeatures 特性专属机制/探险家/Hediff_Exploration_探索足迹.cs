using System.Collections.Generic;
using QING_Traits.History;
using Verse;

namespace QING_Traits;

/// <summary>特性扩展负责状态的增删。属性读取只返回当前角色的汇总阶段，存档只保存履历。</summary>
[StaticConstructorOnStartup]
public sealed class Hediff_Exploration : HediffWithComps
{
    static Hediff_Exploration() => GameComponent_TraitHistory.AwayChanged += OnAwayChanged;

    private static void OnAwayChanged(Pawn owner, PawnTraitHistory row, Map map)
    {
        var entry = For(owner);
        if (entry == null) return;
        if (map == null) entry.Restore(row.Away);
        else entry.Discover(row, map);
    }

    private HediffStage stage = new();
    private readonly HashSet<string> unlocked = [];
    private float mass;
    // 远行负重经 MassUtility 单独读取，须和普通属性一样受静默场约束。
    internal float ExtraMass => mass > 0 && !TraitSilence.Suppresses(this) ? mass : 0;
    private List<ExplorationReward> available;
    internal List<ExplorationReward> Rules => available ?? def.GetModExtension<ExplorationRules>().rewards;
    internal List<ExplorationReward> Ranks => def.GetModExtension<ExplorationRules>().ranks;
    internal int EarnedCount => unlocked.Count;
    internal bool HasRank(ExplorationReward rank) => EarnedCount >= rank.RequiredInsights(Rules.Count);
    internal bool WorldWanderer => legendary && !TraitSilence.Suppresses(this);
    private bool legendary;

    internal PawnTraitHistory History => GameComponent_TraitHistory.Instance?.FindPerson(pawn);
    internal bool Has(ExplorationReward reward) => unlocked.Contains(reward.id);
    private static readonly CachedTexture JournalIcon = new("UI/Commands/ExplorerJournal");

    // 保留其他组件提供的命令。只给单选的本人提供手记，避免多人选择时合并按钮、打开错误履历。
    public override IEnumerable<Gizmo> GetGizmos()
    {
        if (comps != null)
            foreach (var command in base.GetGizmos()) yield return command;
        if (Find.Selector.SingleSelectedThing != pawn || pawn.Dead || pawn.Destroyed || !pawn.IsColonist ||
            For(pawn) != this || !QING_TraitCache.HasTrait(pawn, "QING_TXJ") || TraitSilence.Suppresses(this)) yield break;
        yield return new Command_Action
        {
            defaultLabel = "QING_Explorer_Journal".Translate(),
            defaultDesc = "QING_Explorer_Open".Translate(),
            icon = JournalIcon.Texture,
            action = OpenJournal
        };
    }

    internal void OpenJournal()
    {
        if (For(pawn) == this) Find.WindowStack.Add(new Window_ExplorationJournal(this));
    }
    public override HediffStage CurStage => stage;
    public override string LabelInBrackets => $"{unlocked.Count}/{Rules.Count}  ▶";
    public override string TipStringExtra => "QING_Explorer_Open".Translate().ToString() +
        (ExtraMass > 0 ? "\n" + "QING_Explorer_Mass".Translate(ExtraMass.ToStringMass()).ToString() : "");

    internal static Hediff_Exploration For(Pawn owner) =>
        QING_TraitsDefOf.QING_Hediff_Exploration is { } def
            ? owner?.health?.hediffSet?.GetFirstHediffOfDef(def) as Hediff_Exploration : null;

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        Restore(History?.Away);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (Scribe.mode == LoadSaveMode.PostLoadInit) Restore(History?.Away);
    }

    // 后天获得、重新获得和读档只回放集合，不能把当前地点算成旧奖励的来源。
    private void Restore(Footprints seen)
    {
        unlocked.Clear();
        // 基础游戏只有五种地块特征。保留旧档已达成的里程碑，隐藏当前加载组合无法达到的目标。
        var all = def.GetModExtension<ExplorationRules>().rewards;
        available = all;
        foreach (var rule in all)
        {
            if (rule.kind != ExplorationKind.Mutators || rule.threshold <= DefDatabase<RimWorld.TileMutatorDef>.DefCount ||
                rule.Progress(seen) >= rule.threshold) continue;
            if (available == all) available = new List<ExplorationReward>(all);
            available.Remove(rule);
        }
        if (seen != null)
            foreach (var rule in Rules)
                if (rule.Progress(seen) >= rule.threshold) unlocked.Add(rule.id);
        Rebuild();
    }

    private void Discover(PawnTraitHistory row, Map map)
    {
        if (unlocked.Count == Rules.Count) return;
        int before = unlocked.Count;
        foreach (var rule in Rules)
        {
            if (Has(rule) || rule.Progress(row.Away) < rule.threshold) continue;
            unlocked.Add(rule.id);
            var tile = map.Tile;
            bool onWorld = !map.IsPocketMap && tile.Valid;
            (row.Origins ??= new()).TryAdd(rule.id, new ExplorationOrigin
            {
                mapId = map.uniqueID, ticks = Find.TickManager.TicksAbs,
                place = map.Parent?.LabelCap.ToString() ?? "", biome = map.Biome?.defName ?? "",
                tile = onWorld ? tile.tileId : -1, layer = onWorld ? tile.Layer.LayerID : -1
            });
        }
        if (before == unlocked.Count) return;
        Rebuild();
        pawn.health.Notify_HediffChanged(this);
    }

    private void Rebuild()
    {
        var next = new HediffStage { statFactors = [], statOffsets = [] };
        mass = 0;
        foreach (var rule in Rules)
        {
            if (!Has(rule)) continue;
            rule.Apply(next);
            mass += rule.mass;
        }
        // 称号由履历派生，重获特性和读档时重新计算，不写入心得集合。
        legendary = false;
        foreach (var rank in Ranks)
        {
            if (!HasRank(rank)) continue;
            rank.Apply(next);
            mass += rank.mass;
            if (rank.id == "Legend") legendary = true;
        }
        stage = next;
    }
}

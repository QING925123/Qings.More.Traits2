#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers;

/// <summary>各入口共用一份只读规则。参数表随 Def 释放，不持有角色或存档。</summary>
internal static class CheckerParameterFactory
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        List<QING_CheckerParameter>, Dictionary<(string, bool), RuleChecker?>> shared = new();

    internal static bool Handles(string? id) =>
        id is "PawnRecord" or "PawnMultiHediff" or "PawnGene" or "ResearchProgress"
            or "PawnAbility" or "PawnColonyGene" or "ColonyBuilding"
            or "PawnExploration" or "PawnAnimalBond" or "QuestHistory";

    internal static RuleChecker? Create(string id, List<QING_CheckerParameter>? parameters, bool mixed)
    {
        if (parameters == null) return MissingParameters(id);
        var cache = shared.GetOrCreateValue(parameters);
        lock (cache)
        {
            if (!cache.TryGetValue((id, mixed), out var checker))
                cache[(id, mixed)] = checker = Parse(id, parameters, mixed);
            return checker;
        }
    }

    // 参数缺失属于配置错误。动态触发和提示框可能反复请求同一个 ID，避免反复抛异常或拼日志。
    private static readonly HashSet<string> warnedMissing = new(StringComparer.Ordinal);
    private static RuleChecker? MissingParameters(string id)
    {
        lock (warnedMissing)
            if (!warnedMissing.Add(id)) return null;
        string message = $"[QING 条件检测] {id}: 缺少参数";
        LogUtil.WarningOnce(message, message.GetHashCode());
        return null;
    }

    // 独立 Def 可能有不同的过滤和冷却，不能与内联规则共用检测器。
    internal static RuleChecker? Parse(string id, List<QING_CheckerParameter>? parameters, bool mixed)
    {
        if (parameters == null || parameters.Count == 0) return MissingParameters(id);
        try
        {
            var args = new RuleArgs(id, parameters, mixed);
            RuleChecker checker = id switch
            {
                "PawnExploration" => new PawnExplorationChecker(args),
                "QuestHistory" => new QuestHistoryChecker(args),
                "PawnAnimalBond" => new PawnAnimalBondChecker(args),
                "PawnAbility" => new PawnAbilityChecker(args),
                "PawnColonyGene" => new PawnColonyGeneChecker(args),
                "ColonyBuilding" => new ColonyBuildingChecker(args),
                "PawnRecord" => new PawnRecordChecker(args),
                "PawnMultiHediff" => new PawnMultiHediffChecker(args),
                "PawnGene" => new PawnGeneChecker(args),
                "ResearchProgress" => new ResearchProgressChecker(args),
                _ => throw new ArgumentException(id)
            };
            args.EnsureConsumed();
            return checker;
        }
        catch (ArgumentException e)
        {
            string message = $"[QING 条件检测] {id}: {e.Message}";
            LogUtil.WarningOnce(message, message.GetHashCode());
            return null;
        }
    }
}

/// <summary>一个解析实例只对应一份配置，短键避免每次命中缓存都散列整段 XML。</summary>
internal abstract class RuleChecker(string id) : ConfigurableConditionChecker, ICheckerProgress
{
    public virtual void CollectProgress(Pawn pawn, List<CheckerProgress> output) { }

    private static long nextId;
    private readonly string key = id + "#" + System.Threading.Interlocked.Increment(ref nextId);
    public override string CheckerId => def?.defName ?? id;
    public override int CooldownTicks => def?.cooldownTicks ?? 0;
    public override string GetCacheKey() => key;
}

internal readonly record struct RuleRange(float Min, float Max)
{
    internal bool Includes(float value) => value >= Min && value <= Max;
}

/// <summary>只在配置阶段使用。多检测器共用列表时强制用 ID 限定参数归属。</summary>
internal sealed class RuleArgs
{
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);

    internal RuleArgs(string id, List<QING_CheckerParameter>? parameters, bool mixed)
    {
        if (parameters == null) throw new ArgumentException("缺少参数");
        foreach (var item in parameters)
        {
            string name = item?.key?.Trim() ?? "";
            if (name.StartsWith(id + ".", StringComparison.Ordinal)) name = name[(id.Length + 1)..];
            else if (mixed) continue;
            string value = item?.value?.Trim() ?? "";
            if (name.Length == 0 || value.Length == 0 || !values.TryAdd(name, value))
                throw new ArgumentException($"空参数或重复参数 {name}");
        }
        if (values.Count == 0) throw new ArgumentException($"缺少参数，组合时使用 {id}.参数名");
    }

    internal void EnsureConsumed()
    {
        foreach (string name in values.Keys) throw new ArgumentException($"未知或不适用参数 {name}");
    }

    internal bool Has(string name) => values.ContainsKey(name);
    internal string Take(string name, string fallback) => values.Remove(name, out var v) ? v : fallback;

    internal T Choice<T>(string name, T fallback) where T : struct, Enum
    {
        string value = Take(name, fallback.ToString());
        foreach (var option in Enum.GetValues<T>())
            if (option.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)) return option;
        throw new ArgumentException($"{name} 取值无效 {value}");
    }

    internal bool Flag(string name) => bool.TryParse(Take(name, "false"), out bool flag)
        ? flag : throw new ArgumentException($"{name} 需要 true/false");

    internal int Count(string name, int fallback, int min = 0)
    {
        if (!values.Remove(name, out var raw)) return fallback;
        if (!int.TryParse(raw, out int n) || n < min) throw new ArgumentException($"{name} 数量无效");
        return n;
    }

    internal (int Min, int Max) Counts(string prefix = "", int initial = 1)
    {
        int min = Count(prefix + "minCount", Has(prefix + "maxCount") ? 0 : initial);
        int max = Count(prefix + "maxCount", int.MaxValue);
        if (min > max) throw new ArgumentException(prefix + "数量区间无效");
        return (min, max);
    }

    private float Number(string name, float fallback)
    {
        if (!values.Remove(name, out var raw)) return fallback;
        if (!float.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float n) || !float.IsFinite(n))
            throw new ArgumentException($"{name} 数值无效");
        return n;
    }

    internal RuleRange Range(string suffix, float low, float high, string prefix = "")
    {
        float min = Number(prefix + "min" + suffix, low);
        float max = Number(prefix + "max" + suffix, high);
        if (min > max) throw new ArgumentException(prefix + suffix + " 区间无效");
        return new(min, max);
    }

    internal T[] Defs<T>(string name, bool optional = false) where T : Def
    {
        if (optional && !Has(name)) return [];
        var names = Take(name, "").Split(',', StringSplitOptions.TrimEntries);
        var defs = new T[names.Length];
        HashSet<T> seen = [];
        for (int i = 0; i < names.Length; i++)
        {
            var d = names[i].Length == 0 ? null : DefDatabase<T>.GetNamedSilentFail(names[i]);
            if (d == null || !seen.Add(d)) throw new ArgumentException($"{name} 缺失、重复或找不到 {names[i]}");
            defs[i] = d;
        }
        return defs;
    }

    internal bool IsTotalCount()
    {
        if (!values.TryGetValue("mode", out var mode) ||
            !mode.Equals("TotalCount", StringComparison.OrdinalIgnoreCase)) return false;
        values.Remove("mode");
        return true;
    }

    internal int Required(int length)
    {
        if (length < 1) throw new ArgumentException("目标为空");
        var mode = Choice("mode", RuleMatchMode.All);
        int n = mode switch
        {
            RuleMatchMode.All => length,
            RuleMatchMode.Any => 1,
            RuleMatchMode.None => 0,
            _ => Count("atLeast", 0, 1)
        };
        if (n > length || (n == 0 && mode == RuleMatchMode.AtLeast)) throw new ArgumentException("atLeast 超出目标数量");
        return n;
    }

    private enum RuleMatchMode { All, Any, None, AtLeast }
}

/// <summary>每份规则按地图或存档弱键持有。版本变化立即重算，未收到通知的变动最多复用 59 刻。</summary>
internal struct RuleSnapshotStamp
{
    private bool ready;
    private int tick, revision, checkedHomesAt;
    private List<int>? homes;

    internal bool Fresh(int now, int version, bool homeMaps = false, bool live = false)
    {
        if (!ready || revision != version || (uint)(now - tick) >= (live ? 1u : 60u)) return false;
        if (!homeMaps || checkedHomesAt == now) return true;
        // 撤离基地未必会改变建筑列表。每刻首次读取核对基地编号，不持有已卸载的地图。
        int n = 0;
        var maps = Find.Maps;
        for (int i = 0; i < maps.Count; i++)
            if (maps[i].IsPlayerHome && (n >= homes!.Count || homes[n++] != maps[i].uniqueID)) return false;
        if (n != homes!.Count) return false;
        checkedHomesAt = now;
        return true;
    }

    internal void Mark(int now, int version, bool homeMaps = false)
    {
        if (homeMaps)
        {
            (homes ??= []).Clear();
            var maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
                if (maps[i].IsPlayerHome) homes.Add(maps[i].uniqueID);
        }
        tick = checkedHomesAt = now;
        revision = version;
        ready = true;
    }
}

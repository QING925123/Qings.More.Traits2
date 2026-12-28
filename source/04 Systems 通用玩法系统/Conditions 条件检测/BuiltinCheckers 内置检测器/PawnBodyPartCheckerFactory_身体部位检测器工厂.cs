#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Verse;

namespace QING_Traits.ConditionCheckers;

internal static class PawnBodyPartCheckerFactory
{
    private const string Id = "PawnBodyPart";
    internal static bool Handles(string? id) => id == Id || id?.StartsWith(Id + "_", StringComparison.Ordinal) == true;

    internal static void Warn(string id, string reason)
    {
        string message = $"[QING 条件检测] {id}: {reason}";
        LogUtil.WarningOnce(message, message.GetHashCode());
    }

    // 独立 Def 在 PostLoad 时只解析参数，待交叉引用完成后再查 DefDatabase。
    internal static PawnBodyPartChecker? Create(string id, List<QING_CheckerParameter>? parameters,
        bool defer = false, bool mixed = false)
    {
        try
        {
            var checker = new PawnBodyPartChecker();
            bool suffix = id != Id;
            if (suffix) checker.Mode = ParseMode(id[(Id.Length + 1)..]);
            if (parameters != null)
            {
                // 同组的其他检测器也可能声明 mode、minCount 等。使用带前缀的身体参数后，
                // 未带前缀的参数归其他检测器所有，防止两个检测器互相覆盖。
                bool scoped = mixed && parameters.Exists(p =>
                    p?.key?.Trim().StartsWith(Id + ".", StringComparison.Ordinal) == true ||
                    p?.key?.Trim().StartsWith(Id + "_", StringComparison.Ordinal) == true);
                HashSet<string> keys = new(StringComparer.OrdinalIgnoreCase);
                foreach (var param in parameters)
                {
                    string key = param?.key?.Trim() ?? "";
                    int dot = key.IndexOf('.');
                    if (dot >= 0)
                    {
                        string scope = key[..dot];
                        if (scope != id && scope != Id)
                        {
                            if (mixed) continue;
                            throw new FormatException(key);
                        }
                        key = key[(dot + 1)..];
                    }
                    else if (scoped || (mixed && suffix && key.Equals("mode", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    string value = param?.value?.Trim() ?? "";
                    if (key.Length == 0 || value.Length == 0) throw new FormatException($"空参数 {key}");
                    if (!keys.Add(key)) throw new FormatException($"重复参数 {key}");
                    switch (key.ToLowerInvariant())
                    {
                        case "mode":
                            var mode = ParseMode(value);
                            if (suffix && mode != checker.Mode) throw new FormatException("模式冲突");
                            checker.Mode = mode;
                            break;
                        case "targetbodypartdef":
                        case "targetbodypartdefnames":
                            if (checker.TargetBodyPartDefNames != null) throw new FormatException(key);
                            checker.TargetBodyPartDefNames = Names(value);
                            break;
                        case "prostheticdef":
                        case "prostheticdefnames":
                            if (checker.ProstheticDefNames != null) throw new FormatException(key);
                            checker.ProstheticDefNames = Names(value);
                            break;
                        case "targethedifftype":
                        case "targethedifftypedefnames":
                            if (checker.TargetHediffTypeDefNames != null) throw new FormatException(key);
                            checker.TargetHediffTypeDefNames = Names(value);
                            break;
                        case "mininjuryseverity": checker.MinInjurySeverity = float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture); break;
                        case "maxinjuryseverity": checker.MaxInjurySeverity = float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture); break;
                        case "permanentonly": checker.PermanentOnly = bool.Parse(value); break;
                        case "requireallparts": checker.RequireAllParts = bool.Parse(value); break;
                        case "mincount": checker.MinCount = int.Parse(value, CultureInfo.InvariantCulture); break;
                        case "maxcount": checker.MaxCount = int.Parse(value, CultureInfo.InvariantCulture); break;
                        case "minhealthpercentage": checker.MinHealthPercentage = float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture); break;
                        case "maxhealthpercentage": checker.MaxHealthPercentage = float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture); break;
                        case "includechildparts": checker.IncludeChildParts = bool.Parse(value); break;
                        case "includeimplants": checker.IncludeImplants = bool.Parse(value); break;
                        case "naturalonly": checker.NaturalOnly = bool.Parse(value); break;
                        case "freshonly": checker.FreshOnly = bool.Parse(value); break;
                        case "countdistinctparts": checker.CountDistinctParts = bool.Parse(value); break;
                        case "countmissingrootsonly": checker.CountMissingRootsOnly = bool.Parse(value); break;
                        default:
                            if (!mixed || dot >= 0) throw new FormatException($"未知参数 {key}");
                            break;
                    }
                }
            }
            return defer || checker.Prepare() ? checker : null;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            Warn(id, ex.Message);
            return null;
        }
    }

    private static List<string> Names(string value) => [.. value.Split(',', StringSplitOptions.TrimEntries)];

    private static BodyPartCheckMode ParseMode(string name)
    {
        if (name.Length > 0 && char.IsLetter(name[0]) &&
            Enum.TryParse<BodyPartCheckMode>(name, true, out var mode) && Enum.IsDefined(mode)) return mode;
        throw new FormatException($"未知身体检测模式 {name}");
    }
}

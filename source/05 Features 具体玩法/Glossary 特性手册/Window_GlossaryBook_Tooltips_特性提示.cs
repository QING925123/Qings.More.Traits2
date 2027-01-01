using System;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>缓存和生成特性完整提示，处理占位角色与冲突标签。</summary>
    public partial class Window_GlossaryBook
    {
        private bool traitTooltipCacheHasGameContext;
        private int unlockTagRevision;

        /// <summary>
        /// 获取特性完整 tooltip（带缓存）。
        /// 由 TooltipHandler 的惰性取词器调用 —— 鼠标不悬停就不会进这里。
        /// </summary>
        private string GetTraitFullTooltip(TraitDef def, TraitDegreeData data, string modName)
        {
            // 防御：Def 可能因模组重载而失效，此时不缓存，直接走兜底文案
            if (def == null || data == null)
            {
                return BuildFallbackGlossaryDescription(def, data, modName);
            }

            // 在查缓存前切换提示模式，避免跨环境复用同一特性等级的旧说明。
            bool hasGameContext = Qing_Mod.CanBuildPawnTraitTip;
            if (traitTooltipCacheHasGameContext != hasGameContext || unlockTagRevision != TraitCompatTagInjector.Revision)
            {
                traitTooltipCache.Clear();
                traitTooltipCacheHasGameContext = hasGameContext;
                unlockTagRevision = TraitCompatTagInjector.Revision;
            }

            var key = (def, data.degree, modName ?? "");
            if (traitTooltipCache.TryGetValue(key, out string cached))
            {
                return cached;
            }

            string result = hasGameContext
                ? BuildTraitFullTooltip(def, data, modName)
                : BuildFallbackGlossaryDescription(def, data, modName);

            // 简单容量控制：到达上限先整体清空（模组重载 Def 后旧条目也会因此失效）
            if (traitTooltipCache.Count >= TraitTooltipCacheLimit)
            {
                traitTooltipCache.Clear();
            }

            traitTooltipCache[key] = result;
            return result;
        }

        /// <summary>
        /// 实际构建逻辑（原 GetTraitFullTooltip 的方法体，仅在缓存未命中时执行）。
        /// </summary>
        private string BuildTraitFullTooltip(TraitDef def, TraitDegreeData data, string modName)
        {
            try
            {
                Pawn pawn = GetTooltipPlaceholderPawn();
                Trait trait = new(def, data.degree, false);
                string tip = trait.TipString(pawn);
                if (!string.IsNullOrEmpty(tip) && tip.Trim().Length >= 10)
                {
                    tip = FormatGlossaryDescription(tip);
                    System.Text.StringBuilder sb = new();
                    sb.Append(tip).Append(TraitMechanismExtension.Preview(def, data));
                    if (def.conflictingTraits?.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine();
                        sb.AppendLine("QING_Glossary_Tip_ConflictingTraits".Translate().Colorize(Color.yellow));
                        var labels = def.conflictingTraits.Where(c => c != null).Select(GetConflictTraitLabel).Where(l => !string.IsNullOrEmpty(l));
                        sb.AppendLine($"  - {string.Join("QING_Settings_ListSeparator".Translate().ToString(), labels)}");
                    }
                    sb.AppendLine();
                    sb.AppendLine($"<color=#888888>{"QING_Glossary_Tip_Source".Translate()}: {modName} | {def.defName}</color>");
                    return sb.ToString();
                }
            }
            catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
            return BuildFallbackGlossaryDescription(def, data, modName);
        }

        private static string BuildFallbackGlossaryDescription(TraitDef def, TraitDegreeData data, string modName)
        {
            // 防御：Def 或等级数据缺失时（模组重载 Def 导致引用失效等）不要往下走，
            // 否则 data.description / def.forcedPassions / def.disabledWorkTags 会抛 NullReferenceException
            if (def == null || data == null)
            {
                return def?.description ?? data?.description ?? "";
            }

            System.Text.StringBuilder sb = new();
            string desc = data.description ?? def.description ?? "";
            sb.Append(FormatGlossaryDescription(desc)).Append(TraitMechanismExtension.Preview(def, data));
            Qing_Mod.AppendStaticTraitEffects(sb, def, data);

            bool hasStats = data.skillGains.Count > 0 ||
                            (data.statOffsets != null && data.statOffsets.Count > 0) ||
                            (data.statFactors != null && data.statFactors.Count > 0) ||
                            !Mathf.Approximately(data.hungerRateFactor, 1f) ||
                            !Mathf.Approximately(data.painFactor, 1f);
            if (hasStats) { sb.AppendLine(); sb.AppendLine(); }

            foreach (var sg in data.skillGains)
                sb.AppendLine($"  · {sg.skill.LabelCap}: <color={(sg.amount > 0 ? "#00FF00" : "#FF0000")}>{sg.amount.ToStringWithSign()}</color>");

            if (data.statOffsets != null)
                foreach (var off in data.statOffsets)
                    sb.AppendLine($"  · {off.stat.LabelCap}: <color={(off.ValueToStringAsOffset.StartsWith("+") ? "#00FF00" : "#FF0000")}>{off.ValueToStringAsOffset}</color>");

            if (data.statFactors != null)
                foreach (var fac in data.statFactors)
                    sb.AppendLine($"  · {fac.stat.LabelCap}: <color={(fac.ToStringAsFactor.Contains("+") ? "#00FF00" : "#FF0000")}>{fac.ToStringAsFactor}</color>");

            if (!Mathf.Approximately(data.hungerRateFactor, 1f))
                sb.AppendLine($"  · {"HungerRate".Translate().CapitalizeFirst()}: <color={(data.hungerRateFactor < 1f ? "#00FF00" : "#FF0000")}>{data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}</color>");
            if (!Mathf.Approximately(data.painFactor, 1f))
                sb.AppendLine($"  · {"Pain".Translate().CapitalizeFirst()}: <color={(data.painFactor < 1f ? "#00FF00" : "#FF0000")}>{data.painFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor)}</color>");

            if (def.forcedPassions?.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_ForcedPassions".Translate().Colorize(Color.yellow));
                foreach (var s in def.forcedPassions) sb.AppendLine($"  - {s.LabelCap}");
            }
            if (def.disabledWorkTags != WorkTags.None)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_DisabledWork".Translate().Colorize(Color.yellow));
                foreach (WorkTags tag in Enum.GetValues(typeof(WorkTags)))
                    if (tag != WorkTags.None && def.disabledWorkTags.HasFlag(tag))
                        sb.AppendLine($"  - {("WorkTag_" + tag).Translate()}");
            }
            var imm = def.GetModExtension<TraitHediffImmunityExtension>();
            if (imm?.immuneHediffs?.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_ImmuneHediffs".Translate().Colorize(Color.yellow));
                sb.AppendLine($"  - {string.Join("QING_Settings_ListSeparator".Translate().ToString(), imm.immuneHediffs.Where(h => h != null).Select(h => h.LabelCap))}");
            }
            if (def.conflictingTraits?.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("QING_Glossary_Tip_ConflictingTraits".Translate().Colorize(Color.yellow));
                var labels = def.conflictingTraits.Where(c => c != null).Select(GetConflictTraitLabel).Where(l => !string.IsNullOrEmpty(l));
                sb.AppendLine($"  - {string.Join("QING_Settings_ListSeparator".Translate().ToString(), labels)}");
            }
            string tip = Qing_Mod.AppendTagLine(sb.ToString().TrimEnd(), def);
            return tip + $"\n\n<color=#888888>{"QING_Glossary_Tip_Source".Translate()}: {modName} | {def.defName}</color>";
        }

        /// <summary>
        /// 获取 tooltip 占位 Pawn：统一走 Qing_Mod.CreateTemporaryPawn()（内部已缓存）。
        /// 本窗口不再自己构造 Pawn —— 1.7 的原版链路一变，只需改工厂一处。
        /// 只在 UI 线程的 tooltip 取词路径上调用，无需加锁。
        /// </summary>
        private Pawn GetTooltipPlaceholderPawn() => Qing_Mod.CreateTemporaryPawn();

        private static string FormatGlossaryDescription(string input) =>
            input?.Replace("{PAWN_nameDef}", "QING_Placeholder_PawnNameDef".Translate())
                 .Replace("{PAWN_pronoun}", "QING_Placeholder_PawnPronoun".Translate())
                 .Replace("{PAWN_possessive}", "QING_Placeholder_PawnPossessive".Translate())
                 .Replace("{PAWN_objective}", "QING_Placeholder_PawnObjective".Translate())
                 .Replace("[PAWN_nameDef]", "QING_Placeholder_PawnNameDef".Translate())
                 .Replace("[PAWN_pronoun]", "QING_Placeholder_PawnPronoun".Translate())
                 .Replace("[PAWN_possessive]", "QING_Placeholder_PawnPossessive".Translate())
                 .Replace("[PAWN_objective]", "QING_Placeholder_PawnObjective".Translate()) ?? "";

        private static string GetConflictTraitLabel(TraitDef traitDef)
        {
            if (traitDef == null) return "";
            if (traitDef.degreeDatas?.Count > 0 && !string.IsNullOrEmpty(traitDef.degreeDatas[0].LabelCap))
                return traitDef.degreeDatas[0].LabelCap;
            return !string.IsNullOrEmpty(traitDef.LabelCap) ? traitDef.LabelCap : traitDef.defName;
        }
    }
}

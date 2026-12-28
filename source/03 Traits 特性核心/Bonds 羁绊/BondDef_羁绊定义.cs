using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>
/// 羁绊是可直接存档引用的健康状态。一个档位对象同时供原版属性、组件提示和特殊效果使用。
/// </summary>
public sealed class QING_BondDef : HediffDef
{
    public List<string> bondTraits = [];
    public string singleTraitDefName = "";
    public List<BondStageConfig> levels = [];
    public List<float> displaySteps;
    public int checkIntervalTicks = 5000;
    public bool showMessage = true;
    public string highlightColor = "0,255,0";

    public QING_BondDef()
    {
        hediffClass = typeof(HediffWithComps);
        isBad = everCurableByItem = tendable = false;
    }

    // 在语言注入前建立旧路径。两个列表引用同一对象，后续交叉引用和翻译只需写入一次。
    public override void PostLoad()
    {
        stages = [];
        for (int i = 0; i < levels.Count; i++)
        {
            var level = levels[i];
            float step = displaySteps?.Count == levels.Count ? displaySteps[i]
                : levels.Count == 3 && i == 1 ? 0.6f : (float)i / System.Math.Max(1, levels.Count - 1);
            level.minSeverity = level.severity = step;
            stages.Add(level);
        }
        comps ??= [];
        comps.RemoveAll(c => c is HediffCompProperties_QING_TraitBond);
        comps.Insert(0, new HediffCompProperties_QING_TraitBond
        {
            mode = singleTraitDefName.NullOrEmpty() ? TraitBondMode.MultiTrait : TraitBondMode.SingleTrait,
            bondTraits = bondTraits, singleTraitDefName = singleTraitDefName, stages = levels,
            checkIntervalTicks = checkIntervalTicks, showMessage = showMessage, highlightColor = highlightColor
        });
        base.PostLoad();
    }

    public override void ResolveReferences()
    {
        base.ResolveReferences();
        // 复用原有的授予、抑制恢复和多来源撤销流程。可选 DLC 的成员可能未加载。
        foreach (string name in Members())
        {
            var trait = DefDatabase<TraitDef>.GetNamedSilentFail(name);
            if (trait == null) continue;
            var ext = trait.GetModExtension<TraitHediffExtension>();
            if (ext == null)
            {
                trait.modExtensions ??= [];
                ext = new TraitHediffExtension();
                trait.modExtensions.Add(ext);
            }
            ext.hediffApplications ??= [];
            if (!ext.hediffApplications.Exists(a => a.hediffDef == this))
                ext.hediffApplications.Add(new HediffApplicationConfig { hediffDef = this });
        }
    }

    private IEnumerable<string> Members() => singleTraitDefName.NullOrEmpty() ? bondTraits : [singleTraitDefName];

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors()) yield return error;
        if ((bondTraits.Count == 0) == singleTraitDefName.NullOrEmpty())
            yield return "羁绊须指定 bondTraits 或 singleTraitDefName，且只能填写一种。";
        if (new HashSet<string>(bondTraits).Count != bondTraits.Count)
            yield return "羁绊成员重复。";
        if (checkIntervalTicks <= 0 || levels.Count == 0 || levels[0].minTraitCount != 1)
            yield return "检查间隔须为正数，基础档门槛须为 1。";
        if (displaySteps != null && displaySteps.Count != levels.Count)
            yield return "显示分界数量与档数不一致。";
        for (int i = 0; i < levels.Count; i++)
        {
            var level = levels[i];
            if (i > 0 && level.minTraitCount <= levels[i - 1].minTraitCount)
                yield return $"第 {i + 1} 档人数门槛必须递增。";
            if (i == 0 ? level.minSeverity != 0 : !(level.minSeverity > 0.01f && level.minSeverity <= 1f))
                yield return $"第 {i + 1} 档显示分界无效。";
            foreach (var effect in level.effects)
                if (effect == null || !effect.Valid) yield return $"第 {i + 1} 档特殊效果配置无效。";
        }
    }
}

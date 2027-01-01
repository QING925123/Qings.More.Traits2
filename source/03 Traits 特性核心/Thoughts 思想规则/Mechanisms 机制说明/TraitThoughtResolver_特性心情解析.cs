#nullable enable
using System;
using System.Linq;
using RimWorld;
using Verse;
using static QING_Traits.TraitThoughtIndex;

namespace QING_Traits;

/// <summary>只匹配已核实的工作器。观察者和被观察者分别登记，避免把获得好感写成给出好感。</summary>
internal static class TraitThoughtResolver
{
    internal static void Bind(ThoughtDef t, Action<TraitDef?, Rule> add)
    {
        var worker = t.workerClass;
        if (worker == typeof(ThoughtWorker_SocialByTrait) &&
            t.GetModExtension<ThoughtExtension_ObservedTraits>() is { traits.Count: > 0 } social)
        {
            if (social.traits.Any(x => x == null)) return;
            foreach (var target in social.traits) add(target, new(t, Role.Incoming));
            if (t.requiredTraits != null)
                foreach (var observer in t.requiredTraits)
                    add(observer, new(t, Role.Outgoing, t.RequiresSpecificTraitsDegree ? t.requiredTraitsDegree : null));
        }
        else if (worker == typeof(ThoughtWorker_CombinedTraits) &&
                 t.GetModExtension<ThoughtExtension_CombinedTraits>() is { allOf.Count: > 0 } combo)
        {
            if (combo.allOf.Any(x => x == null)) return;
            foreach (var member in combo.allOf) add(member, new(t, Role.Combo));
        }
        else if (worker == typeof(ThoughtWorker_TraitPeers))
            add(t.GetModExtension<ThoughtExtension_TraitPeers>()?.trait, new(t, Role.Peers));
        else if (worker == typeof(ThoughtWorker_OpinionSocial))
            add(t.GetModExtension<ThoughtExtension_OpinionThreshold>()?.requiredTrait, new(t, Role.Threshold));
        else
        {
            // 仅为专属 C# 判定补充语义，数值始终读取当前阶段。事件记忆不能当作常驻评价。
            void Special(string trait, string key) =>
                add(DefDatabase<TraitDef>.GetNamedSilentFail("QING_" + trait), new(t, Role.Special, Key: key));
            if (worker == typeof(ThoughtWorker_DS_Opinion)) Special("DS", "Known");
            else if (worker == typeof(ThoughtWorker_YQ_VitalityOpinion)) Special("YQ", "Incoming");
            else if (worker == typeof(ThoughtWorker_BJ_ObsessionOpinion)) Special("BJ", "Obsession");
            else if (worker == typeof(ThoughtWorker_QING_QX_VsMechanitor) && ModsConfig.BiotechActive) Special("QX", "Mech");
            else if (worker == typeof(ThoughtWorker_MN_BigCat)) Special("MN", "CatOut");
            else if (worker == typeof(ThoughtWorker_MN_Ears)) Special("MN", "CatIn");
        }
    }
}

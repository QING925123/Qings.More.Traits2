#nullable enable
using RimWorld;
using Verse;

namespace QING_Traits;

/// <summary>按角色的最终特性集同步。延迟派发的移除事件也可能发生在重新获得之后。</summary>
[TraitWorkerFor("QING_ZHS")]
internal sealed class TraitWorker_Soulforger : TraitWorkerBase
{
    public override void OnAddTrait(Pawn pawn, Trait trait) => SoulforgerUtility.Refresh(pawn);
    public override void OnRemoveTrait(Pawn pawn, Trait trait) => SoulforgerUtility.Refresh(pawn);
    public override void OnResurrected(Pawn pawn, Trait trait) => SoulforgerUtility.Refresh(pawn);
}

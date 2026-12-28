#nullable enable
using System;
using RimWorld;
using Verse;
using GainPolicy = QING_Traits.PatchSystem.Trait.PatchManager_Trait_特性管理.TraitSet_GainTrait_Setting_Patch;

namespace QING_Traits;

internal enum TraitReplaceResult
{
    Success, InvalidConfig, InvalidPawn, SourceMissing, SourceProtected,
    TargetExists, Conflict, GainFailed, RemoveFailed, RecoveryFailed
}

internal static partial class QING_TraitRewardExecutor
{
    private static void HandleTraitReplace(in RewardExecContext ctx)
    {
        foreach (var pawn in ctx.GetTargets())
            TryReplaceTrait(pawn, ctx.Reward);
    }

    /// <summary>
    /// 按实例确认增减。两个原版方法都没有成功返回值，其他补丁也可能拒绝操作。
    /// 仅对本次新增项做补偿，不能撤销第三方在增减通知中的一次性行为。
    /// </summary>
    internal static TraitReplaceResult TryReplaceTrait(Pawn pawn, TraitRewardConfig reward)
    {
        if (reward.rewardType != TraitRewardType.TraitReplace || !reward.IsValid)
            return TraitReplaceResult.InvalidConfig;
        if (pawn?.story?.traits == null || pawn.Dead)
            return TraitReplaceResult.InvalidPawn;

        var traits = pawn.story.traits;
        var source = traits.allTraits.Find(t => t?.def == reward.sourceTraitDef && t.Degree == reward.sourceTraitDegree);
        if (source == null) return TraitReplaceResult.SourceMissing;

        // 原版移除基因特性会连带移除来源基因。剧本、种族与背景强制项也应保留。
        if (source.sourceGene != null || source.ScenForced || source.Suppressed ||
            GainPolicy.ForcedBy(pawn.story.Childhood, source) || GainPolicy.ForcedBy(pawn.story.Adulthood, source))
            return TraitReplaceResult.SourceProtected;

        var target = reward.traitDef;
        // 内部空白项只接受无暇射手的明确兑换，不能借通用奖励任意发放。
        if (TraitAvailability.IsInternal(target) &&
            !(source.def.defName == "QING_WXSS" && source.Degree == 0 &&
              target.defName == "QING_KB_SR" && reward.traitDegree == 0))
            return TraitReplaceResult.InvalidConfig;

        // 连被抑制的同名项也要检查。先加后删要求新旧两项能短暂共存。
        foreach (var other in traits.allTraits)
        {
            if (other?.def == null) continue;
            if (other.def == target) return TraitReplaceResult.TargetExists;
            if (target.ConflictsWith(other.def) || other.def.ConflictsWith(target))
                return TraitReplaceResult.Conflict;
        }

        using var batch = GameComponent_HediffExtension.BeginFullCheckBatch();
        var added = new Trait(target, reward.traitDegree);
        bool Present(Trait value) => traits.allTraits.Exists(t => ReferenceEquals(t, value));
        bool removing = false;
        try
        {
            traits.GainTrait(added);
            if (Present(added) && !added.Suppressed && Present(source))
            {
                removing = true;
                traits.RemoveTrait(source);
            }
        }
        catch (Exception ex)
        {
            // Postfix 可能在实际写入后才抛错，以下仍以实例最终状态为准。
            LogUtil.Warning($"[TraitReplace] {source.def.defName} → {target.defName} 增减异常 {ex}");
        }

        if (Present(source))
        {
            if (Present(added))
            {
                try { traits.RemoveTrait(added); }
                catch (Exception ex) { LogUtil.Warning($"[TraitReplace] 撤销新增项异常 {ex}"); }
                if (Present(added))
                {
                    LogUtil.Error($"[TraitReplace] {pawn.LabelShort} 无法撤销新增项 {target.defName}");
                    return TraitReplaceResult.RecoveryFailed;
                }
            }
            return removing ? TraitReplaceResult.RemoveFailed : TraitReplaceResult.GainFailed;
        }

        if (!Present(added) || added.Suppressed)
        {
            LogUtil.Error($"[TraitReplace] {pawn.LabelShort} 移除 {source.def.defName} 后目标 {target.defName} 未生效");
            return TraitReplaceResult.RecoveryFailed;
        }

        // 与 TraitGive 对齐。只有替换已提交才补技能与热情，后处理异常不可重放整笔奖励。
        try
        {
            TraitUtility.ApplySkillGainFromTrait(pawn, added);
            ApplyForcedPassions(pawn, added);
        }
        catch (Exception ex)
        {
            LogUtil.Warning($"[TraitReplace] {pawn.LabelShort} 已替换，技能或热情应用异常 {ex}");
        }
        return TraitReplaceResult.Success;
    }
}

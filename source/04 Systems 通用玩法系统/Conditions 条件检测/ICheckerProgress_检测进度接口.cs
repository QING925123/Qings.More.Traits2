#nullable enable
using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using QING_Traits.History;

namespace QING_Traits.ConditionCheckers;

/// <summary>只读查询数值目标。不得调用 Check、触发冷却、应用奖励或创建角色履历。</summary>
internal interface ICheckerProgress
{
    void CollectProgress(Pawn pawn, List<CheckerProgress> output);
}

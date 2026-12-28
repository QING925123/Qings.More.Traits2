#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.PatchSystem;

[HarmonyPatch(typeof(Pawn), "TicksPerMove")]
[QingPatchOwner("Trait")]
internal static class Patch_CrawlMovement
{
    // 只换基础属性，沿用原版的负重、天气、对角移动及速度上下限。
    private static StatDef MovementStat(Pawn pawn) =>
        Ability_Crawl.Active(pawn) ? StatDefOf.CrawlSpeed : StatDefOf.MoveSpeed;

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var moveSpeed = AccessTools.Field(typeof(StatDefOf), nameof(StatDefOf.MoveSpeed));
        bool replaced = false;
        foreach (var instruction in instructions)
        {
            if (!replaced && instruction.LoadsField(moveSpeed))
            {
                replaced = true;
                instruction.opcode = OpCodes.Ldarg_0;
                instruction.operand = null;
                yield return instruction;
                yield return CodeInstruction.Call(typeof(Patch_CrawlMovement), nameof(MovementStat));
            }
            else
                yield return instruction;
        }
        if (!replaced)
            throw new InvalidOperationException("QING_Crawl: Pawn.TicksPerMove 找不到 MoveSpeed");
    }
}

// 限定在绘制和位置插值中替换读取点，健康、威胁、任务和 AI 仍读取真实状态。
[HarmonyPatch]
[QingPatchOwner("Trait")]
internal static class Patch_CrawlDrawing
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PawnRenderer), "ParallelGetPreRenderResults");
        yield return AccessTools.Method(typeof(PawnRenderer), "GetDrawParms");
        yield return AccessTools.Method(typeof(PawnRenderer), nameof(PawnRenderer.BodyAngle));
        yield return AccessTools.Method(typeof(PawnRenderNodeWorker_Head), nameof(PawnRenderNodeWorker_Head.RotationFor));
        yield return AccessTools.Method(typeof(PawnTweener), "TweenedPosRoot");
        yield return AccessTools.Method(typeof(PawnDrawParms), nameof(PawnDrawParms.DefaultFor));
    }

    private static bool DrawCrawling(Pawn pawn) => pawn.Crawling || Ability_Crawl.Active(pawn);

    private static PawnPosture DrawPosture(Pawn pawn) =>
        Ability_Crawl.Active(pawn) ? PawnPosture.LayingOnGroundNormal : pawn.GetPosture();

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var crawling = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.Crawling));
        var posture = AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.GetPosture));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(crawling) || instruction.Calls(posture))
            {
                string replacement = instruction.Calls(crawling) ? nameof(DrawCrawling) : nameof(DrawPosture);
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(Patch_CrawlDrawing), replacement);
            }
            yield return instruction;
        }
    }
}

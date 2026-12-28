using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits;

/// <summary>第一胎安置完毕、产妇死亡结果执行前生成双生子。分娩事件只走外层一次。</summary>
[HarmonyPatch(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome))]
[QingPatchOwner("Trait")]
internal static class Patch_肉仆双生妊娠
{
    // 只在首次需要双生时生成原版方法副本。副本不含外层补丁，因而无需跨存档的递归标记。
    private static readonly Lazy<bool> TwinReady = new(PrepareTwin);

    private static bool PrepareTwin()
    {
        try
        {
            var original = AccessTools.Method(typeof(PregnancyUtility), nameof(PregnancyUtility.ApplyBirthOutcome));
            Harmony.ReversePatch(original, new HarmonyMethod(typeof(Patch_肉仆双生妊娠), nameof(GenerateTwin)),
                AccessTools.Method(typeof(Patch_肉仆双生妊娠), nameof(ChildOnly)));
            return true;
        }
        catch (Exception ex)
        {
            LogUtil.Error($"肉仆双生初始化失败，保留原版单胎结算：{ex}");
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Thing GenerateTwin(RitualOutcomePossibility outcome, float quality, Precept_Ritual ritual,
        List<GeneDef> genes, Pawn geneticMother, Thing birtherThing, Pawn father, Pawn doctor,
        LordJob_Ritual lordJobRitual, RitualRoleAssignments assignments, bool preventLetter)
        => throw new InvalidOperationException("双生子生成方法尚未初始化");

    private static bool FalseBranch(CodeInstruction op) =>
        op.opcode == OpCodes.Brfalse || op.opcode == OpCodes.Brfalse_S;

    // 每个锚点必须唯一。副本中沿用原版的“无分娩者”跳转目标，保留后面的亲属、安置和命名逻辑。
    // 用 pop 消耗原条件，再无条件跳转，不改共享的分娩者引用，也不额外消耗死亡判定随机数。
    private static IEnumerable<CodeInstruction> ChildOnly(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int FieldIndex(Type type, string name)
        {
            var field = AccessTools.Field(type, name);
            return Enumerable.Range(0, code.Count).Single(i => code[i].LoadsField(field));
        }

        int risk = Enumerable.Range(0, code.Count).Single(i =>
            code[i].operand is MethodInfo m && m.DeclaringType == typeof(PregnancyUtility)
                && m.Name == "ChanceMomDiesDuringBirth");
        int exhaustion = FieldIndex(typeof(HediffDefOf), nameof(HediffDefOf.PostpartumExhaustion));
        int lactation = FieldIndex(typeof(HediffDefOf), nameof(HediffDefOf.Lactating));
        int effect = FieldIndex(typeof(EffecterDefOf), nameof(EffecterDefOf.Birth));

        void Skip(int start, int last, Func<CodeInstruction, bool> validTarget)
        {
            int branch = code.FindLastIndex(start - 1, FalseBranch);
            if (branch < 0 || code[branch].operand is not Label target ||
                !code.Skip(last + 1).Any(op => op.labels.Contains(target) && validTarget(op)))
                throw new InvalidOperationException("原版分娩分支已变化");
            code[branch].opcode = OpCodes.Pop;
            code[branch].operand = null;
            code.Insert(branch + 1, new CodeInstruction(OpCodes.Br, target));
        }

        // 从后向前插入，避免前面的索引发生偏移。
        if (!(effect < risk && risk < exhaustion && exhaustion < lactation))
            throw new InvalidOperationException("原版分娩顺序已变化");
        Skip(exhaustion, lactation, op => op.IsLdloc());
        Skip(risk, risk, op => op.LoadsConstant(0));
        Skip(effect, effect, op => op.operand is MethodInfo m && m.DeclaringType == typeof(Find)
            && m.Name == "get_Storyteller");
        return code;
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var code = instructions.ToList();
        // 只在唯一的产妇 Kill 条件前插入。保留栈底的死亡标记，辅助方法消耗新增参数并返回 void。
        var kills = code.FindAll(op => op.operand is MethodInfo m && m.Name == nameof(Pawn.Kill));
        var generators = code.FindAll(op => op.operand is MethodInfo m && m.DeclaringType == typeof(PawnGenerator)
            && m.Name == nameof(PawnGenerator.GeneratePawn));
        int kill = kills.Count == 1 ? code.IndexOf(kills[0]) : -1;
        int generate = generators.Count == 1 ? code.IndexOf(generators[0]) : -1;
        int branch = kill > 0 ? code.FindLastIndex(kill - 1, FalseBranch) : -1;
        var parameters = __originalMethod.GetParameters();
        var twinParameters = AccessTools.Method(typeof(Patch_肉仆双生妊娠), nameof(GenerateTwin)).GetParameters();
        if (!parameters.Select(p => p.ParameterType).SequenceEqual(twinParameters.Select(p => p.ParameterType)) ||
            generate < 0 || generate + 1 >= branch || kill + 1 >= code.Count ||
            !code[generate + 1].IsStloc() || !code[branch - 1].IsLdloc() ||
            code[branch].operand is not Label end || !code[kill + 1].labels.Contains(end))
        {
            LogUtil.Error("肉仆双生无法定位分娩结算，保留原版单胎。");
            return code;
        }

        var extra = new List<CodeInstruction> { CodeInstruction.LoadLocal(code[generate + 1].LocalIndex()) };
        for (int i = 0; i < parameters.Length; i++) extra.Add(CodeInstruction.LoadArgument(i));
        extra.Add(CodeInstruction.Call(typeof(Patch_肉仆双生妊娠), nameof(TryTwin)));
        code.InsertRange(branch, extra);
        return code;
    }

    private static void TryTwin(Pawn first, RitualOutcomePossibility outcome, float quality, Precept_Ritual ritual,
        List<GeneDef> genes, Pawn geneticMother, Thing birtherThing, Pawn father, Pawn doctor,
        LordJob_Ritual lordJobRitual, RitualRoleAssignments assignments, bool preventLetter)
    {
        if (outcome.positivityIndex < 0 || first is not { Dead: false } || birtherThing is not Pawn birther) return;
        try
        {
            var trait = DefDatabase<TraitDef>.GetNamedSilentFail("QING_RP");
            if (trait == null || birther.story?.traits?.HasTrait(trait) != true || !TwinReady.Value) return;

            // 医生可能正在抱第一胎。第二胎走原版就地安置路径，保留代孕关系与世界角色通知限制。
            var twin = GenerateTwin(outcome, quality, ritual, genes, geneticMother, birther, father, null,
                lordJobRitual, assignments, preventLetter);
            Qing_TraitInheritance_Patch.ApplyToNewborn(twin, geneticMother, father);
        }
        catch (Exception ex)
        {
            LogUtil.Error($"肉仆双生子生成异常，继续完成首胎结算：{ex}");
        }
    }
}

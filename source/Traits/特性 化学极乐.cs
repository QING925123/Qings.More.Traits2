using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 化学极乐特性药物成瘾免疫补丁
    /// 为拥有QING_HXJL（化学极乐）特性的角色提供免疫所有药物成瘾的效果
    /// </summary>
    public static class ChemicalBlissDrugImmunityPatch
    {
        /// <summary>
        /// 明确指定目标方法：CompDrug.PrePostIngested
        /// 避免使用[HarmonyPatch]特性自动查找，防止模糊匹配错误
        /// </summary>
        [HarmonyPatch(typeof(CompDrug), nameof(CompDrug.PrePostIngested))]
        public static class CompDrug_PrePostIngested_Patch
        {
            /// <summary>
            /// Transpiler补丁：修改IL代码，在成瘾检查前添加特性检查
            /// 如果角色拥有化学极乐特性，则跳过成瘾检查逻辑
            /// </summary>
            [HarmonyTranspiler]
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                bool patched = false;
                var codes = instructions.ToList();

                for (var i = 0; i < codes.Count; i++)
                {
                    var code = codes[i];
                    yield return code;

                    // 查找成瘾检查的条件跳转指令（通常是Blt_Un）
                    // 在药物抗性特性的实现中，他们在Blt_Un指令前插入特性检查[184]
                    if (!patched && code.opcode == OpCodes.Blt_Un)
                    {
                        // 插入特性检查逻辑
                        // 加载pawn参数（CompDrug.PrePostIngested的第一个参数是Pawn）
                        yield return new CodeInstruction(OpCodes.Ldarg_1);

                        // 加载化学极乐特性定义
                        yield return new CodeInstruction(OpCodes.Ldsfld,
                            AccessTools.Field(typeof(QING_TraitsDefOf), nameof(QING_TraitsDefOf.QING_HXJL)));

                        // 调用特性检查方法
                        yield return new CodeInstruction(OpCodes.Call,
                            AccessTools.Method(typeof(ChemicalBlissDrugImmunityPatch), nameof(PawnHasChemicalBlissTrait)));

                        // 如果拥有特性，跳转到跳过成瘾检查的代码位置
                        yield return new CodeInstruction(OpCodes.Ldc_I4_1);
                        yield return new CodeInstruction(OpCodes.Beq_S, code.operand);

                        patched = true;
                    }
                }

                // 如果没有找到合适的插入点，记录警告
                if (!patched)
                {
                    Log.Warning("[青的更多特性] 化学极乐特性补丁：未找到合适的IL代码插入点，药物成瘾免疫可能未生效");
                }
            }
        }

        /// <summary>
        /// 检查pawn是否拥有化学极乐特性
        /// </summary>
        public static bool PawnHasChemicalBlissTrait(Pawn pawn, TraitDef traitDef)
        {
            try
            {
                // 防御性检查
                if (pawn == null || pawn.story?.traits == null || traitDef == null)
                    return false;

                // 检查pawn是否拥有指定的特性
                return pawn.story.traits.HasTrait(traitDef);
            }
            catch (Exception ex)
            {
                Log.Error($"[青的更多特性] 化学极乐特性检查出错: {ex}");
                return false;
            }
        }
    }

    /// <summary>
    /// 化学极乐特性工具类
    /// 提供与化学极乐特性相关的实用方法
    /// </summary>
    public static class ChemicalBlissUtility
    {
        /// <summary>
        /// 检查pawn是否拥有化学极乐特性
        /// </summary>
        public static bool PawnHasChemicalBlissTrait(this Pawn pawn)
        {
            try
            {
                // 防御性检查
                if (pawn == null || pawn.story?.traits == null)
                    return false;

                // 检查pawn是否拥有化学极乐特性
                return pawn.story.traits.HasTrait(QING_TraitsDefOf.QING_HXJL);
            }
            catch (Exception ex)
            {
                Log.Error($"[青的更多特性] 化学极乐特性检查出错: {ex}");
                return false;
            }
        }

        /// <summary>
        /// 检查pawn是否对药物成瘾免疫（基于化学极乐特性）
        /// </summary>
        public static bool IsImmuneToDrugAddiction(this Pawn pawn)
        {
            return pawn.PawnHasChemicalBlissTrait();
        }
    }

    /// <summary>
    /// Harmony初始化类
    /// 注册所有补丁
    /// </summary>
    [StaticConstructorOnStartup]
    public static class ChemicalBlissHarmonyInit
    {
        static ChemicalBlissHarmonyInit()
        {
            try
            {
                // 使用明确的Harmony ID，避免与其他mod冲突
                Harmony harmony = new("QING_Traits.ChemicalBliss");

                // 手动注册补丁，而不是使用PatchAll()
                var patchType = typeof(ChemicalBlissDrugImmunityPatch.CompDrug_PrePostIngested_Patch);
                harmony.CreateClassProcessor(patchType).Patch();

                Log.Message("[青的更多特性] 化学极乐特性补丁已加载：免疫药物成瘾");
            }
            catch (Exception ex)
            {
                Log.Error($"[青的更多特性] 化学极乐特性补丁加载失败: {ex}");
            }
        }
    }
}

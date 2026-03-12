using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits;

namespace QING_Traits
{
    /// <summary>
    /// Character Editor 兼容性补丁
    /// 确保通过 Character Editor 添加/移除特性时，所有相关的扩展系统都能正确处理
    /// 包括：技能绑定(TraitAbilityExtension)、健康状态绑定(TraitHediffExtension)、旧框架支持
    /// </summary>
    [StaticConstructorOnStartup]
    public static class CharacterEditorPatch
    {
        /// <summary>
        /// 静态构造函数，在启动时应用 Harmony 补丁
        /// </summary>
        static CharacterEditorPatch()
        {
            var harmony = new Harmony("QING.Traits.CharacterEditorPatch");

            try
            {
                // 获取 CharacterEditor.TraitTool 类型
                Type traitToolType = AccessTools.TypeByName("CharacterEditor.TraitTool");
                if (traitToolType != null)
                {
                    // 1. 修补 AddTrait 方法（前置+后置补丁）
                    var addTraitOriginal = AccessTools.Method(traitToolType, "AddTrait");
                    if (addTraitOriginal != null)
                    {
                        harmony.Patch(addTraitOriginal, 
                            prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(AddTrait_Prefix)),
                            postfix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(AddTrait_Postfix)));
                        Log.Message("[QING] Character Editor 'AddTrait' full compatibility patch applied.");
                    }

                    // 2. 修补 RemoveTrait 方法（前置补丁）
                    var removeTraitOriginal = AccessTools.Method(traitToolType, "RemoveTrait");
                    if (removeTraitOriginal != null)
                    {
                        harmony.Patch(removeTraitOriginal, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(RemoveTrait_Prefix)));
                        Log.Message("[QING] Character Editor 'RemoveTrait' full compatibility patch applied.");
                    }
                }
                else
                {
                    Log.Warning("[QING] Could not find TraitTool type");
                }

                // 3. 直接修补 CEditor.EditorUI.BlockBio.ARandomTraits 方法（前置补丁）
                try
                {
                    // 直接使用完整的类型名
                    Type blockBioType = AccessTools.TypeByName("CharacterEditor.CEditor+EditorUI+BlockBio");
                    if (blockBioType != null)
                    {
                        // 直接查找方法
                        var aRandomTraitsOriginal = AccessTools.Method(blockBioType, "ARandomTraits");
                        if (aRandomTraitsOriginal != null)
                        {
                            harmony.Patch(aRandomTraitsOriginal, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(ARandomTraits_Prefix)));
                            Log.Message("[QING] Character Editor 'BlockBio.ARandomTraits' compatibility patch applied.");
                        }
                        else
                        {
                            // 尝试使用 BindingFlags
                            aRandomTraitsOriginal = blockBioType.GetMethod("ARandomTraits", 
                                BindingFlags.NonPublic | BindingFlags.Instance);
                            if (aRandomTraitsOriginal != null)
                            {
                                harmony.Patch(aRandomTraitsOriginal, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(ARandomTraits_Prefix)));
                                Log.Message("[QING] Character Editor 'BlockBio.ARandomTraits' compatibility patch applied (using BindingFlags).");
                            }
                            else
                            {
                                Log.Warning("[QING] Could not find ARandomTraits method in CEditor+EditorUI+BlockBio");
                                // 列出所有方法
                                var methods = blockBioType.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance);
                                Log.Warning($"[QING] Available methods in CEditor+EditorUI+BlockBio: {string.Join(", ", methods.Select(m => m.Name).Distinct())}");
                            }
                        }
                    }
                    else
                    {
                        Log.Warning("[QING] Could not find CEditor+EditorUI+BlockBio type");
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning($"[QING] Failed to patch ARandomTraits: {ex}");
                }

                // 4. 修补 List<Trait>.Clear 方法（前置补丁）
                // 当 Character Editor 随机模式调用 allTraits.Clear() 时，我们需要清理所有特性的扩展数据
                var listType = typeof(List<Trait>);
                var clearMethod = AccessTools.Method(listType, "Clear");
                if (clearMethod != null)
                {
                    harmony.Patch(clearMethod, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(ListTrait_Clear_Prefix)));
                    Log.Message("[QING] List<Trait>.Clear compatibility patch applied.");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING] Failed to patch Character Editor: {ex}");
            }
        }

        /// <summary>
        /// ARandomTraits 前置补丁
        /// 在随机特性前清理所有现有的特性相关技能和健康状态
        /// </summary>
        /// <param name="__instance">EditorUI 实例</param>
        public static void ARandomTraits_Prefix(object __instance)
        {
            Log.Message("[角色编辑器] ARandomTraits_Prefix 被调用");

            // 使用反射获取 CEditor.API.Pawn
            try
            {
                // 从 EditorUI 实例获取 CEditor.API
                var ceditorType = AccessTools.TypeByName("CharacterEditor.CEditor");
                if (ceditorType != null)
                {
                    // 获取 API 静态属性
                    var apiProperty = AccessTools.Property(ceditorType, "API");
                    if (apiProperty != null)
                    {
                        var apiInstance = apiProperty.GetValue(null);
                        if (apiInstance != null)
                        {
                            // 从 API 实例获取 Pawn 属性
                            var pawnProperty = AccessTools.Property(apiInstance.GetType(), "Pawn");
                            if (pawnProperty != null)
                            {
                                Pawn pawn = pawnProperty.GetValue(apiInstance) as Pawn;
                                if (pawn != null)
                                {
                                    if (pawn.story?.traits?.allTraits != null)
                                    {
                                        Log.Message($"[角色编辑器] 随机特性前清理: {pawn.LabelShort}, 现有特性数: {pawn.story.traits.allTraits.Count}");

                                        // 清理所有现有特性的技能和健康状态
                                        foreach (var trait in pawn.story.traits.allTraits.ToList())
                                        {
                                            Log.Message($"[角色编辑器] 清理特性: {trait.def.defName}");

                                            // 1. 技能解绑
                                            TraitAbilityUtility.OnTraitRemoved(pawn, trait);

                                            // 2. 健康状态解绑（新框架）
                                            TraitHediffUtility.OnTraitRemoved(pawn, trait);

                                            // 3. 健康状态解绑（旧框架）
                                            RemoveOldFrameworkData(pawn, trait);

                                            // 4. 移除强制热情
                                            RemoveForcedPassions(pawn, trait);
                                        }

                                        Log.Message("[角色编辑器] 清理完成");
                                    }

                                    // 额外清理：直接重置所有技能和健康状态
                                    // 确保即使特性被清除后，残留的技能和状态也被清理
                                    ResetAllSkillsAndHediffs(pawn);

                                    Log.Message("[角色编辑器] 随机模式清理完成");
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[QING] Failed to handle ARandomTraits_Prefix: {ex}");
            }
        }

        // 用于追踪随机模式的标志
        private static bool _isInRandomMode = false;
        private static Pawn _lastRandomPawn = null;

        /// <summary>
        /// AddTrait 前置补丁
        /// 检测随机模式并在第一轮添加前清理所有现有特性
        /// </summary>
        public static void AddTrait_Prefix(Pawn pawn, TraitDef traitDef, TraitDegreeData degreeData, bool random, bool doChangeSkillValue, Trait oldTraitToReplace)
        {
            if (pawn == null) return;

            // 检测随机模式：random=true 且 traitDef=null 表示随机添加
            if (random && traitDef == null)
            {
                // 如果是新的随机操作（不同角色或第一次）
                if (_lastRandomPawn != pawn)
                {
                    _isInRandomMode = true;
                    _lastRandomPawn = pawn;

                    Log.Message($"[角色编辑器] 检测到随机模式开始: {pawn.LabelShort}");

                    // 清理所有现有特性的技能和健康状态
                    if (pawn.story?.traits?.allTraits != null)
                    {
                        Log.Message($"[角色编辑器] 随机模式前清理: {pawn.LabelShort}, 现有特性数: {pawn.story.traits.allTraits.Count}");

                        foreach (var trait in pawn.story.traits.allTraits.ToList())
                        {
                            Log.Message($"[角色编辑器] 清理特性: {trait.def.defName}");

                            // 1. 技能解绑
                            TraitAbilityUtility.OnTraitRemoved(pawn, trait);

                            // 2. 健康状态解绑（新框架）
                            TraitHediffUtility.OnTraitRemoved(pawn, trait);

                            // 3. 健康状态解绑（旧框架）
                            RemoveOldFrameworkData(pawn, trait);

                            // 4. 移除强制热情
                            RemoveForcedPassions(pawn, trait);
                        }

                        Log.Message("[角色编辑器] 特性清理完成");
                    }

                    // 额外清理：直接重置所有技能和健康状态
                    // 确保即使特性被清除后，残留的技能和状态也被清理
                    ResetAllSkillsAndHediffs(pawn);

                    Log.Message("[角色编辑器] 随机模式清理完成");
                }
            }
            else if (!random)
            {
                // 非随机模式，重置标志
                _isInRandomMode = false;
                _lastRandomPawn = null;
            }
        }

        /// <summary>
        /// 重置所有技能和健康状态
        /// 确保随机模式时彻底清理所有残留状态
        /// </summary>
        private static void ResetAllSkillsAndHediffs(Pawn pawn)
        {
            if (pawn == null) return;

            Log.Message($"[角色编辑器] 重置所有技能和健康状态: {pawn.LabelShort}");

            // 1. 重置所有技能等级
            if (pawn.skills != null)
            {
                foreach (var skill in pawn.skills.skills)
                {
                    // 重置技能等级为0
                    skill.Level = 0;
                    // 重置热情为无
                    skill.passion = Passion.None;
                }
                Log.Message("[角色编辑器] 技能重置完成");
            }

            // 2. 移除所有健康状态
            if (pawn.health != null && pawn.health.hediffSet != null)
            {
                var hediffsToRemove = new List<Hediff>();
                foreach (var hediff in pawn.health.hediffSet.hediffs)
                {
                    // 移除所有健康状态（除了基础健康）
                    // 基础健康状态通常是内置的，不会被移除
                    hediffsToRemove.Add(hediff);
                }

                foreach (var hediff in hediffsToRemove)
                {
                    try
                    {
                        pawn.health.RemoveHediff(hediff);
                    }
                    catch { }
                }
                Log.Message($"[角色编辑器] 移除了 {hediffsToRemove.Count} 个健康状态");
            }
        }

        /// <summary>
        /// List<Trait>.Clear 前置补丁
        /// 当 Character Editor 随机模式调用 allTraits.Clear() 时，清理所有特性的扩展数据
        /// </summary>
        /// <param name="__instance">List<Trait> 实例</param>
        public static void ListTrait_Clear_Prefix(object __instance)
        {
            if (__instance is List<Trait> traitList)
            {
                // 尝试通过反射找到所属的 TraitSet 和 Pawn
                try
                {
                    // 找到包含此列表的 TraitSet
                    var fieldInfo = typeof(TraitSet).GetField("allTraits", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (fieldInfo != null)
                    {
                        // 遍历所有 TraitSet 实例，找到使用此列表的实例
                        // 注意：这是一个简化的方法，实际情况可能更复杂
                        // 但对于 Character Editor 的使用场景，这个方法应该足够
                        
                        // 尝试从当前游戏的所有 pawn 中查找
                        if (Current.Game != null)
                        {
                            // 遍历所有地图
                            foreach (var map in Current.Game.Maps)
                            {
                                // 遍历地图上的所有 pawn
                                foreach (var pawn in map.mapPawns.AllPawns)
                                {
                                    if (pawn.story?.traits != null)
                                    {
                                        var traitsField = fieldInfo.GetValue(pawn.story.traits);
                                        if (traitsField == __instance)
                                        {
                                            Log.Message($"[角色编辑器] 检测到 allTraits.Clear() 调用: {pawn.LabelShort}");
                                            
                                            // 清理所有现有特性的技能和健康状态
                                            foreach (var trait in traitList.ToList())
                                            {
                                                Log.Message($"[角色编辑器] 清理特性: {trait.def.defName}");
                                                
                                                // 1. 技能解绑
                                                TraitAbilityUtility.OnTraitRemoved(pawn, trait);
                                                
                                                // 2. 健康状态解绑（新框架）
                                                TraitHediffUtility.OnTraitRemoved(pawn, trait);
                                                
                                                // 3. 健康状态解绑（旧框架）
                                                RemoveOldFrameworkData(pawn, trait);
                                                
                                                // 4. 移除强制热情
                                                RemoveForcedPassions(pawn, trait);
                                            }
                                            
                                            Log.Message($"[角色编辑器] 清理完成");
                                            return;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning($"[QING] Failed to handle List<Trait>.Clear: {ex}");
                }
            }
        }

        /// <summary>
        /// AddTrait 后置补丁
        /// 在 Character Editor 添加特性后执行，处理所有相关的绑定逻辑
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="traitDef">添加的特性定义</param>
        /// <param name="degreeData">特性等级数据</param>
        /// <param name="oldTraitToReplace">被替换的旧特性（如果有）</param>
        public static void AddTrait_Postfix(Pawn pawn, TraitDef traitDef, TraitDegreeData degreeData, Trait oldTraitToReplace)
        {
            if (pawn == null) return;

            // ========== 1. 处理替换与移除逻辑 ==========
            if (oldTraitToReplace != null)
            {
                // 1.1 技能解绑（TraitAbilityExtension）
                TraitAbilityUtility.OnTraitRemoved(pawn, oldTraitToReplace);

                // 1.2 健康状态解绑（TraitHediffExtension - 新框架）
                TraitHediffUtility.OnTraitRemoved(pawn, oldTraitToReplace);

                // 1.3 健康状态解绑（旧框架）
                RemoveOldFrameworkData(pawn, oldTraitToReplace);

                // 1.4 移除旧特性的强制热情
                RemoveForcedPassions(pawn, oldTraitToReplace);
            }

            // ========== 2. 处理添加逻辑 ==========
            if (pawn.story?.traits?.allTraits != null)
            {
                // 找到新添加的特性实例
                int targetDegree = degreeData?.degree ?? (traitDef?.degreeDatas?.FirstOrDefault()?.degree ?? 0);
                Trait newTrait = pawn.story.traits.allTraits.FirstOrDefault(t => t.def == traitDef && t.Degree == targetDegree);

                if (newTrait != null)
                {
                    // 2.1 技能绑定（TraitAbilityExtension）
                    TraitAbilityUtility.OnTraitAdded(pawn, newTrait);

                    // 2.2 健康状态绑定（TraitHediffExtension - 新框架）
                    TraitHediffUtility.OnTraitAdded(pawn, newTrait);

                    // 2.3 健康状态绑定（旧框架）
                    AddOldFrameworkData(pawn, newTrait);

                    // 2.4 添加新特性的强制热情
                    AddForcedPassions(pawn, newTrait);

                    // 2.5 触发自定义消息（如果有配置）
                    Qing_MessagePatcher.OnTraitAdded(pawn, newTrait);
                }
            }
        }

        /// <summary>
        /// RemoveTrait 前置补丁
        /// 在 Character Editor 移除特性前执行，处理所有相关的解绑逻辑
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="t">要移除的特性</param>
        public static void RemoveTrait_Prefix(Pawn pawn, Trait t)
        {
            if (pawn != null && t != null)
            {
                // 1. 技能解绑（TraitAbilityExtension）
                TraitAbilityUtility.OnTraitRemoved(pawn, t);

                // 2. 健康状态解绑（TraitHediffExtension - 新框架）
                TraitHediffUtility.OnTraitRemoved(pawn, t);

                // 3. 健康状态解绑（旧框架）
                RemoveOldFrameworkData(pawn, t);

                // 4. 移除特性的强制热情
                RemoveForcedPassions(pawn, t);
            }
        }

        #region 旧框架支持

        /// <summary>
        /// 处理旧框架的特性移除
        /// 强制移除所有相关的健康状态
        /// </summary>
        private static void RemoveOldFrameworkData(Pawn pawn, Trait trait)
        {
            if (trait.CurrentData is TraitDegreeData_Qing oldData && oldData.hediffApplications != null)
            {
                // 关键修复：无论是否找到运行时实例，都使用强制移除
                // 直接根据健康状态定义来移除，不依赖于运行时实例
                ForceRemoveHediffsByDef(pawn, oldData.hediffApplications);

                // 同时尝试从管理器中移除实例（如果存在）
                var manager = Current.Game.GetComponent<GameComponent_QingTraits>();
                if (manager != null)
                {
                    var instance = manager.RuntimeInstances.FirstOrDefault(ri => ri.p == pawn && ri.data == oldData);
                    if (instance != null)
                    {
                        manager.RuntimeInstances.Remove(instance);
                    }
                }
            }
        }

        /// <summary>
        /// 强制移除指定健康状态定义的所有实例
        /// 不依赖于 RuntimeInstance 或 HediffComp_TraitSource
        /// </summary>
        private static void ForceRemoveHediffsByDef(Pawn pawn, List<TraitDegreeData_Qing.HediffApplication> applications)
        {
            if (pawn?.health?.hediffSet == null || applications == null) return;

            // 收集所有需要移除的健康状态定义
            var hediffDefsToRemove = applications
                .Where(app => app.hediffDef != null)
                .Select(app => app.hediffDef)
                .ToHashSet();

            // 收集所有需要移除的健康状态
            var hediffsToRemove = new List<Hediff>();
            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                if (hediffDefsToRemove.Contains(hediff.def))
                {
                    hediffsToRemove.Add(hediff);
                }
            }

            // 移除所有匹配的健康状态
            foreach (var hediff in hediffsToRemove)
            {
                pawn.health.RemoveHediff(hediff);
            }
        }

        /// <summary>
        /// 处理旧框架的特性添加
        /// </summary>
        private static void AddOldFrameworkData(Pawn pawn, Trait trait)
        {
            if (trait.CurrentData is TraitDegreeData_Qing newData)
            {
                var manager = Current.Game.GetComponent<GameComponent_QingTraits>();
                if (manager != null)
                {
                    manager.UpdateQingData(pawn);

                    var newInstances = manager.RuntimeInstances.Where(ri => ri.p == pawn && ri.data == newData).ToList();
                    foreach (var inst in newInstances)
                    {
                        inst.CheckHediffGive(-1);
                    }
                }
            }
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 为角色添加特性的强制热情
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="trait">特性</param>
        private static void AddForcedPassions(Pawn pawn, Trait trait)
        {
            if (trait.def.forcedPassions == null || trait.def.forcedPassions.Count == 0)
                return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                if (pawn.skills != null)
                {
                    SkillRecord skill = pawn.skills.GetSkill(skillDef);
                    if (skill != null && skill.passion < Passion.Major)
                    {
                        // 只添加一层热情，而不是直接设置为Major
                        skill.passion++;
                    }
                }
            }
        }

        /// <summary>
        /// 从角色移除特性的强制热情
        /// </summary>
        /// <param name="pawn">目标角色</param>
        /// <param name="trait">特性</param>
        private static void RemoveForcedPassions(Pawn pawn, Trait trait)
        {
            if (trait.def.forcedPassions == null || trait.def.forcedPassions.Count == 0)
                return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                if (pawn.skills != null)
                {
                    SkillRecord skill = pawn.skills.GetSkill(skillDef);
                    if (skill != null && skill.passion > Passion.None)
                    {
                        skill.passion--;
                    }
                }
            }
        }

        #endregion
    }
}

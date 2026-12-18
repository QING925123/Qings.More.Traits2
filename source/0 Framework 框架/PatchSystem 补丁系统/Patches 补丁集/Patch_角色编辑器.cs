using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits;
using QING_Traits.Patches;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// Character Editor 兼容性补丁
    /// 确保通过 Character Editor 添加/移除特性时，所有相关的扩展系统都能正确处理
    /// 包括：技能绑定(TraitAbilityExtension)、健康状态绑定(TraitHediffExtension)、旧框架支持
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class CharacterEditorPatch
    {
        /// <summary>
        /// 登记一条兼容点明细（延迟输出，不在这里立即打日志）。
        ///
        /// 以前这 5 个兼容点各自打一整句英文（"Character Editor 'AddTrait' full
        /// compatibility patch applied."），启动日志里是 5 行语言混杂、长度不一的噪音。
        /// 现在只把条目塞进 LogUtil 的延迟缓冲区，由 PatchRegistry 的启动自检
        /// 在加载结束时收进「◇ 明细 · 外部 Mod 兼容」区块统一输出：
        /// 既保留「哪个兼容点生效了」的排查价值，又只占一个区块。
        ///
        /// 为什么要延迟——本类的静态构造函数与 PatchRegistry 的静态构造函数谁先执行不可控，
        /// 直接打日志会造成「标题在上一屏、条目在下一屏」的破排版。
        /// </summary>
        private static void LogCompat(string point)
        {
            LogUtil.DeferDetail("外部 Mod 兼容", point);
        }

        /// <summary>
        /// 静态构造函数，在启动时应用 Harmony 补丁
        /// </summary>
        static CharacterEditorPatch()
        {
            // 走总线申请分线通道：目标类型来自 Character Editor 模组，
            // 运行时才能确定其是否在场，属于外部 Mod 兼容场景。
            // 通道 ID 已由 "QING.Traits.CharacterEditorPatch" 对齐为
            // "QING_Traits.CharacterEditorPatch"，与同一目标 Mod 的另一条通道
            // QING_Traits.CharacterEditorMessagePatch 前缀统一。
            var harmony = QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                "QING_Traits.CharacterEditorPatch",
                QING_Traits.PatchSystem.PatchFallbackReason.ExternalModCompat,
                "Patch_角色编辑器.cs",
                "CharacterEditor");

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
                        LogCompat("角色编辑器 · AddTrait");
                    }

                    // 2. 修补 RemoveTrait 方法（前置补丁）
                    var removeTraitOriginal = AccessTools.Method(traitToolType, "RemoveTrait");
                    if (removeTraitOriginal != null)
                    {
                        harmony.Patch(removeTraitOriginal, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(RemoveTrait_Prefix)));
                        LogCompat("角色编辑器 · RemoveTrait");
                    }
                }
                else
                {
                    LogUtil.Warning("[QING] Could not find TraitTool type");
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
                            LogCompat("角色编辑器 · BlockBio.ARandomTraits");
                        }
                        else
                        {
                            // 尝试使用 BindingFlags
                            aRandomTraitsOriginal = blockBioType.GetMethod("ARandomTraits", 
                                BindingFlags.NonPublic | BindingFlags.Instance);
                            if (aRandomTraitsOriginal != null)
                            {
                                harmony.Patch(aRandomTraitsOriginal, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(ARandomTraits_Prefix)));
                                LogCompat("角色编辑器 · BlockBio.ARandomTraits（反射兜底）");
                            }
                            else
                            {
                                LogUtil.Warning("[QING] Could not find ARandomTraits method in CEditor+EditorUI+BlockBio");
                                // 列出所有方法
                                var methods = blockBioType.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance);
                                LogUtil.Warning($"[QING] Available methods in CEditor+EditorUI+BlockBio: {string.Join(", ", methods.Select(m => m.Name).Distinct())}");
                            }
                        }
                    }
                    else
                    {
                        LogUtil.Warning("[QING] Could not find CEditor+EditorUI+BlockBio type");
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING] Failed to patch ARandomTraits: {ex}");
                }

                // 4. 修补 List<Trait>.Clear 方法（前置补丁）
                // 当 Character Editor 随机模式调用 allTraits.Clear() 时，我们需要清理所有特性的扩展数据
                var listType = typeof(List<Trait>);
                var clearMethod = AccessTools.Method(listType, "Clear");
                if (clearMethod != null)
                {
                    harmony.Patch(clearMethod, prefix: new HarmonyMethod(typeof(CharacterEditorPatch), nameof(ListTrait_Clear_Prefix)));
                    LogCompat("角色编辑器 · List<Trait>.Clear");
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
        public static void ARandomTraits_Prefix()
        {
            LogUtil.Message("[角色编辑器] ARandomTraits_Prefix 被调用");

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
                                if (pawnProperty.GetValue(apiInstance) is Pawn pawn)
                                {
                                    if (pawn.story?.traits?.allTraits != null)
                                    {
                                        LogUtil.Message($"[角色编辑器] 随机特性前清理: {pawn.LabelShort}, 现有特性数: {pawn.story.traits.allTraits.Count}");

                                        // 清理所有现有特性的技能和健康状态。
                                        // 批量循环包在同一刷新作用域内，只触发一次全量健康状态检查。
                                        using (GameComponent_HediffExtension.BeginFullCheckBatch())
                                        {
                                            foreach (var trait in pawn.story.traits.allTraits.ToList())
                                            {
                                                LogUtil.Message($"[角色编辑器] 清理特性: {trait.def.defName}");

                                                // 1. 技能解绑
                                                TraitAbilityUtility.OnTraitRemoved(pawn, trait);

                                                // 2. 健康状态解绑（新框架）
                                                TraitHediffUtility.OnTraitRemoved(pawn, trait);

                                                // 3. 移除强制热情
                                                RemoveForcedPassions(pawn, trait);
                                            }
                                        }

                                        LogUtil.Message("[角色编辑器] 清理完成");
                                    }

                                    // 额外清理：直接重置所有技能和健康状态
                                    // 确保即使特性被清除后，残留的技能和状态也被清理
                                    ResetAllSkillsAndHediffs(pawn);

                                    LogUtil.Message("[角色编辑器] 随机模式清理完成");
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING] Failed to handle ARandomTraits_Prefix: {ex}");
            }
        }

        // 用于追踪随机模式的上一个角色
        private static Pawn _lastRandomPawn = null;

        /// <summary>
        /// AddTrait 前置补丁
        /// 检测随机模式并在第一轮添加前清理所有现有特性
        /// </summary>
        public static void AddTrait_Prefix(Pawn pawn, TraitDef traitDef, bool random)
        {
            if (pawn == null) return;

            // 检测随机模式：random=true 且 traitDef=null 表示随机添加
            if (random && traitDef == null)
            {
                // 如果是新的随机操作（不同角色或第一次）
                if (_lastRandomPawn != pawn)
                {
                    _lastRandomPawn = pawn;

                    LogUtil.Message($"[角色编辑器] 检测到随机模式开始: {pawn.LabelShort}");

                    // 清理所有现有特性的技能和健康状态
                    if (pawn.story?.traits?.allTraits != null)
                    {
                        LogUtil.Message($"[角色编辑器] 随机模式前清理: {pawn.LabelShort}, 现有特性数: {pawn.story.traits.allTraits.Count}");

                        // 批量清理合并为一次全量健康状态刷新
                        using (GameComponent_HediffExtension.BeginFullCheckBatch())
                        {
                            foreach (var trait in pawn.story.traits.allTraits.ToList())
                            {
                                LogUtil.Message($"[角色编辑器] 清理特性: {trait.def.defName}");

                                // 1. 技能解绑
                                TraitAbilityUtility.OnTraitRemoved(pawn, trait);

                                // 2. 健康状态解绑（新框架）
                                TraitHediffUtility.OnTraitRemoved(pawn, trait);

                                // 3. 移除强制热情
                                RemoveForcedPassions(pawn, trait);
                            }
                        }

                        LogUtil.Message("[角色编辑器] 特性清理完成");
                    }

                    // 额外清理：直接重置所有技能和健康状态
                    // 确保即使特性被清除后，残留的技能和状态也被清理
                    ResetAllSkillsAndHediffs(pawn);

                    LogUtil.Message("[角色编辑器] 随机模式清理完成");
                }
            }
            else if (!random)
            {
                // 非随机模式，重置标志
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

            LogUtil.Message($"[角色编辑器] 重置所有技能和健康状态: {pawn.LabelShort}");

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
                LogUtil.Message("[角色编辑器] 技能重置完成");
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
                    catch (System.Exception ex) { LogUtil.ErrorOnce(ex); }
                }
                LogUtil.Message($"[角色编辑器] 移除了 {hediffsToRemove.Count} 个健康状态");
            }
        }

        /// <summary>
        /// List<Trait>.Clear 前置补丁
        /// 当 Character Editor 随机模式调用 allTraits.Clear() 时，清理所有特性的扩展数据
        /// </summary>
        /// <param name="__instance">List<Trait> 实例</param>
        public static void ListTrait_Clear_Prefix(object __instance)
        {
            // 放宽限制：仅在 Game 或 Maps 无效时直接返回
            // 允许在选人界面进行特性清理（底层工具类已有空值保护）
            if (Current.Game == null || Current.Game.Maps == null)
            {
                return;
            }
            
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
                        if (Current.Game != null && Current.Game.Maps != null)
                        {
                            // 遍历所有地图
                            foreach (var map in Current.Game.Maps)
                            {
                                if (map != null && map.mapPawns != null)
                                {
                                    // 遍历地图上的所有 pawn
                                    foreach (var pawn in map.mapPawns.AllPawns)
                                    {
                                        if (pawn != null && pawn.story?.traits != null)
                                        {
                                            var traitsField = fieldInfo.GetValue(pawn.story.traits);
                                            if (traitsField == __instance)
                                            {
                                                LogUtil.Message($"[角色编辑器] 检测到 allTraits.Clear() 调用: {pawn.LabelShort}");
                                                
                                                // 清理所有现有特性的技能和健康状态（整批合并为一次全量刷新）
                                                using (GameComponent_HediffExtension.BeginFullCheckBatch())
                                                {
                                                    foreach (var trait in traitList.ToList())
                                                    {
                                                        if (trait != null && trait.def != null)
                                                        {
                                                            LogUtil.Message($"[角色编辑器] 清理特性: {trait.def.defName}");

                                                            // 1. 技能解绑
                                                            TraitAbilityUtility.OnTraitRemoved(pawn, trait);

                                                            // 2. 健康状态解绑（新框架）
                                                            TraitHediffUtility.OnTraitRemoved(pawn, trait);

                                                            // 3. 移除强制热情
                                                            RemoveForcedPassions(pawn, trait);
                                                        }
                                                    }
                                                }
                                                
                                                LogUtil.Message($"[角色编辑器] 清理完成");
                                                return;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"[QING] Failed to handle List<Trait>.Clear: {ex}");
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

            // 移除 ProgramState 检查，允许在选人界面也进行特性初始化
            // 所有底层工具类已有完善的空值检查：
            // - TraitAbilityUtility: abilities==null 时自动加入待处理队列
            // - TraitHediffUtility: GameComponent 未初始化时直接处理健康状态
            // - AddForcedPassions: skills==null 时安全跳过
            // - Qing_MessagePatcher: Current.Game==null 时安全返回
            // - BodyPartHealthFactorCache: pawn==null 时安全返回

            // 替换时可能同时出现“移除旧特性 + 添加新特性”，包在同一批量作用域内只触发一次全量刷新。
            using (GameComponent_HediffExtension.BeginFullCheckBatch())
            {
                // ========== 1. 处理替换与移除逻辑 ==========
                if (oldTraitToReplace != null)
                {
                    // 1.1 技能解绑（TraitAbilityExtension）
                    TraitAbilityUtility.OnTraitRemoved(pawn, oldTraitToReplace);

                    // 1.2 健康状态解绑（TraitHediffExtension - 新框架）
                    TraitHediffUtility.OnTraitRemoved(pawn, oldTraitToReplace);

                    // 1.3 移除旧特性的强制热情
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

                        // 2.3 添加新特性的强制热情
                        AddForcedPassions(pawn, newTrait);

                        // 2.5 触发自定义消息（如果有配置）
                        Qing_MessagePatcher.OnTraitAdded(pawn, newTrait);
                    }
                }

                // 3. 刷新部位血量乘数缓存
                BodyPartHealthFactorCache.SetFactor(pawn);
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
                // 移除 ProgramState 检查，允许在选人界面也进行特性清理
                // 所有底层工具类已有完善的空值检查

                // 1. 技能解绑（TraitAbilityExtension）
                TraitAbilityUtility.OnTraitRemoved(pawn, t);

                // 2. 健康状态解绑（TraitHediffExtension - 新框架）
                TraitHediffUtility.OnTraitRemoved(pawn, t);

                // 3. 移除特性的强制热情
                RemoveForcedPassions(pawn, t);

                // 4. 清除部位血量乘数缓存
                BodyPartHealthFactorCache.Clear(pawn);
            }
        }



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

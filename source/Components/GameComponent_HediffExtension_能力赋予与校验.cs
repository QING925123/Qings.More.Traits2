using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class GameComponent_HediffExtension : GameComponent
    {
        /// <summary>
        /// 校验所有条件性健康状态（存档加载时调用）
        /// 使用非强制模式检查，确保不满足条件的健康状态被正确移除
        /// 
        /// 修复问题：Tick(true)强制模式只添加不移除，导致旧存档中的共鸣状态永久残留
        /// 例如：灵能代谢角色在曾经有亢进代谢角色的地图上获得了亢进代谢状态，
        ///       即使亢进代谢角色离开/死亡后，该状态仍会永久保留在存档中
        /// </summary>
        public void ValidateAllConditionalHediffs()
        {
            if (RuntimeInstances == null) return;

            int removedCount = 0;

            foreach (var instance in RuntimeInstances)
            {
                // 使用非强制模式校验，让条件不满足的状态被正确移除
                removedCount += instance.ValidateConditionalHediffs();
            }

        }

        /// <summary>
        /// 全面能力赋予扫描：扫描所有地图上的所有Pawn，确保拥有TraitAbilityExtension的特性都正确赋予了对应的能力
        /// 这是快速开始等场景的最终保障：由于GainTrait补丁在ProgramState非Playing时会跳过事件触发
        /// 导致OnTraitAdded从未被调用，pendingAbilityPawns队列为空，因此需要直接扫描来赋予缺失的能力
        /// 
        /// 修复说明：
        /// - 原版问题：每60tick调用一次时只检查技能是否存在就赋予，但不验证技能合法性
        /// - 修复后：增加对已存在技能的合法性验证，检测可能的孤儿技能并记录警告日志
        /// </summary>
        public void EnsureAllPawnAbilities()
        {
            if (Current.ProgramState != ProgramState.Playing) return;

            var maps = Find.Maps;
            if (maps == null) return;

            int totalGranted = 0;
            int totalOrphanDetected = 0;

            foreach (var map in maps)
            {
                if (map?.mapPawns == null) continue;

                var allPawns = map.mapPawns.AllPawnsSpawned;
                if (allPawns == null) continue;

                foreach (var pawn in allPawns)
                {
                    // 跳过无效Pawn
                    if (pawn == null || pawn.Dead || pawn.Destroyed) continue;
                    // 跳过克隆体，避免赋予能力
                    if (CompAbilityEffect_SelfClone.ClonePawnIDs.Contains(pawn.thingIDNumber)) continue;
                    // abilities组件必须已初始化
                    if (pawn.abilities == null) continue;
                    // 防御：清理 abilities 列表中的 null 元素（原版遍历无 null 防御，会连锁崩溃）
                    if (pawn.abilities.abilities != null)
                    {
                        pawn.abilities.abilities.RemoveAll(a => a == null);
                    }
                    // 必须有特性
                    if (pawn.story?.traits?.allTraits == null) continue;

                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        if (trait == null || trait.Suppressed) continue;

                        var ext = trait.def?.GetModExtension<TraitAbilityExtension>();
                        if (ext == null || ext.abilities == null) continue;

                        foreach (var abilityDef in ext.abilities)
                        {
                            if (abilityDef == null) continue;

                            try
                            {
                                // 防御性检查：确保 abilities 组件和内部列表有效
                                if (pawn.abilities?.abilities == null) continue;
                                
                                // 检查是否已经拥有该技能（添加异常处理）
                                var existingAbility = pawn.abilities.GetAbility(abilityDef);
                                if (existingAbility == null)
                                {
                                    // 技能不存在 → 赋予技能并增加引用计数
                                    Qing_TraitManager.IncrementAbilityRefCount(pawn, abilityDef);
                                    // 赋予技能
                                    pawn.abilities.GainAbility(abilityDef);
                                    totalGranted++;
                                }
                                else
                                {
                                    // 技能已存在 → 验证该技能是否仍然合法（来源特性是否真实存在且未抑制）
                                    bool traitStillExists = pawn.story?.traits?.allTraits?.Any(t =>
                                        t != null && !t.Suppressed && t.def == trait.def) ?? false;

                                    if (!traitStillExists)
                                    {
                                        totalOrphanDetected++;
                                        
                                        // 记录警告：发现可能的孤儿技能（不在这里处理，交给CleanupOrphanedAbilities统一清理）
                                        if (Qing_Mod.Settings?.ShowDebugLog == true)
                                            LogUtil.Warning($"[HediffExtension.EnsureAbilities] 检测到孤儿技能: {pawn.LabelShort} 拥有 {abilityDef.defName}，但来源特性 {trait.def.defName} 已不存在或被抑制");
                                    }
                                }
                            }
                            catch (System.NullReferenceException ex)
                            {
                                // 捕获原版 GetAbility() 可能抛出的空引用异常
                                if (Qing_Mod.Settings?.ShowDebugLog == true)
                                    LogUtil.Warning($"[HediffExtension.EnsureAbilities] 获取技能 {abilityDef.defName} 时发生异常: {ex.Message}，跳过该技能检查");
                                continue;
                            }
                        }
                    }

                    // 清理孤儿技能（关键修复：每次扫描后都执行清理）
                    TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
                }
            }
            
            if (totalOrphanDetected > 0 && Qing_Mod.Settings?.ShowDebugLog == true)
                LogUtil.Warning($"[HediffExtension.EnsureAbilities] 检测到 {totalOrphanDetected} 个孤儿技能（将由CleanupOrphanedAbilities清理）");
        }
    }
}

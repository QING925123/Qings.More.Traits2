using System.Collections.Generic;
using QING_Traits.Utilities;
using QING_Traits.CacheSystem;
using RimWorld;
using Verse;

namespace QING_Traits
{
    internal static class TraitAbilityUtility
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 桥接（1.7 新增，S3 修复）
        ///
        /// pendingAbilityPawns 里存着 Pawn 引用，且只在「abilities 组件尚未初始化」时短暂存在。
        /// 它能被清理纯靠 GameComponent_HediffExtension 里两处手工调用 ClearPendingAbilities()，
        /// 一旦将来新增生命周期入口忘了配对，就会残留上一个存档的 Pawn 引用
        /// （并可能在读档后给错误的角色补发能力）。
        /// 登记进体系后由 ClearAllCaches 统一兜底，且在设置面板可见。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "TraitAbilityPendingQueue";

            public override int ItemCount => pendingAbilityPawns.Count;

            /// <summary>
            /// 作用域：GameState —— 队列内容是当前存档的 Pawn 引用，跨档必须清空
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：103 —— 排在 QING_TraitCache(110) 之前，
            /// 因为「补发能力」应当发生在特性缓存重建之前
            /// </summary>
            public override int ClearPriority => 103;

            /// <summary>
            /// 不统计命中率：这是待处理队列，没有「命中/未命中」语义
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear() => ClearPendingAbilities();
        }

        #endregion

        /// <summary>
        /// 待处理能力赋予队列：存储因 abilities 组件未初始化而延迟处理的Pawn和特性信息
        /// 用于快速开始等场景下确保能力正确赋予
        /// </summary>
        private static readonly List<PendingAbilityData> pendingAbilityPawns = [];

        /// <summary>
        /// 待处理能力数据结构
        /// </summary>
        private class PendingAbilityData(Pawn pawn, TraitDef traitDef, int degree)
        {
            public Pawn pawn = pawn;
            public TraitDef traitDef = traitDef;
            public int degree = degree;
        }

        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            // 检查是否为克隆体，如果是则跳过技能赋予
            // 走 IsClone 而非直接查集合：集合只是索引，读档被清后需用分身 Hediff 自愈
            if (CompAbilityEffect_SelfClone.IsClone(pawn))
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[TraitAbility] {pawn.LabelShort} 是克隆体，跳过技能赋予");
                return;
            }

            var ext = trait.def.GetModExtension<TraitAbilityExtension>();
            if (ext == null || ext.abilities == null) return;

            // 如果 abilities 组件还未初始化，加入待处理队列（关键修复）
            if (pawn.abilities == null)
            {
                // 将该Pawn和特性信息加入待处理队列
                pendingAbilityPawns.Add(new PendingAbilityData(pawn, trait.def, trait.Degree));

                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[TraitAbility] {pawn.LabelShort} 的 abilities 组件未初始化，已加入待处理队列（特性: {trait.def.defName}）");

                return;
            }

            foreach (var abilityDef in ext.abilities)
            {
                GiveAbility(pawn, abilityDef);
            }

            // 显示自定义消息 (仅在通知开启时)
            if (!ext.customAddedMessage.NullOrEmpty() && pawn.Map != null && pawn.Map == Find.CurrentMap && Qing_Mod.Settings.ShowTraitNotifications)
            {
                Messages.Message(ext.customAddedMessage.Translate(pawn.Named("PAWN")), pawn, MessageTypeDefOf.NeutralEvent);
            }
        }

        public static void OnTraitRemoved(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null || pawn.abilities == null) return;

            var ext = trait.def.GetModExtension<TraitAbilityExtension>();
            if (ext == null || ext.abilities == null) return;

            foreach (var abilityDef in ext.abilities)
            {
                TryRemoveAbility(pawn, abilityDef);
            }

            // 关键修复：在特性移除后，检查并清理可能的孤儿技能
            CleanupOrphanedAbilities(pawn);
        }

        /// <summary>
        /// 处理待处理能力赋予队列
        /// 在游戏组件初始化完成后调用，确保快速开始时所有特性能力都能正确赋予
        /// 性能优化：使用倒序遍历 + RemoveAt(i) 实现 O(n) 复杂度（原方案为 O(n²)）
        /// </summary>
        public static void ProcessPendingAbilities()
        {
            if (pendingAbilityPawns.Count == 0) return;

            int processedCount = 0;

            // 倒序遍历：允许在遍历过程中安全移除元素，避免 O(n²) 的 List.Remove() 开销
            for (int i = pendingAbilityPawns.Count - 1; i >= 0; i--)
            {
                var data = pendingAbilityPawns[i];

                // 检查Pawn是否有效且已初始化完成
                if (data.pawn == null || data.pawn.Destroyed || data.pawn.Dead)
                {
                    pendingAbilityPawns.RemoveAt(i);
                    continue;
                }

                // 检查abilities组件是否已初始化
                if (data.pawn.abilities == null)
                {
                    continue; // 仍未初始化，等待下次处理
                }

                // 检查特性是否仍然存在
                if (data.pawn.story?.traits?.allTraits == null)
                {
                    pendingAbilityPawns.RemoveAt(i);
                    continue;
                }

                // 查找对应的特性实例
                Trait targetTrait = data.pawn.story.traits.allTraits.FirstOrDefault(t => t.def == data.traitDef && t.Degree == data.degree);
                if (targetTrait == null)
                {
                    pendingAbilityPawns.RemoveAt(i);
                    continue;
                }

                // 获取特性能力扩展配置
                var ext = targetTrait.def.GetModExtension<TraitAbilityExtension>();
                if (ext == null || ext.abilities == null)
                {
                    pendingAbilityPawns.RemoveAt(i);
                    continue;
                }

                // 检查是否为克隆体，如果是则跳过技能赋予
                if (CompAbilityEffect_SelfClone.IsClone(data.pawn))
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                        LogUtil.Message($"[TraitAbility] {data.pawn.LabelShort} 是克隆体，跳过延迟技能赋予");
                    pendingAbilityPawns.RemoveAt(i); // 移除待处理项
                    continue;
                }

                // 赋予所有能力
                foreach (var abilityDef in ext.abilities)
                {
                    // 检查是否已经拥有该技能（避免重复赋予）
                    if (data.pawn.abilities.GetAbility(abilityDef) == null)
                    {
                        GiveAbility(data.pawn, abilityDef);

                        if (Qing_Mod.Settings.ShowDebugLog)
                            LogUtil.Message($"[TraitAbility] 延迟赋予成功: {data.pawn.LabelShort} 获得技能 {abilityDef.defName}");
                    }
                }

                processedCount++;
                pendingAbilityPawns.RemoveAt(i); // O(1) 移除，整体复杂度 O(n)
            }

            if (processedCount > 0 && Qing_Mod.Settings.ShowDebugLog)
                LogUtil.Message($"[TraitAbility] 待处理队列处理完成: 成功处理 {processedCount} 个角色的能力赋予");
        }

        /// <summary>
        /// 清空待处理能力队列（游戏加载或新游戏时调用）
        /// </summary>
        public static void ClearPendingAbilities()
        {
            pendingAbilityPawns.Clear();
        }

        /// <summary>
        /// 清理孤儿技能：没有对应特性但由本mod添加的技能
        /// 只在遇到本模组管理的非灵能候选后反查来源；残留引用计数不是有效来源。
        /// </summary>
        public static void CleanupOrphanedAbilities(Pawn pawn)
        {
            // 仅清理阶段允许空列表早退，调用方仍需先为没有技能的角色补发能力。
            var abilitiesToCheck = pawn?.abilities?.abilities;
            if (abilitiesToCheck == null || abilitiesToCheck.Count == 0 || pawn.story?.traits?.allTraits == null) return;

            // 用独立标记区分“尚未扫描”和“扫描过但没有来源”，空结果不分配集合。
            bool traitsChecked = false, genesChecked = false;
            HashSet<AbilityDef>? traitAbilityDefs = null, geneAbilityDefs = null;
            List<AbilityDef>? abilitiesToRemove = null;
            foreach (var ability in abilitiesToCheck)
            {
                var def = ability?.def;
                if (def == null) continue;
                int refCount = Qing_TraitManager.GetAbilityRefCount(pawn, def);
                if (refCount <= 0 && def.defName?.StartsWith("QING_") != true) continue;
                if (def.IsPsycast) continue;

                // 同一技能可能由多个特性提供，任一未被抑制的特性都可以保留它。
                if (!traitsChecked)
                {
                    traitsChecked = true;
                    foreach (var trait in pawn.story.traits.allTraits)
                    {
                        if (trait == null || trait.Suppressed) continue;
                        var defs = trait.def?.GetModExtension<TraitAbilityExtension>()?.abilities;
                        if (defs == null) continue;
                        foreach (var provided in defs)
                            if (provided != null) (traitAbilityDefs ??= []).Add(provided);
                    }
                }
                if (traitAbilityDefs?.Contains(def) == true) continue;

                // 只有特性来源缺失时才扫描活跃基因，每次清理至多一次。
                if (!genesChecked)
                {
                    genesChecked = true;
                    var genes = pawn.genes?.GenesListForReading;
                    if (genes != null)
                    {
                        foreach (var gene in genes)
                        {
                            if (gene == null || !gene.Active || gene.def?.abilities == null) continue;
                            foreach (var provided in gene.def.abilities)
                                if (provided != null) (geneAbilityDefs ??= []).Add(provided);
                        }
                    }
                }
                if (geneAbilityDefs?.Contains(def) == true) continue;

                // 维持原有清理顺序：移除首个技能触发回调前，先清掉全部孤儿的残留计数。
                if (refCount > 0) Qing_TraitManager.ResetAbilityRefCount(pawn, def);
                // 遍历期间不修改原技能列表；首次发现需移除的技能才分配临时列表。
                (abilitiesToRemove ??= []).Add(def);
            }

            if (abilitiesToRemove == null) return;
            foreach (var abilityDef in abilitiesToRemove)
            {
                // 特性消失或被抑制后，残留引用计数必须随技能一并清除。
                Qing_TraitManager.ResetAbilityRefCount(pawn, abilityDef);
                pawn.abilities.RemoveAbility(abilityDef);
                PerfMonitor.Add(PerfCounter.AbilityRemoved);
            }
        }

        /// <summary>
        /// 赋予技能（核心方法）
        /// 
        /// 修复说明：
        /// - 增加防御性检查：在赋予技能前验证Pawn状态是否正常
        /// - 增加调试日志：便于追踪技能赋予的来源和时机
        /// </summary>
        internal static void GiveAbility(Pawn pawn, AbilityDef ability)
        {
            if (ability == null) return;

            // 防御性检查：确保Pawn的基本组件已初始化
            if (pawn == null || pawn.abilities == null || pawn.Dead || pawn.Destroyed) return;

            // 防御性检查：确保Pawn有story组件（用于后续的特性验证）
            if (pawn.story?.traits == null) return;

            // 皇权 DLC 适配：如果技能是灵能，且目标没有启灵神经，则赋予 1 级
            if (ModDetectionUtility.IsRoyaltyActive && ability.IsPsycast)
            {
                if (pawn.GetPsylinkLevel() <= 0)
                {
                    pawn.ChangePsylinkLevel(1, true);
                }
            }

            // 增加引用计数
            Qing_TraitManager.IncrementAbilityRefCount(pawn, ability);

            // 如果是第一次添加，且 Pawn 还没有这个技能
            if (pawn.abilities.GetAbility(ability) == null)
            {
                pawn.abilities.GainAbility(ability);
                PerfMonitor.Add(PerfCounter.AbilityGranted);
            }
        }

        internal static void TryRemoveAbility(Pawn pawn, AbilityDef ability)
        {
            if (ability == null) return;

            // 减少引用计数
            int count = Qing_TraitManager.DecrementAbilityRefCount(pawn, ability);

            // 只有当引用计数归零时，才考虑移除
            if (count <= 0)
            {
                // 安全检查：如果该技能由基因强制提供，则不能移除
                if (pawn.genes != null && pawn.genes.GenesListForReading.Any(g => g.Active && g.def.abilities != null && g.def.abilities.Contains(ability)))
                {
                    return;
                }

                // 安全检查：如果是灵能，通常不应由特性移除逻辑直接删除（除非该特性是唯一来源）
                if (ability.IsPsycast)
                {
                    // 灵能通常是永久获得的，除非有特殊逻辑。
                    // 此处我们保守处理：如果计数归零，暂时不强行移除灵能，除非它是专门绑定的非永久技能。
                    // 如果你希望强行移除，请取消下面代码的注释：
                    // pawn.abilities.RemoveAbility(ability);
                    return;
                }

                var abilityInstance = pawn.abilities.GetAbility(ability);
                if (abilityInstance != null)
                {
                    pawn.abilities.RemoveAbility(ability);
                    PerfMonitor.Add(PerfCounter.AbilityRemoved);
                }
            }
        }
    }
}

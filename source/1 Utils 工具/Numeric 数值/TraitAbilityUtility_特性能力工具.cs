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
        /// 性能优化：预构建基因技能集合，将嵌套遍历从 O(技能数×基因数) 降至 O(技能数+基因数)
        /// 
        /// 修复说明：
        /// - 原版问题：当 refCount > 0 时即使没有对应特性也不会清理，导致敌人身上残留QING_技能
        /// - 根本原因：EnsureAllPawnAbilities() 每60tick会累加引用计数，但不会在特性消失时减少
        /// - 修复后：当 refCount > 0 且 !hasCorrespondingTrait 时，强制重置引用计数并移除技能
        /// </summary>
        public static void CleanupOrphanedAbilities(Pawn pawn)
        {
            if (pawn == null || pawn.abilities == null || pawn.story?.traits == null) return;

            // 获取当前所有特性会添加的技能
            var traitAbilityDefs = new HashSet<AbilityDef>();
            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait == null || trait.Suppressed) continue;

                var ext = trait.def.GetModExtension<TraitAbilityExtension>();
                if (ext?.abilities != null)
                {
                    foreach (var abilityDef in ext.abilities)
                    {
                        if (abilityDef != null)
                        {
                            traitAbilityDefs.Add(abilityDef);
                        }
                    }
                }
            }

            // 性能优化：预构建活跃基因提供的技能集合（一次性遍历，后续 O(1) 查找）
            var geneAbilityDefs = new HashSet<AbilityDef>();
            if (pawn.genes != null)
            {
                foreach (var gene in pawn.genes.GenesListForReading)
                {
                    if (gene.Active && gene.def.abilities != null)
                    {
                        foreach (var geneAbility in gene.def.abilities)
                        {
                            if (geneAbility != null)
                            {
                                geneAbilityDefs.Add(geneAbility);
                            }
                        }
                    }
                }
            }

            // 检查所有技能，清理孤儿技能
            var abilitiesToCheck = pawn.abilities.abilities;
            int removedCount = 0;

            // 创建要移除的技能列表，避免在遍历过程中修改集合
            var abilitiesToRemove = new List<AbilityDef>();

            foreach (var ability in abilitiesToCheck)
            {
                if (ability == null || ability.def == null) continue;

                // 检查这个技能是否由本mod的特性添加
                // 1. 检查是否在当前特性的技能列表中
                bool hasCorrespondingTrait = traitAbilityDefs.Contains(ability.def);

                // 2. 检查引用计数
                int refCount = Qing_TraitManager.GetAbilityRefCount(pawn, ability.def);

                // 3. 检查是否是本mod添加的技能（通过技能defName前缀）
                bool isOurModAbility = ability.def.defName.StartsWith("QING_");

                // 判断是否为孤儿技能的条件：
                // - 情况1：技能在我们的mod能力列表中，但没有对应特性
                // - 情况2：技能有引用计数（由我们mod管理），但没有对应特性
                // - 情况3：技能是我们mod的能力，但没有对应特性
                bool isOrphanCandidate = (isOurModAbility || refCount > 0) && !hasCorrespondingTrait;

                if (isOrphanCandidate)
                {
                    // 安全检查：如果该技能由基因强制提供，则不能移除（O(1) HashSet 查找）
                    if (geneAbilityDefs.Contains(ability.def))
                    {
                        continue;
                    }

                    // 安全检查：如果是灵能，通常不应由特性移除逻辑直接删除
                    if (ability.def.IsPsycast)
                    {
                        continue;
                    }

                    // 【关键修复】当 refCount > 0 但没有对应特性时，说明引用计数是残留数据
                    // 这通常发生在以下场景：
                    // 1. 特性被移除/抑制，但 EnsureAllPawnAbilities() 已经累加了引用计数
                    // 2. 敌人被生成时赋予了技能和引用计数，但后来特性因某种原因消失
                    // 
                    // 解决方案：强制重置引用计数为0，然后标记为待移除
                    if (refCount > 0 && !hasCorrespondingTrait)
                    {
                        Qing_TraitManager.ResetAbilityRefCount(pawn, ability.def);
                    }

                    abilitiesToRemove.Add(ability.def);
                }
            }

            // 执行移除操作
            foreach (var abilityDef in abilitiesToRemove)
            {
                // 强制将引用计数归零并移除技能
                Qing_TraitManager.ResetAbilityRefCount(pawn, abilityDef);
                pawn.abilities.RemoveAbility(abilityDef);
                removedCount++;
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
                }
            }
        }
    }
}

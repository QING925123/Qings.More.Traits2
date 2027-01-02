using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
            if (pawn == null || trait == null || trait.Suppressed) return;

            // 检查是否为克隆体，如果是则跳过技能赋予
            // 走 IsClone 而非直接查集合：集合只是索引，读档被清后需用分身 Hediff 自愈
            if (CompAbilityEffect_SelfClone.IsClone(pawn))
            {
                return;
            }

            var ext = trait.def.GetModExtension<TraitAbilityExtension>();
            if (ext == null || ext.abilities == null) return;

            // 如果 abilities 组件还未初始化，加入待处理队列（关键修复）
            if (pawn.abilities == null)
            {
                // 将该Pawn和特性信息加入待处理队列
                pendingAbilityPawns.Add(new PendingAbilityData(pawn, trait.def, trait.Degree));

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
                if (targetTrait == null || targetTrait.Suppressed)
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
                    }
                }

                pendingAbilityPawns.RemoveAt(i); // O(1) 移除，整体复杂度 O(n)
            }
        }

        /// <summary>
        /// 清空待处理能力队列（游戏加载或新游戏时调用）
        /// </summary>
        public static void ClearPendingAbilities()
        {
            pendingAbilityPawns.Clear();
            legacyCandidates = null;
        }

        // 只标记本框架实际创建的技能实例。替换成同名技能后不会继承标记，跨档也不依赖引用计数。
        private static readonly ConditionalWeakTable<Ability, object> granted = new();
        private static readonly object marker = new();

        // 旧档没有授予标记，仅接受本模组定义、明确由特性提供的普通技能。
        // 原版角色能力、第三方能力和可独立学习的灵能不能据此推断来源。
        private static HashSet<AbilityDef> legacyCandidates;

        private static bool LegacyCandidate(AbilityDef def)
        {
            if (def.IsPsycast || def.modContentPack == null) return false;
            if (legacyCandidates == null)
            {
                legacyCandidates = [];
                foreach (var trait in DefDatabase<TraitDef>.AllDefsListForReading)
                {
                    if (!string.Equals(trait.modContentPack?.PackageIdPlayerFacing, "Qing.More.Traits2",
                        System.StringComparison.OrdinalIgnoreCase)) continue;
                    var abilities = trait.GetModExtension<TraitAbilityExtension>()?.abilities;
                    if (abilities == null) continue;
                    foreach (var ability in abilities)
                        if (ability != null && ability.modContentPack == trait.modContentPack && !ability.IsPsycast)
                            legacyCandidates.Add(ability);
                }
            }
            return legacyCandidates.Contains(def);
        }

        internal static void ExposeGrant(Ability ability)
        {
            if (ability.def == null || Scribe.mode is not (LoadSaveMode.Saving or LoadSaveMode.LoadingVars)) return;
            bool owned = granted.TryGetValue(ability, out _);
            bool legacy = LegacyCandidate(ability.def);
            // 无关技能不读写额外字段。灵能等非旧档候选只认显式记录。
            if (!legacy && !owned && (Scribe.mode == LoadSaveMode.Saving ||
                Scribe.loader?.curXmlParent?["qingTraitGranted"] == null)) return;
            // 显式保存旧档候选的 false，避免下次读档把外部授予的同名技能当成特性技能。
            Scribe_Values.Look(ref owned, "qingTraitGranted", legacy, forceSave: owned || legacy);
            if (Scribe.mode == LoadSaveMode.LoadingVars && owned)
                granted.GetValue(ability, static _ => marker);
        }

        private static bool IsManaged(Ability ability) =>
            ability.sourcePrecept == null && granted.TryGetValue(ability, out _);

        /// <summary>核对实际技能实例和全部现存来源，不按名称前缀清除。</summary>
        public static void CleanupOrphanedAbilities(Pawn pawn)
        {
            using var sample = PerfMonitor.Measure(PerfModule.AbilityCleanup);
            var abilitiesToCheck = pawn?.abilities?.abilities;
            if (abilitiesToCheck == null || abilitiesToCheck.Count == 0 ||
                pawn.story?.traits?.allTraits == null) return;

            List<AbilityDef> abilitiesToRemove = null;
            foreach (var ability in abilitiesToCheck)
            {
                var def = ability?.def;
                if (def == null || !IsManaged(ability)) continue;
                int refCount = Qing_TraitManager.GetAbilityRefCount(pawn, def);

                if (IsProvidedByActiveTraits(pawn, def) || IsProvidedByActiveGenes(pawn, def) || AdventurerAbilityUtility.Provides(pawn, def)) continue;

                // 维持原顺序：先清掉全部孤儿的残留计数，再按技能原顺序移除。
                if (refCount > 0) Qing_TraitManager.ResetAbilityRefCount(pawn, def);
                (abilitiesToRemove ??= []).Add(def);
            }

            if (abilitiesToRemove == null) return;
            foreach (var abilityDef in abilitiesToRemove)
            {
                Qing_TraitManager.ResetAbilityRefCount(pawn, abilityDef);
                pawn.abilities.RemoveAbility(abilityDef);
                PerfMonitor.Add(PerfCounter.AbilityRemoved);
            }
        }

        internal static bool IsProvidedByActiveTraits(Pawn pawn, AbilityDef ability)
        {
            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait != null && (!trait.Suppressed || TraitSilence.Suppresses(pawn, trait.def)) &&
                    TraitSilence.Grants(trait, ability))
                    return true;
            }
            return false;
        }

        internal static bool IsProvidedByActiveGenes(Pawn pawn, AbilityDef ability)
        {
            var genes = pawn.genes?.GenesListForReading;
            if (genes == null) return false;
            foreach (var gene in genes)
            {
                if (gene == null || !gene.Active || gene.def?.abilities == null) continue;
                foreach (var provided in gene.def.abilities)
                    if (provided == ability) return true;
            }
            return false;
        }

        /// <summary>
        /// 赋予技能（核心方法）
        /// 
        /// 修复说明：
        /// - 增加防御性检查：在赋予技能前验证Pawn状态是否正常
        /// </summary>
        internal static void GiveAbility(Pawn pawn, AbilityDef ability, bool grantPsylink = true)
        {
            if (ability == null) return;

            // 防御性检查：确保Pawn的基本组件已初始化
            if (pawn == null || pawn.abilities == null || pawn.Dead || pawn.Destroyed) return;

            // 防御性检查：确保Pawn有story组件（用于后续的特性验证）
            if (pawn.story?.traits == null) return;

            // 皇权 DLC 适配：如果技能是灵能，且目标没有启灵神经，则赋予 1 级
            if (grantPsylink && ModDetectionUtility.IsRoyaltyActive && ability.IsPsycast)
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
                var created = pawn.abilities.GetAbility(ability);
                if (created == null) return;
                granted.GetValue(created, static _ => marker);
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
                // 引用计数不随存档保存。读档或编辑器替换特性后，其他来源可能仍在，
                // 误删再补发会丢掉原实例上的冷却和充能。
                if ((pawn.story?.traits?.allTraits != null && IsProvidedByActiveTraits(pawn, ability)) ||
                    IsProvidedByActiveGenes(pawn, ability) || AdventurerAbilityUtility.Provides(pawn, ability))
                {
                    return;
                }

                var abilityInstance = pawn.abilities.GetAbility(ability);
                if (abilityInstance != null && IsManaged(abilityInstance))
                {
                    pawn.abilities.RemoveAbility(ability);
                    PerfMonitor.Add(PerfCounter.AbilityRemoved);
                }
            }
        }
    }
}

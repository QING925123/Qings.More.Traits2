using Verse;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 死亡效果管理器 - 统一通过通用奖励执行器处理所有死亡后效果
    /// </summary>
    public class HediffComp_DeathEffectManager : HediffComp
    {
        public HediffCompProperties_DeathEffectManager Props => (HediffCompProperties_DeathEffectManager)props;

        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            Pawn p = parent?.pawn;
            if (p == null || parent.TryGetComp<HediffComp_TraitSource>()?.HasActiveSource() == false) return;
            if (Props.rewards == null || Props.rewards.Count == 0) return;

            // ===== 【关键修复】在 Notify_PawnDied 被调用的瞬间立刻捕获 Position/Map =====
            // RimWorld 死亡时序：SetDead -> Notify_PawnDied -> 生成Corpse -> DeSpawn(p)
            // 此刻虽然 pawn.Dead=true，但尸体还没DeSpawn，PositionHeld和MapHeld通常还是有效的
            // 但通用奖励执行器的Simple入口用 selfPawn.Spawned 做判断，DeSpawn后就会丢Map
            // 所以这里必须主动抓下来，绕开 Simple 版本的 Spawned 守卫
            IntVec3 position = p.PositionHeld.IsValid ? p.PositionHeld : p.Position;
            Map map = p.MapHeld ?? p.Map;

            // 如果还是拿不到Map（例如pawn还没生成就被销毁），再尝试从 DrawPos/ParentHolder 兜底
            if (map == null && p.SpawnedOrAnyParentSpawned)
            {
                map = p.MapHeld;
            }

            if (map == null || !position.IsValid)
            {
                LogUtil.Warning($"死亡效果触发失败：位置/地图无效（pawn={p.LabelShort}），" +
                                $"死亡效果不会执行。");
                return;
            }

            ExecuteDeathEffects(p, map);
        }

        /// <summary>
        /// 执行死亡奖励列表
        /// 防重入 + 调用通用奖励执行器一行完成所有效果
        /// 显式传入已捕获的 map，避免 Spawned=false 后失效
        /// </summary>
        private void ExecuteDeathEffects(Pawn deadPawn, Map map)
        {
            try
            {
                if (deadPawn == null) return;

                // 防重入：防止同一个pawn的死亡效果被重复触发多次
                if (DeathEffectTracker.IsExecuting(deadPawn.thingIDNumber))
                {
                    return;
                }

                DeathEffectTracker.StartExecution(deadPawn.thingIDNumber);

                // ===== 统一入口：用已保存的 map，而不是奖励执行器的 Simple(selfPawn.Spawned) =====
                // traitHolder = organizer = 死亡的pawn
                // 注意：奖励系统内部 Explosion / VisualEffect / HediffInRadius 三函数的 !Spawned 守卫
                //       已同步放宽为 position.IsValid + map!=null（见奖励执行器代码）
                QING_TraitRewardExecutor.ExecuteRewardList(Props.rewards, deadPawn, deadPawn, map);

                // ===== 触发后移除（一次性状态）=====
                // 必须在奖励执行完之后再移除：复活 / 范围内施加 Hediff 等后续逻辑
                // 仍需要读得到本 Hediff 的信息（如 CompTipStringExtra、skipIfHediff 黑名单）。
                if (Props.removeSelfOnTrigger)
                {
                    RemoveSelfHediff(deadPawn);
                }

                // ===== 触发后移除「来源特性」（一次性收尾）=====
                // 同样必须在奖励执行之后；且刻意放在移除自身之后 ——
                // 先把本状态收干净，再由特性框架做一次幂等兜底清理。
                if (Props.removeSourceTraitOnTrigger)
                {
                    RemoveSourceTrait(deadPawn);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"死亡效果管理器执行错误: {ex}");
            }
            finally
            {
                // 无论成功失败都必须解除防重入，避免状态残留
                if (deadPawn != null)
                {
                    DeathEffectTracker.EndExecution(deadPawn.thingIDNumber);
                }
            }
        }

        /// <summary>
        /// 从角色身上移除本组件所属的 Hediff（触发后一次性收尾）。
        ///
        /// 【为什么就地移除是安全的】HediffSet.Notify_PawnDied 采用倒序 for 遍历，
        /// 移除「当前正在处理的元素」不会破坏尚未访问的索引，因此不会越界 / 跳过。
        /// 【幂等】先 Contains 再移除：兼容「立即复活」场景 —— 复活流程内部
        /// 可能已经整理过 hediffSet（甚至把整个 Hediff 清空），重复移除会抛异常。
        /// </summary>
        private void RemoveSelfHediff(Pawn pawn)
        {
            Hediff self = parent;
            if (self == null || pawn?.health?.hediffSet == null) return;
            if (!pawn.health.hediffSet.hediffs.Contains(self)) return;

            pawn.health.RemoveHediff(self);
        }

        /// <summary>
        /// 移除「挂载了本 Hediff 的来源特性」（触发后一次性收尾）。
        ///
        /// 【两条查找路径】
        ///   路径 1（精确）：读取本 Hediff 上的 HediffComp_TraitSource.sourceTraitDef。
        ///     特性系统在挂载 Hediff 时会动态注入该来源标记并写入源特性，
        ///     据此可精准移除「当初挂它的那一个特性」，不会误伤其他特性 ——
        ///     即使本 Hediff 将来被第二个特性复用也依然安全。
        ///   路径 2（兜底）：来源标记缺失时（旧存档、或本 Hediff 由非特性途径挂载），
        ///     倒序遍历角色特性，反查谁的 TraitHediffExtension 挂载了本 Hediff。
        ///
        /// 【时序安全】本方法在 HediffSet.Notify_PawnDied 的倒序遍历期间被调用，
        /// 而移除特性会连带触发特性框架清理它挂载的 Hediff，但不会出问题：
        ///   - 本 Hediff 通常已被 RemoveSelfHediff 先行移除；
        ///   - 即便未先行移除，倒序 for 遍历中移除当前元素也不会越界 / 跳过；
        ///   - 特性框架的清理使用「先收集再移除」，不会在遍历中修改集合。
        /// </summary>
        private void RemoveSourceTrait(Pawn pawn)
        {
            TraitSet traitSet = pawn?.story?.traits;
            if (traitSet?.allTraits == null) return;

            // ===== 路径 1：来源标记精确反查 =====
            TraitDef sourceTraitDef = parent?.TryGetComp<HediffComp_TraitSource>()?.sourceTraitDef;
            if (sourceTraitDef != null)
            {
                // 倒序遍历：允许在遍历中安全移除
                for (int i = traitSet.allTraits.Count - 1; i >= 0; i--)
                {
                    Trait t = traitSet.allTraits[i];
                    if (t?.def == sourceTraitDef)
                    {
                        SafeRemoveTrait(traitSet, t);
                        break;
                    }
                }
                return;
            }

            // ===== 路径 2：兜底 —— 反查特性配置 =====
            HediffDef selfDef = parent?.def;
            if (selfDef == null) return;

            for (int i = traitSet.allTraits.Count - 1; i >= 0; i--)
            {
                Trait t = traitSet.allTraits[i];
                if (t?.def == null) continue;

                TraitHediffExtension ext = t.def.GetModExtension<TraitHediffExtension>();
                List<HediffApplicationConfig> apps = ext?.hediffApplications;
                if (apps == null) continue;

                for (int j = 0; j < apps.Count; j++)
                {
                    // 只按 hediffDef 比对，不依赖 HediffApplicationConfig 的其他字段
                    if (apps[j]?.hediffDef == selfDef)
                    {
                        SafeRemoveTrait(traitSet, t);
                        return;
                    }
                }
            }
        }

        /// <summary>
        /// 安全移除特性（不在遍历中修改集合、不抛异常打断死亡流程）。
        ///
        /// 【为什么先判 HasTrait】原版 TraitSet.RemoveTrait 在目标不存在时会打印
        /// Log.Warning("Trying to remove ... but ... doesn't have it.")，先判可避免刷日志。
        /// 【为什么包 try/catch】本方法运行在「死亡瞬间」的深层调用栈里，异常绝不能
        /// 向上冒泡打断 Notify_PawnDied 的倒序遍历 —— 否则会连累同一角色身上其他
        /// Hediff 的死亡效果。异常时只记录日志，不做危险降级
        /// （TraitSet.RecacheTraits 是 private，直接改 allTraits 反而会造成缓存不一致）。
        /// </summary>
        private static void SafeRemoveTrait(TraitSet traitSet, Trait trait)
        {
            if (traitSet == null || trait == null || trait.def == null) return;
            if (!traitSet.HasTrait(trait.def)) return;

            try
            {
                traitSet.RemoveTrait(trait);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"死亡效果触发后移除来源特性失败：{trait.def.defName}，{ex}");
            }
        }

        public override string CompTipStringExtra
        {
            get
            {
                var statusLabel = Props.GetStatusLabel();
                if (!statusLabel.NullOrEmpty())
                {
                    return "QING_DeathEffect_Status_Prefix".Translate(statusLabel);
                }
                return base.CompTipStringExtra;
            }
        }
    }

    /// <summary>
    /// 死亡效果防重入追踪器
    /// 同一个pawn的死亡效果在一次SetDead流程中只会被执行一次
    /// </summary>
    public static class DeathEffectTracker
    {
        private static readonly HashSet<int> executingPawns = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让防重入标记接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        ///
        /// 为什么必须清：键是 pawn.thingIDNumber，只在单个存档内唯一。
        /// 若某次异常导致 EndExecution 未执行，标记会永久残留；
        /// 读档后别的 Pawn 复用同一个号时，其死亡效果会被整体跳过（静默失效）。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "DeathEffectReentry";

            public override int ItemCount => executingPawns.Count;

            /// <summary>
            /// 作用域：GameState —— 标记的是本存档内正在执行死亡效果的 Pawn
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：137 —— 纯防重入标记
            /// </summary>
            public override int ClearPriority => 137;

            /// <summary>
            /// 状态存储型缓存：重入保护记号集合，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空防重入标记
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// </summary>
        public static void ClearAll()
        {
            executingPawns.Clear();
        }

        public static bool IsExecuting(int pawnId)
        {
            return executingPawns.Contains(pawnId);
        }

        public static void StartExecution(int pawnId)
        {
            executingPawns.Add(pawnId);
        }

        public static void EndExecution(int pawnId)
        {
            executingPawns.Remove(pawnId);
        }
    }

    /// <summary>
    /// 爆炸防重入追踪器（保留，供奖励系统爆炸效果可能的重入场景兜底）
    /// </summary>
    public static class ExplosionTracker
    {
        private static readonly HashSet<int> explodingPawns = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让爆炸防重入标记接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        /// 理由同 DeathEffectTracker：键是跨存档不唯一的 pawn.thingIDNumber，
        /// 残留会让新存档的 Pawn 被误判为「正在爆炸」而跳过效果。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "ExplosionReentry";

            public override int ItemCount => explodingPawns.Count;

            /// <summary>
            /// 作用域：GameState —— 标记的是本存档内正在爆炸的 Pawn
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：138 —— 与死亡效果标记同批
            /// </summary>
            public override int ClearPriority => 138;

            /// <summary>
            /// 状态存储型缓存：重入保护记号集合，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空爆炸防重入标记
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// </summary>
        public static void ClearAll()
        {
            explodingPawns.Clear();
        }

        public static bool IsExploding(int pawnId)
        {
            return explodingPawns.Contains(pawnId);
        }

        public static void StartExplosion(int pawnId)
        {
            explodingPawns.Add(pawnId);
        }

        public static void EndExplosion(int pawnId)
        {
            explodingPawns.Remove(pawnId);
        }
    }

    /// <summary>
    /// 补丁：防止 Pawn_HealthTracker.SetDead 被重复调用导致的多次死亡效果
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    [QingPatchOwner("Hediff")]
    internal static class DeathEffect_Pawn_HealthTracker_SetDead_Patch
    {
        private static bool Prefix(Pawn_HealthTracker __instance)
        {
            if (GetInstanceField(typeof(Pawn_HealthTracker), __instance, "pawn") is Pawn pawn && pawn.Dead)
            {
                // 已经是Dead状态，跳过重复调用
                return false;
            }
            return true;
        }

        private static object GetInstanceField(Type type, object instance, string fieldName)
        {
            BindingFlags bindFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            FieldInfo field = type.GetField(fieldName, bindFlags);
            return field?.GetValue(instance);
        }
    }

    /// <summary>
    /// 补丁：防止 Thing.Destroy 被重复调用
    /// </summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
    [QingPatchOwner("Hediff")]
    internal static class DeathEffect_Thing_Destroy_Patch
    {
        private static bool Prefix(Thing __instance)
        {
            if (__instance.Destroyed)
            {
                return false;
            }
            return true;
        }
    }
}

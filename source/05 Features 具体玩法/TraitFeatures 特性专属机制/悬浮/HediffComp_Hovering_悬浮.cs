using System.Collections.Generic;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>
    /// 「悬浮」运行期组件
    ///
    /// 职责：
    ///   1. 在挂载 / 卸载 / 生成 / 死亡等生命周期节点上，同步 <see cref="QING_HoverRegistry"/> 名单
    ///   2. 周期性自检（仅刷新自身）
    ///   3. 对非法配置（hoverCellCost &lt;= 0）做一次性回退与警告
    ///
    /// 寻路代价即时读取，宿主状态移除后立即恢复正常寻路。
    /// </summary>
    public class HediffComp_QING_Hovering : HediffComp
    {
        /// <summary>组件属性（快捷访问）</summary>
        public HediffCompProperties_QING_Hovering Props =>
            (HediffCompProperties_QING_Hovering)props;

        /// <summary>
        /// 生效的地形移动代价
        /// 保证 &gt;= 1：原版 PathGrid.CalculatedCostAt 对 0 / 负数有特殊语义，故做下限保护
        /// </summary>
        public int HoverCellCost => Mathf.Max(1, Props.hoverCellCost);

        /// <summary>自检间隔（tick）：仅刷新当前角色</summary>
        private const int RefreshIntervalTicks = 250;

        /// <summary>
        /// 组件挂载后：登记到悬浮名单，并校验配置
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);

            QING_HoverRegistry.Rebuild(Pawn);

            if (Props.hoverCellCost <= 0)
            {
                LogUtil.Warning(
                    "悬浮",
                    $"hoverCellCost 配置为 {Props.hoverCellCost}（无效值），已自动回退为 1。" +
                    $"请检查 XML 配置。宿主：{Pawn?.LabelShort ?? "未知"}");
            }
        }

        /// <summary>
        /// 组件移除后：重新结算名单
        /// 采用「整体重算」而非直接移除，以正确处理同一 Pawn 身上存在多个悬浮组件的情况
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();

            QING_HoverRegistry.Rebuild(Pawn);
        }

        /// <summary>
        /// Pawn 死亡：不再参与寻路，直接摘除名单
        /// </summary>
        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            QING_HoverRegistry.Remove(Pawn);
        }

        /// <summary>
        /// Pawn 被击杀：与死亡同处理
        /// </summary>
        public override void Notify_PawnKilled()
        {
            base.Notify_PawnKilled();

            QING_HoverRegistry.Remove(Pawn);
        }

        /// <summary>
        /// Pawn 重新出现在地图上（例如从远行队返回、被复活）：重新登记
        /// </summary>
        public override void Notify_Spawned()
        {
            base.Notify_Spawned();

            QING_HoverRegistry.Rebuild(Pawn);
        }

        /// <summary>
        /// 周期自检：刷新本人的悬浮状态
        /// </summary>
        public override void CompPostTickInterval(ref float severityAdjustment, int delta)
        {
            base.CompPostTickInterval(ref severityAdjustment, delta);

            if (!Pawn.IsHashIntervalTick(RefreshIntervalTicks, delta))
                return;

            QING_HoverRegistry.Rebuild(Pawn);
        }
    }

    /// <summary>
    /// 悬浮名单注册表（性能门控）
    ///
    /// 为什么需要它：
    ///   <c>Pawn_PathFollower.GetPawnCellBaseCostOverride</c> 在寻路时会对**每一个格子**调用。
    ///   若每次都遍历 hediffSet 查找悬浮组件，寻路热路径会被显著拖慢。
    ///   因此这里维护一份「悬浮 Pawn → 生效代价」的字典，
    ///   补丁侧只需一次 O(1) 查表即可放行或拦截。
    ///
    /// 同步策略（写入侧）：
    ///   - 组件挂载 / 卸载 / Pawn 生成 → 立即 Rebuild（整体重算，可正确处理多组件叠加取最小值）
    ///   - Pawn 死亡 / 被击杀           → 立即 Remove
    ///   - 每 RefreshIntervalTicks 自检 → Rebuild；统一调度器独立清理失效条目
    ///
    /// 说明：本注册表只保存「当前确有悬浮组件的 Pawn」，条目数量极少，
    /// 因此字典开销可以忽略；且补丁侧查询时仍会复核 Pawn 是否真的在地图上。
    /// </summary>
    internal static class QING_HoverRegistry
    {
        private static readonly object syncRoot = new();

        /// <summary>悬浮 Pawn → 生效的地形移动代价</summary>
        private static readonly Dictionary<Pawn, int> hoverCosts = new Dictionary<Pawn, int>();

        /// <summary>清理失效引用时的临时容器（复用，避免频繁 GC）</summary>
        private static readonly List<Pawn> staleBuffer = new List<Pawn>();

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让注册表接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        ///
        /// 为什么必须清：字典键含 Pawn 引用，读档后旧存档的 Pawn 对象已无意义，
        /// 却仍被本字典强引用而无法被 GC 回收；虽有周期自检自愈，
        /// 但读档瞬间若旧 Pawn 尚未被标记 Destroyed / Dead，就可能短暂命中错误条目。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "HoverRegistry";

            public override int ItemCount
            {
                get { lock (syncRoot) return hoverCosts.Count; }
            }

            /// <summary>
            /// 作用域：GameState —— 记录的是本存档内「哪些 Pawn 正在悬浮」
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：131 —— 寻路热路径用的名单，无依赖，靠后即可
            /// </summary>
            public override int ClearPriority => 131;

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空悬浮名单
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// 不会丢失状态：Pawn 下次被需要时会由组件重新 Rebuild 写回；
        /// 补丁侧查询也会复核 Pawn 是否真的在地图上，清空期间最多短暂失去寻路减免。
        /// </summary>
        public static void ClearAll()
        {
            lock (syncRoot)
            {
                hoverCosts.Clear();
                staleBuffer.Clear();
            }
        }

        /// <summary>
        /// 热路径查询：该 Pawn 当前是否享受悬浮，以及生效代价
        ///
        /// 调用方：Patch_悬浮_地形移动消耗（寻路热路径，每格调用一次）
        /// 因此本方法必须保持零堆分配、无 LINQ、尽早返回。
        /// </summary>
        /// <param name="pawn">待查询的 Pawn</param>
        /// <param name="cost">输出：生效的地形移动代价</param>
        /// <returns>命中悬浮名单且 Pawn 正在地图上活动时为 true</returns>
        public static bool TryGetCellCost(Pawn pawn, out int cost)
        {
            lock (syncRoot)
            {
                cost = 0;

                if (pawn == null)
                    return false;

                if (!hoverCosts.TryGetValue(pawn, out int cachedCost))
                {
                    // 命中率打点：本方法是寻路热路径（每格一次），
                    // 打点只是两次静态字段自增，开销可忽略，因此照常接入统计
                    CacheManagerImpl.Instance.RecordMiss();
                    return false;
                }

                CacheManagerImpl.Instance.RecordHit();

                // 只有「正在地图上活动」的 Pawn 才参与寻路
                // （远行队 / 已销毁 / 未生成的 Pawn 一律放行给原版逻辑）
                if (!pawn.Spawned || pawn.Map == null)
                    return false;

                cost = cachedCost;
                return true;
            }
        }

        /// <summary>
        /// 整体重算指定 Pawn 的悬浮代价
        /// 命中多个悬浮组件时取最小值（对佩戴者更有利，符合项目既有约定）
        /// </summary>
        public static void Rebuild(Pawn pawn)
        {
            lock (syncRoot)
            {
                if (pawn == null)
                    return;

                int? best = FindMinHoverCost(pawn);

                if (best.HasValue)
                    hoverCosts[pawn] = best.Value;
                else
                    hoverCosts.Remove(pawn);
            }
        }

        /// <summary>
        /// 直接摘除指定 Pawn 的名单条目
        /// </summary>
        public static void Remove(Pawn pawn)
        {
            lock (syncRoot)
            {
                if (pawn != null)
                    hoverCosts.Remove(pawn);
            }
        }

        /// <summary>
        /// 清理失效引用：已销毁 / 已死亡 / 健康状态已脱离的 Pawn 不应长期占用条目
        /// 由统一调度器每 250 tick 调用一次，最后一个组件离场后仍能清理
        /// </summary>
        public static void PruneStaleEntries()
        {
            lock (syncRoot)
            {
                if (hoverCosts.Count == 0)
                    return;

                staleBuffer.Clear();

                foreach (KeyValuePair<Pawn, int> pair in hoverCosts)
                {
                    Pawn pawn = pair.Key;
                    if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.health == null)
                        staleBuffer.Add(pawn);
                }

                for (int i = 0; i < staleBuffer.Count; i++)
                {
                    hoverCosts.Remove(staleBuffer[i]);
                }

                staleBuffer.Clear();
            }
        }

        /// <summary>
        /// 扫描佩戴者的全部 HediffComp，取最小的悬浮代价
        /// 性能约定：手写 for 循环、零堆分配，仅在生命周期节点与自检时调用
        /// </summary>
        private static int? FindMinHoverCost(Pawn pawn)
        {
            // 防御性空值检查：health / hediffSet / hediffs 任一为 null 都直接退出
            var hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null)
                return null;

            int? best = null;

            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is not HediffWithComps hediff || TraitSilence.Suppresses(hediff))
                    continue;

                var comps = hediff.comps;
                if (comps == null)
                    continue;

                for (int j = 0; j < comps.Count; j++)
                {
                    if (comps[j] is not HediffComp_QING_Hovering hovering)
                        continue;

                    int cost = hovering.HoverCellCost;
                    if (!best.HasValue || cost < best.Value)
                        best = cost;
                }
            }

            return best;
        }
    }
}

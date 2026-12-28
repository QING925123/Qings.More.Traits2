using System.Collections.Generic;
using Verse;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    /// <summary>记录每位成员的实际档位。只有档位变化才重算全局效果，属性查询不扫描角色。</summary>
    internal static class BondStageState
    {
        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 桥接（1.7 新增，S1/S3 修复）
        ///
        /// 【为什么要进缓存体系】
        /// activeBonds 是纯运行时状态，其键是 pawn.thingIDNumber，而 thingIDNumber 在新存档中
        /// 会被重用。此前它完全不在 CacheRegistry 管辖内，唯一的清理入口是
        /// GlobalBondScanCache.RegisterToScheduler() 里那句手工 ClearAll()；而那里有个 static
        /// 幂等标记，进程内第二次进游戏起就再也不会执行 —— 羁绊阶级会跨档串味。
        /// 登记进体系后，它与其它 GameState 缓存一样跟随 ClearAllCaches 清理：
        /// FinalizeInit / StartedNewGame / LoadedGame 三处都会覆盖到，且在设置面板可见。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "BondStageState";

            /// <summary>
            /// 真实条目数：所有 Pawn 分组下的羁绊 条目总和
            /// （不用 LINQ，避免在设置面板每帧取值时产生迭代器分配）
            /// </summary>
            public override int ItemCount
            {
                get
                {
                    int total = 0;
                    foreach (var pair in activeBonds)
                    {
                        var pawns = pair.Value;
                        if (pawns != null)
                            total += pawns.Count;
                    }
                    return total;
                }
            }

            /// <summary>
            /// 作用域：GameState —— 纯游戏内运行时状态，读档/开档必须清空
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：115 —— 排在 QING_TraitCache(110) 之后、GlobalBondScanCache(120) 之前，
            /// 因为后者派生自本状态（先清源状态，再清派生结果）
            /// </summary>
            public override int ClearPriority => 115;

            /// <summary>
            /// 不统计命中率：本类是被动状态容器（羁绊 Comp 写入、补丁读取），
            /// 没有「命中/未命中」语义，强行打点只会制造假的 0% 命中率
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear() => ClearAll();
        }

        #endregion

        private static readonly Dictionary<int, Dictionary<HediffDef, BondStageConfig>> activeBonds = [];
        private static readonly Dictionary<BondStageConfig, int> holders = [];
        private static readonly Dictionary<System.Type, float> global = [];

        internal static float Global<T>() where T : BondEffect =>
            global.TryGetValue(typeof(T), out var value) ? value : 0f;

        internal static HediffDef Source<T>(Pawn pawn) where T : BondEffect
        {
            if (pawn != null && activeBonds.TryGetValue(pawn.thingIDNumber, out var bonds))
                foreach (var pair in bonds)
                    foreach (var effect in pair.Value.effects)
                        if (effect is T) return pair.Key;
            return null;
        }

        internal static void UpdateStage(Pawn pawn, HediffDef def, BondStageConfig stage)
        {
            if (pawn == null || def == null) return;
            int id = pawn.thingIDNumber;
            if (!activeBonds.TryGetValue(id, out var bonds))
            {
                if (stage == null) return;
                activeBonds.Add(id, bonds = []);
            }
            bonds.TryGetValue(def, out var previous);
            if (previous == stage) return;
            bool changed = false;
            if (previous != null && --holders[previous] == 0)
                changed = holders.Remove(previous);
            if (stage == null)
            {
                bonds.Remove(def);
                if (bonds.Count == 0) activeBonds.Remove(id);
            }
            else
            {
                bonds[def] = stage;
                holders.TryGetValue(stage, out int count);
                holders[stage] = count + 1;
                changed |= count == 0;
            }
            // 只有首位成员加入或最后一位离开才改变有效档位集合。
            if (!changed) return;
            global.Clear();
            foreach (var level in holders.Keys)
                foreach (var effect in level.effects)
                {
                    if (effect == null || !effect.Valid) continue;
                    var type = effect.GetType();
                    global.TryGetValue(type, out float value);
                    if (effect.GlobalValue > value) global[type] = effect.GlobalValue;
                }
        }

        public static void ClearAll()
        {
            activeBonds.Clear();
            holders.Clear();
            global.Clear();
        }
    }
}

using System;
using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 元气·活力光环管理器
    ///
    /// 核心机制：
    /// - 每隔固定时间检测一次
    /// - 只扫描殖民者和囚犯（跳过动物、敌人、访客）
    /// - 对每个持有者，使用 GenRadial 获取半径内的Pawn
    /// - 给范围内 Pawn 添加 Thought_Memory
    ///
    /// 性能优化：
    /// - 250tick间隔检测（约10秒1次）
    /// - 5格范围限制（近距离感染）
    /// - 只遍历相关Pawn（殖民者+囚犯）
    /// - stackLimit=1避免重复添加
    ///
    /// </summary>
    public class GameComponent_YQ_元气管理器(Game game) : GameComponent
    {
        #region 常量定义

        private const int CHECK_INTERVAL = 250;
        private const float AURA_RANGE = 5f;

        #endregion

        #region 字段

        private readonly Game game = game;

        private ThoughtDef vitalityAuraDef;

        #endregion
        #region 构造函数

        #endregion

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每250tick调用
        /// 替代原来的 GameComponentTick
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_YQ_元气管理器>()?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑
        /// </summary>
        private void DoTickInternal()
        {
            if (Current.Game == null || Find.TickManager == null)
                return;

            if (vitalityAuraDef == null)
            {
                vitalityAuraDef = DefDatabase<ThoughtDef>.GetNamedSilentFail("QING_YQ_VitalityAura");
                if (vitalityAuraDef == null)
                    return;
            }

            CheckAllMapsForVitalityAura();
        }

        #region 核心逻辑

        private void CheckAllMapsForVitalityAura()
        {
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map == null) continue;

                CheckMapForVitalityAura(map);
            }
        }

        private void CheckMapForVitalityAura(Map map)
        {
            var relevantPawns = GetRelevantPawns(map);
            // 池化后永远不为 null（只是可能为空列表），所以这里不再需要 null 检查
            if (relevantPawns.Count == 0) return;

            for (int i = 0; i < relevantPawns.Count; i++)
            {
                Pawn vitalitySource = relevantPawns[i];
                if (vitalitySource == null || vitalitySource.Dead || !vitalitySource.Spawned)
                    continue;

                if (!QING_TraitCache.HasTrait(vitalitySource, "QING_YQ"))
                    continue;

                ApplyVitalityAuraToNearbyPawns(vitalitySource, relevantPawns);
            }
        }

        /// <summary>
        /// 相关 Pawn 的复用缓冲。GetRelevantPawns 每次调用都会清空并重填这个列表，
        /// 避免每 250t 都 new 一个 List 造成的 GC 压力（原实现每次调用都 `List&lt;Pawn&gt; result = [];`）。
        ///
        /// 安全前提：调用方只在本方法返回后「只读遍历」该列表，且不会在遍历过程中再次调用
        /// GetRelevantPawns —— 当前唯一的调用链 CheckMapForVitalityAura → 遍历 →
        /// ApplyVitalityAuraToNearbyPawns（只读）满足这个前提。
        /// 若将来要新增会嵌套调用 GetRelevantPawns 的路径，必须改用独立列表，否则会踩到自己的数据。
        /// </summary>
        private readonly List<Pawn> relevantPawnsBuffer = [];

        /// <summary>
        /// 获取需要检测的相关Pawn（只包含殖民者+囚犯）
        /// 避免遍历所有Pawn（动物、敌人、访客等）
        /// </summary>
        /// <returns>复用的内部缓冲区，调用方不得持有其引用跨帧使用，也不得在遍历时重入本方法</returns>
        private List<Pawn> GetRelevantPawns(Map map)
        {
            relevantPawnsBuffer.Clear();

            var freeColonists = map.mapPawns.FreeColonistsSpawned;
            if (freeColonists != null)
            {
                for (int i = 0; i < freeColonists.Count; i++)
                    relevantPawnsBuffer.Add(freeColonists[i]);
            }

            var prisoners = map.mapPawns.PrisonersOfColonySpawned;
            if (prisoners != null)
            {
                for (int i = 0; i < prisoners.Count; i++)
                    relevantPawnsBuffer.Add(prisoners[i]);
            }

            return relevantPawnsBuffer;
        }

        private void ApplyVitalityAuraToNearbyPawns(Pawn source, List<Pawn> relevantPawns)
        {
            IntVec3 centerPos = source.Position;
            float rangeSquared = AURA_RANGE * AURA_RANGE;

            for (int i = 0; i < relevantPawns.Count; i++)
            {
                Pawn otherPawn = relevantPawns[i];

                if (otherPawn == source)
                    continue;

                if (otherPawn.Dead || !otherPawn.Spawned)
                    continue;

                if ((otherPawn.Position - centerPos).LengthHorizontalSquared > rangeSquared)
                    continue;

                TryGiveOrRefreshVitalityMemory(otherPawn, source);
            }
        }

        private void TryGiveOrRefreshVitalityMemory(Pawn target, Pawn source)
        {
            try
            {
                if (target.needs?.mood?.thoughts == null)
                    return;

                target.needs.mood.thoughts.memories.TryGainMemory(vitalityAuraDef, source);
            }
            catch (Exception ex)
            {
                LogUtil.ErrorOnce($"[QING_Traits] 元气光环应用失败: {ex.Message}", 987654321);
            }
        }

        #endregion
    }
}

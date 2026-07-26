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
            if (relevantPawns == null) return;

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
        /// 获取需要检测的相关Pawn（只包含殖民者+囚犯）
        /// 避免遍历所有Pawn（动物、敌人、访客等）
        /// </summary>
        private List<Pawn> GetRelevantPawns(Map map)
        {
            List<Pawn> result = [];

            var freeColonists = map.mapPawns.FreeColonistsSpawned;
            if (freeColonists != null)
            {
                for (int i = 0; i < freeColonists.Count; i++)
                    result.Add(freeColonists[i]);
            }

            var prisoners = map.mapPawns.PrisonersOfColonySpawned;
            if (prisoners != null)
            {
                for (int i = 0; i < prisoners.Count; i++)
                    result.Add(prisoners[i]);
            }

            return result;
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

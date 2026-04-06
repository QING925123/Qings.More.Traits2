using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 特性缓存系统 - 用于缓存特性检查结果和特性效果计算，提高性能
    /// </summary>
    public static class TraitCacheSystem
    {
        // === 缓存定义 ===

        /// <summary>
        /// 特性检查缓存：Pawn -> (特性字典, 最后更新帧数)
        /// 用于缓存Pawn是否拥有特定特性的检查结果
        /// </summary>
        private static Dictionary<Pawn, (Dictionary<string, bool> traits, int lastUpdateTick)> traitCheckCache = new Dictionary<Pawn, (Dictionary<string, bool>, int)>();

        /// <summary>
        /// 特性效果缓存：Pawn -> (效果字典, 最后更新帧数)
        /// 用于缓存特性效果的计算结果
        /// </summary>
        private static Dictionary<Pawn, (Dictionary<string, object> effects, int lastUpdateTick)> traitEffectsCache = new Dictionary<Pawn, (Dictionary<string, object>, int)>();

        /// <summary>
        /// 缓存更新间隔（帧数）
        /// </summary>
        private const int CACHE_UPDATE_INTERVAL = 120; // 每2秒更新一次

        // === 公共方法 ===

        /// <summary>
        /// 检查Pawn是否拥有特定特性（带缓存）
        /// </summary>
        /// <param name="pawn">要检查的Pawn</param>
        /// <param name="traitDefName">特性的defName</param>
        /// <returns>是否拥有该特性</returns>
        public static bool HasTrait(Pawn pawn, string traitDefName)
        {
            if (pawn == null || pawn.story?.traits == null)
                return false;

            int currentTick = Find.TickManager.TicksGame;

            // 检查缓存是否存在且未过期
            if (traitCheckCache.TryGetValue(pawn, out var cached) && currentTick - cached.lastUpdateTick < CACHE_UPDATE_INTERVAL)
            {
                if (cached.traits.TryGetValue(traitDefName, out bool result))
                {
                    return result;
                }
            }

            // 重新检查
            TraitDef traitDef = DefDatabase<TraitDef>.GetNamedSilentFail(traitDefName);
            bool hasTrait = traitDef != null && pawn.story.traits.HasTrait(traitDef);

            // 更新缓存
            UpdateTraitCache(pawn, traitDefName, hasTrait, currentTick);

            return hasTrait;
        }

        /// <summary>
        /// 检查Pawn是否拥有特定特性（带缓存，使用TraitDef）
        /// </summary>
        /// <param name="pawn">要检查的Pawn</param>
        /// <param name="traitDef">特性定义</param>
        /// <returns>是否拥有该特性</returns>
        public static bool HasTrait(Pawn pawn, TraitDef traitDef)
        {
            if (pawn == null || traitDef == null)
                return false;

            return HasTrait(pawn, traitDef.defName);
        }

        /// <summary>
        /// 获取特性效果（带缓存）
        /// </summary>
        /// <typeparam name="T">效果类型</typeparam>
        /// <param name="pawn">Pawn</param>
        /// <param name="effectKey">效果键值</param>
        /// <param name="calculateFunc">计算函数</param>
        /// <returns>特性效果值</returns>
        public static T GetTraitEffect<T>(Pawn pawn, string effectKey, System.Func<T> calculateFunc)
        {
            if (pawn == null)
                return default;

            int currentTick = Find.TickManager.TicksGame;

            // 检查缓存是否存在且未过期
            if (traitEffectsCache.TryGetValue(pawn, out var cached) && currentTick - cached.lastUpdateTick < CACHE_UPDATE_INTERVAL)
            {
                if (cached.effects.TryGetValue(effectKey, out var cachedValue))
                {
                    return (T)cachedValue;
                }
            }

            // 重新计算
            T result = calculateFunc();

            // 更新缓存
            UpdateTraitEffectCache(pawn, effectKey, result, currentTick);

            return result;
        }

        /// <summary>
        /// 清理Pawn的特性检查缓存
        /// 当Pawn的特性发生变化时调用
        /// </summary>
        /// <param name="pawn">要清理缓存的Pawn</param>
        public static void ClearTraitCheckCache(Pawn pawn)
        {
            if (pawn == null)
                return;

            traitCheckCache.Remove(pawn);
        }

        /// <summary>
        /// 清理Pawn的特性效果缓存
        /// 当Pawn的特性发生变化时调用
        /// </summary>
        /// <param name="pawn">要清理缓存的Pawn</param>
        public static void ClearTraitEffectsCache(Pawn pawn)
        {
            if (pawn == null)
                return;

            traitEffectsCache.Remove(pawn);
        }

        /// <summary>
        /// 清理Pawn的所有缓存
        /// 当Pawn的特性发生变化时调用
        /// </summary>
        /// <param name="pawn">要清理缓存的Pawn</param>
        public static void ClearPawnCaches(Pawn pawn)
        {
            if (pawn == null)
                return;

            ClearTraitCheckCache(pawn);
            ClearTraitEffectsCache(pawn);
        }

        /// <summary>
        /// 清理所有缓存
        /// 用于游戏初始化或特殊情况
        /// </summary>
        public static void ClearAllCaches()
        {
            traitCheckCache.Clear();
            traitEffectsCache.Clear();
        }

        /// <summary>
        /// 清理无效的缓存项
        /// 移除已死亡、已销毁或无效的Pawn的缓存
        /// </summary>
        public static void CleanupInvalidCaches()
        {
            // 清理特性检查缓存
            var invalidPawnsCheck = new System.Collections.Generic.List<Pawn>();
            foreach (var pair in traitCheckCache)
            {
                if (!IsPawnValid(pair.Key))
                {
                    invalidPawnsCheck.Add(pair.Key);
                }
            }
            foreach (var pawn in invalidPawnsCheck)
            {
                traitCheckCache.Remove(pawn);
            }

            // 清理特性效果缓存
            var invalidPawnsEffects = new System.Collections.Generic.List<Pawn>();
            foreach (var pair in traitEffectsCache)
            {
                if (!IsPawnValid(pair.Key))
                {
                    invalidPawnsEffects.Add(pair.Key);
                }
            }
            foreach (var pawn in invalidPawnsEffects)
            {
                traitEffectsCache.Remove(pawn);
            }
        }

        /// <summary>
        /// 检查Pawn是否有效
        /// </summary>
        /// <param name="pawn">Pawn</param>
        /// <returns>是否有效</returns>
        private static bool IsPawnValid(Pawn pawn)
        {
            return pawn != null && !pawn.Dead && pawn.Spawned && pawn.Map != null;
        }

        // === 私有方法 ===

        /// <summary>
        /// 更新特性检查缓存
        /// </summary>
        /// <param name="pawn">Pawn</param>
        /// <param name="traitDefName">特性defName</param>
        /// <param name="hasTrait">是否拥有该特性</param>
        /// <param name="currentTick">当前帧数</param>
        private static void UpdateTraitCache(Pawn pawn, string traitDefName, bool hasTrait, int currentTick)
        {
            if (!traitCheckCache.TryGetValue(pawn, out var cached))
            {
                cached = (new Dictionary<string, bool>(), currentTick);
                traitCheckCache[pawn] = cached;
            }

            cached.traits[traitDefName] = hasTrait;
            traitCheckCache[pawn] = (cached.traits, currentTick);
        }

        /// <summary>
        /// 更新特性效果缓存
        /// </summary>
        /// <param name="pawn">Pawn</param>
        /// <param name="effectKey">效果键值</param>
        /// <param name="effectValue">效果值</param>
        /// <param name="currentTick">当前帧数</param>
        private static void UpdateTraitEffectCache(Pawn pawn, string effectKey, object effectValue, int currentTick)
        {
            if (!traitEffectsCache.TryGetValue(pawn, out var cached))
            {
                cached = (new Dictionary<string, object>(), currentTick);
                traitEffectsCache[pawn] = cached;
            }

            cached.effects[effectKey] = effectValue;
            traitEffectsCache[pawn] = (cached.effects, currentTick);
        }

        /// <summary>
        /// 当Pawn的特性发生变化时调用
        /// </summary>
        /// <param name="pawn">特性发生变化的Pawn</param>
        public static void OnTraitChanged(Pawn pawn)
        {
            ClearPawnCaches(pawn);
        }

        /// <summary>
        /// 当Pawn死亡时调用
        /// </summary>
        /// <param name="pawn">死亡的Pawn</param>
        public static void OnPawnDeath(Pawn pawn)
        {
            ClearPawnCaches(pawn);
        }

        /// <summary>
        /// 当Pawn被移除时调用
        /// </summary>
        /// <param name="pawn">被移除的Pawn</param>
        public static void OnPawnRemoved(Pawn pawn)
        {
            ClearPawnCaches(pawn);
        }
    }
}

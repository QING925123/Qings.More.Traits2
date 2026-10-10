using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using QING_Traits.CacheSystem;

namespace QING_Traits
{
    // ====================================================================
    //  精神状态免疫工具类
    //  用途：提供特效展示、冷却管理等公共静态方法
    //  被Harmony补丁和组件共同调用
    // ====================================================================

    /// <summary>
    /// 精神状态免疫系统工具类
    /// 集中管理飘字特效、冷却控制等公共逻辑
    /// </summary>
    public static class ImmunityUtility_免疫工具类
    {
        // ----------------------------------------------------------------
        //  常量定义
        // ----------------------------------------------------------------

        /// <summary>同一Pawn+同一状态的最短显示间隔（tick），约10秒</summary>
        private const int 显示冷却刻度 = 600;

        /// <summary>缓存清理周期（tick），约60秒</summary>
        private const int 缓存清理周期刻度 = 3600;

        /// <summary>过期条目保留时间（tick），约100秒</summary>
        private const int 过期清理阈值刻度 = 6000;

        // ----------------------------------------------------------------
        //  反射字段缓存
        // ----------------------------------------------------------------

        /// <summary>MentalStateHandler.pawn字段的反射引用（避免重复查找）</summary>
        private static FieldInfo _pawnField;

        // ----------------------------------------------------------------
        //  冷却管理字典
        // ----------------------------------------------------------------

        /// <summary>
        /// 飘字冷却字典
        /// Key: Pawn+状态标识对
        /// Value: 上次显示时的游戏tick
        /// 用于防止同一状态频繁刷屏
        /// </summary>
        private static readonly Dictionary<Pair<Pawn, string>, int> 冷却字典 = [];

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让冷却字典接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
        ///
        /// 为什么必须清：
        ///   1. 键里含 Pawn 引用 → 旧存档的 Pawn 会被本字典一直强引用，无法被 GC 回收；
        ///   2. 读档后 TickManager.TicksGame 会回退，`当前Tick - 上次显示Tick` 长期为负，
        ///      「过期清理」条件永不成立，条目会永久留存（相当于慢性内存泄漏）。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "MentalImmunityCooldown";

            public override int ItemCount => 冷却字典.Count;

            /// <summary>
            /// 作用域：GameState —— 记录的是「本存档内某 Pawn 上次飘字时刻」
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：130 —— 纯记录型字典，无依赖，靠后即可
            /// </summary>
            public override int ClearPriority => 130;

            /// <summary>
            /// 状态存储型缓存：只记录「上次飘字 tick」，没有命中率概念
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Clear()
            {
                ClearAllCooldowns();
            }
        }

        #endregion

        /// <summary>
        /// 清空全部飘字冷却记录
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// 清空不会造成副作用：下一次触发时只是可能立即飘字一次，属预期行为。
        /// </summary>
        public static void ClearAllCooldowns()
        {
            冷却字典.Clear();
        }

        // ----------------------------------------------------------------
        //  初始化方法
        // ----------------------------------------------------------------

        /// <summary>
        /// 初始化反射字段缓存
        /// 应在Mod加载阶段或[HarmonyPrepare]中调用一次
        /// </summary>
        public static void 初始化()
        {
            if (_pawnField == null)
            {
                _pawnField = AccessTools.Field(typeof(MentalStateHandler), "pawn");
            }
        }

        /// <summary>
        /// 从MentalStateHandler实例中获取所属Pawn
        /// 使用反射访问私有字段pawn
        /// </summary>
        /// <param name="handler">精神状态处理器实例</param>
        /// <returns>所属Pawn，失败时返回null</returns>
        public static Pawn 获取HandlerPawn(MentalStateHandler handler)
        {
            if (_pawnField == null || handler == null)
                return null;

            return _pawnField.GetValue(handler) as Pawn;
        }

        // ----------------------------------------------------------------
        //  特效展示方法
        // ----------------------------------------------------------------

        /// <summary>
        /// 发送免疫消息弹窗（替代飘字）
        /// 在消息栏显示"免疫(来源): 状态名"
        /// 包含冷却检查，防止同一状态频繁刷消息
        /// </summary>
        /// <param name="pawn">目标Pawn</param>
        /// <param name="stateDef">被拦截的精神状态定义（用于构建显示文本）</param>
        /// <param name="sourceName">免疫来源名称（如Hediff标签）</param>
        public static void 发送免疫消息(
            Pawn pawn,
            MentalStateDef stateDef,
            string sourceName)
        {
            // 安全检查链
            if (pawn == null)
                return;

            // 构建唯一标识（用于冷却去重）
            string 标识 = stateDef != null ? stateDef.defName : sourceName;
            if (string.IsNullOrEmpty(标识))
                return;

            // 冷却检查：防止频繁刷消息
            var key = new Pair<Pawn, string>(pawn, 标识);
            int 当前Tick = Find.TickManager.TicksGame;

            if (冷却字典.TryGetValue(key, out int 上次显示Tick) && 当前Tick - 上次显示Tick < 显示冷却刻度)
            {
                return; // 冷却期内，跳过发送
            }

            // 更新冷却记录
            冷却字典[key] = 当前Tick;

            // 构建消息文本
            string 消息文本;
            if (stateDef != null)
            {
                string 来源 = string.IsNullOrEmpty(sourceName)
                    ? "QING_MentalImmunity.UnknownSource".Translate()
                    : sourceName;
                消息文本 = "QING_MentalImmunity.Immune".Translate(来源, stateDef.label);
            }
            else
            {
                消息文本 = "QING_MentalImmunity.Immune".Translate(sourceName, "");
            }

            // 发送中性事件消息（显示在消息栏，不弹出大窗口）
            Messages.Message(消息文本, pawn, MessageTypeDefOf.NeutralEvent);
        }

        // ----------------------------------------------------------------
        //  缓存清理方法
        // ----------------------------------------------------------------

        /// <summary>
        /// 清理过期的冷却字典条目
        /// 应定期调用以防止内存泄漏
        /// </summary>
        public static void 清理过期缓存()
        {
            int 当前Tick = Find.TickManager.TicksGame;
            List<Pair<Pawn, string>> 过期列表 = [];

            foreach (var entry in 冷却字典)
            {
                if (当前Tick - entry.Value > 过期清理阈值刻度)
                {
                    过期列表.Add(entry.Key);
                }
            }

            for (int i = 0; i < 过期列表.Count; i++)
            {
                冷却字典.Remove(过期列表[i]);
            }
        }

        /// <summary>
        /// 带周期的安全清理方法
        /// 每 缓存清理周期刻度 tick 执行一次实际清理
        /// 适合在补丁的Prefix中定期调用
        /// </summary>
        /// <param name="lastCleanTick">上次清理的tick记录</param>
        /// <returns>新的上次清理tick值</returns>
        public static int 定期清理(int lastCleanTick)
        {
            int 当前Tick = Find.TickManager.TicksGame;
            if (当前Tick > lastCleanTick + 缓存清理周期刻度)
            {
                清理过期缓存();
                return 当前Tick;
            }
            return lastCleanTick;
        }
    }
}

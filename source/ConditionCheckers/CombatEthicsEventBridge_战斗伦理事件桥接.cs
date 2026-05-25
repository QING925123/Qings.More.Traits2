using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 战斗伦理事件桥接器
    /// 统一处理所有与战斗伦理相关的事件分发
    /// 作为Harmony补丁和检测器之间的中间层
    /// 
    /// 核心职责：
    /// 1. 接收来自Harmony补丁的原始事件（伤害、能力使用、仪式完成）
    /// 2. 将事件分发给所有注册的战斗伦理检测器
    /// 3. 管理检测器的注册和注销
    /// 4. 提供性能优化（如批量处理、缓存等）
    /// 
    /// 设计优势：
    /// - 解耦：补丁不需要知道具体的检测器实现
    /// - 扩展性：新增检测器只需注册到此桥接器
    /// - 性能：统一入口便于添加监控和优化
    /// - 测试：可以模拟事件进行单元测试
    /// 
    /// 使用示例：
    /// // 注册检测器
    /// CombatEthicsEventBridge.Register(new PawnDownedAttackChecker());
    /// 
    /// // 在Harmony补丁中调用
    /// CombatEthicsEventBridge.NotifyDamageDealt(attacker, target, dinfo);
    /// 
    /// 参考 Geneva Checklist 的 CrimeChecker 架构设计
    /// 但采用更灵活的事件驱动模式而非继承层次结构
    /// </summary>
    public static class CombatEthicsEventBridge
    {
        #region 单例状态

        /// <summary>
        /// 所有注册的战斗伦理检测器列表
        /// 线程安全：环世界是单线程的，无需额外同步
        /// </summary>
        private static readonly List<CombatEthicsCheckerBase> registeredCheckers = [];

        /// <summary>
        /// 是否已初始化
        /// </summary>
        private static bool initialized = false;

        /// <summary>
        /// 事件计数器（用于调试和性能监控）
        /// </summary>
        private static int totalEventsProcessed = 0;
        private static int totalTriggersFired = 0;

        #endregion

        #region 初始化

        /// <summary>
        /// 初始化事件桥接器
        /// 应在游戏加载时调用一次
        /// 注册默认的内置检测器
        /// </summary>
        public static void Initialize()
        {
            if (initialized)
                return;

            RegisterDefaultCheckers();
            initialized = true;
        }

        /// <summary>
        /// 注册默认的内置检测器
        /// 这些是系统提供的开箱即用检测器
        /// 用户可以通过XML覆盖或禁用它们
        /// </summary>
        private static void RegisterDefaultCheckers()
        {
            // 检测器作为方法库提供，不自动注册
            // 由外部按需通过 CombatEthicsEventBridge.Register() 注册
        }

        /// <summary>
        /// 检查是否已有指定类型的检测器
        /// </summary>
        private static bool HasCheckerOfType<T>() where T : CombatEthicsCheckerBase
        {
            return registeredCheckers.Any(c => c is T);
        }

        #endregion

        #region 注册/注销

        /// <summary>
        /// 注册战斗伦理检测器
        /// </summary>
        /// <param name="checker">要注册的检测器</param>
        /// <returns>是否注册成功</returns>
        public static bool Register(CombatEthicsCheckerBase checker)
        {
            if (checker == null)
                return false;

            if (registeredCheckers.Contains(checker))
                return false;

            registeredCheckers.Add(checker);

            // 同时注册到全局检测器注册中心（如果尚未注册）
            if (!ConditionCheckerRegistry.HasChecker(checker.CheckerId))
            {
                ConditionCheckerRegistry.Register(checker);
            }

            return true;
        }

        /// <summary>
        /// 注销战斗伦理检测器
        /// </summary>
        /// <param name="checker">要注销的检测器</param>
        /// <returns>是否注销成功</returns>
        public static bool Unregister(CombatEthicsCheckerBase checker)
        {
            if (checker == null)
                return false;

            bool removed = registeredCheckers.Remove(checker);

            if (removed)
            {
                ConditionCheckerRegistry.Unregister(checker.CheckerId);
            }

            return removed;
        }

        /// <summary>
        /// 通过ID注销检测器
        /// </summary>
        /// <param name="checkerId">检测器ID</param>
        /// <returns>是否注销成功</returns>
        public static bool UnregisterById(string checkerId)
        {
            var checker = registeredCheckers.FirstOrDefault(c => c.CheckerId == checkerId);
            return Unregister(checker);
        }

        /// <summary>
        /// 清除所有检测器
        /// 通常用于测试或重置
        /// </summary>
        public static void ClearAll()
        {
            foreach (var checker in registeredCheckers.ToList())
            {
                ConditionCheckerRegistry.Unregister(checker.CheckerId);
            }
            registeredCheckers.Clear();
        }

        #endregion

        #region 事件分发

        /// <summary>
        /// 通知伤害事件发生
        /// 由Harmony补丁（PreApplyDamage）调用
        /// 分发给所有注册的检测器
        /// 
        /// 调用时机：
        /// - Pawn.PreApplyDamage(ref DamageInfo dinfo) 方法中
        /// - 在实际伤害应用之前（前缀补丁）
        /// - 可以修改dinfo（如果需要拦截或修改伤害）
        /// 
        /// 性能优化：
        /// - 快速路径：如果没有启用的检测器，立即返回
        /// - 缓存：避免重复创建上下文对象
        /// - 过滤：尽早过滤无效的攻击者/目标组合
        /// </summary>
        /// <param name="attacker">攻击者（可能为null，表示环境伤害）</param>
        /// <param name="target">受到伤害的目标</param>
        /// <param name="dInfo">伤害信息</param>
        public static void NotifyDamageDealt(Pawn attacker, Pawn target, DamageInfo dInfo)
        {
            // 快速路径：没有注册的检测器
            if (registeredCheckers.Count == 0)
                return;

            // 安全检查
            if (target == null || target.Dead || target.Destroyed)
                return;

            // 更新统计
            totalEventsProcessed++;

            // 分发给所有检测器
            foreach (var checker in registeredCheckers.ToList())
            {
                try
                {
                    if (!checker.IsEnabled)
                        continue;

                    bool triggered = checker.OnDamageDealt(attacker, target, dInfo);

                    if (triggered)
                    {
                        totalTriggersFired++;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"[CombatEthicsEventBridge] 检测器 '{checker.CheckerId}' 处理伤害事件时出错: {ex}");
                }
            }
        }

        /// <summary>
        /// 通知精神能力使用事件
        /// 由Harmony补丁（Ability.TryCastComplete等）调用
        /// </summary>
        /// <param name="caster">施法者</param>
        /// <param name="target">目标（可能为null，表示AOE能力）</param>
        /// <param name="abilityDef">使用的能力定义</param>
        public static void NotifyAbilityUsed(Pawn caster, Pawn target, AbilityDef abilityDef)
        {
            if (registeredCheckers.Count == 0)
                return;

            if (caster == null || abilityDef == null)
                return;

            totalEventsProcessed++;

            foreach (var checker in registeredCheckers.ToList())
            {
                try
                {
                    if (!checker.IsEnabled)
                        continue;

                    checker.OnAbilityUsed(caster, target, abilityDef);
                }
                catch (Exception ex)
                {
                    Log.Error($"[CombatEthicsEventBridge] 检测器 '{checker.CheckerId}' 处理能力事件时出错: {ex}");
                }
            }
        }

        /// <summary>
        /// 通知灵能仪式步骤完成事件
        /// 由Harmony补丁（PsychicRitualToil.Complete()）调用
        /// </summary>
        /// <param name="ritual">执行的仪式</param>
        /// <param name="toil">完成的仪式步骤</param>
        public static void NotifyRitualComplete(PsychicRitual ritual, PsychicRitualToil toil)
        {
            if (registeredCheckers.Count == 0)
                return;

            if (ritual == null || toil == null)
                return;

            totalEventsProcessed++;

            foreach (var checker in registeredCheckers.ToList())
            {
                try
                {
                    if (!checker.IsEnabled)
                        continue;

                    checker.OnRitualComplete(ritual, toil);
                }
                catch (Exception ex)
                {
                    Log.Error($"[CombatEthicsEventBridge] 检测器 '{checker.CheckerId}' 处理仪式事件时出错: {ex}");
                }
            }
        }

        #endregion

        #region 查询方法

        /// <summary>
        /// 获取所有注册的检测器
        /// </summary>
        public static List<CombatEthicsCheckerBase> GetAllCheckers()
        {
            return [.. registeredCheckers];
        }

        /// <summary>
        /// 获取指定类型的检测器
        /// </summary>
        public static T GetChecker<T>() where T : CombatEthicsCheckerBase
        {
            return registeredCheckers.OfType<T>().FirstOrDefault();
        }

        /// <summary>
        /// 获取指定模式的检测器列表
        /// </summary>
        public static List<CombatEthicsCheckerBase> GetCheckersByMode(CombatEthicsCheckMode mode)
        {
            return [.. registeredCheckers.Where(c => c.EthicsMode == mode)];
        }

        /// <summary>
        /// 检查是否有指定ID的检测器
        /// </summary>
        public static bool HasChecker(string checkerId)
        {
            return registeredCheckers.Any(c => c.CheckerId == checkerId);
        }

        /// <summary>
        /// 获取注册的检测器数量
        /// </summary>
        public static int Count => registeredCheckers.Count;

        #endregion

        #region 调试和监控

        /// <summary>
        /// 获取事件处理统计信息
        /// 用于调试和性能分析
        /// </summary>
        public static string GetStatistics()
        {
            return $"[CombatEthicsEventBridge] 统计:\n" +
                   $"  总事件数: {totalEventsProcessed}\n" +
                   $"  总触发数: {totalTriggersFired}\n" +
                   $"  触发率: {(totalEventsProcessed > 0 ? (float)totalTriggersFired / totalEventsProcessed * 100 : 0):F1}%\n" +
                   $"  注册检测器数: {registeredCheckers.Count}";
        }

        /// <summary>
        /// 重置统计计数器
        /// </summary>
        public static void ResetStatistics()
        {
            totalEventsProcessed = 0;
            totalTriggersFired = 0;
        }

        /// <summary>
        /// 记录详细日志（仅调试模式启用）
        /// </summary>
        public static bool EnableDebugLogging { get; set; } = false;

        internal static void DebugLog(string message)
        {
            if (EnableDebugLogging)
            {
                Log.Message($"[CombatEthicsEventBridge:DEBUG] {message}");
            }
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器注册中心
    /// 管理所有条件检测器的注册、分类和触发
    /// 这是一个静态类，可被所有系统调用
    /// </summary>
    internal static class ConditionCheckerRegistry
    {
        /// <summary>
        /// 所有注册的检测器：CheckerId -> Checker
        /// </summary>
        private static readonly Dictionary<string, IConditionChecker> allCheckers = [];

        /// <summary>
        /// 按检测频率分类的检测器列表
        /// </summary>
        private static readonly Dictionary<CheckFrequency, List<IConditionChecker>> checkersByFrequency = new()
        {
            { CheckFrequency.EveryTick, new List<IConditionChecker>() },
            { CheckFrequency.Daily, new List<IConditionChecker>() },
            { CheckFrequency.Monthly, new List<IConditionChecker>() },
            { CheckFrequency.Quarterly, new List<IConditionChecker>() },
            { CheckFrequency.EventDriven, new List<IConditionChecker>() },
            { CheckFrequency.Custom, new List<IConditionChecker>() }
        };

        /// <summary>
        /// 是否已初始化
        /// </summary>
        private static bool initialized = false;

        #region 注册/注销

        /// <summary>
        /// 注册条件检测器
        /// </summary>
        /// <param name="checker">要注册的检测器</param>
        /// <returns>是否注册成功</returns>
        public static bool Register(IConditionChecker checker)
        {
            if (checker == null)
            {
                LogUtil.Warning("[ConditionCheckerRegistry] 尝试注册空的检测器");
                return false;
            }

            if (string.IsNullOrEmpty(checker.CheckerId))
            {
                LogUtil.Warning("[ConditionCheckerRegistry] 检测器ID不能为空");
                return false;
            }

            if (allCheckers.ContainsKey(checker.CheckerId))
            {
                LogUtil.Warning($"[ConditionCheckerRegistry] 检测器ID '{checker.CheckerId}' 已存在，将被覆盖");
                Unregister(checker.CheckerId);
            }

            // 添加到总字典
            allCheckers[checker.CheckerId] = checker;

            // 添加到频率分类
            if (checkersByFrequency.TryGetValue(checker.Frequency, out var list))
            {
                list.Add(checker);
            }

            return true;
        }

        /// <summary>
        /// 注销条件检测器
        /// </summary>
        /// <param name="checkerId">检测器ID</param>
        /// <returns>是否注销成功</returns>
        public static bool Unregister(string checkerId)
        {
            if (string.IsNullOrEmpty(checkerId))
                return false;

            if (!allCheckers.TryGetValue(checkerId, out var checker))
                return false;

            // 从总字典移除
            allCheckers.Remove(checkerId);

            // 从频率分类移除
            if (checkersByFrequency.TryGetValue(checker.Frequency, out var list))
            {
                list.Remove(checker);
            }

            return true;
        }

        /// <summary>
        /// 批量注册检测器
        /// </summary>
        public static void RegisterAll(IEnumerable<IConditionChecker> checkers)
        {
            foreach (var checker in checkers)
            {
                Register(checker);
            }
        }

        #endregion

        #region 获取检测器

        /// <summary>
        /// 获取指定ID的检测器
        /// </summary>
        public static IConditionChecker GetChecker(string checkerId)
        {
            if (string.IsNullOrWhiteSpace(checkerId)) return null;
            if (allCheckers.TryGetValue(checkerId, out var checker)) return checker;
            return checkerId == "PawnBodyPart" && allCheckers.TryGetValue("PawnBodyPart_MissingBodyPart", out checker)
                ? checker : null;
        }

        /// <summary>
        /// 获取指定类型的检测器
        /// </summary>
        public static T GetChecker<T>(string checkerId) where T : class, IConditionChecker
        {
            return GetChecker(checkerId) as T;
        }

        /// <summary>
        /// 获取指定频率的所有检测器
        /// 性能优化：直接返回内部列表引用（只读语义）
        /// 避免每次调用都创建新列表副本，消除高频场景下的GC压力
        /// 
        /// ⚠️ 调用者不应修改返回的列表，如需修改请先ToList()
        /// </summary>
        public static List<IConditionChecker> GetCheckersByFrequency(CheckFrequency frequency)
        {
            return checkersByFrequency.TryGetValue(frequency, out var list) ? list : [];
        }

        /// <summary>
        /// 获取所有检测器
        /// 性能优化：直接返回字典Values集合（只读语义）
        /// </summary>
        public static IEnumerable<IConditionChecker> GetAllCheckers()
        {
            return allCheckers.Values;
        }

        /// <summary>
        /// 检查是否存在指定ID的检测器
        /// </summary>
        public static bool HasChecker(string checkerId)
        {
            return GetChecker(checkerId) != null;
        }

        /// <summary>
        /// 获取所有检测器ID
        /// </summary>
        public static IEnumerable<string> GetAllCheckerIds()
        {
            return allCheckers.Keys;
        }

        #endregion

        #region 检测触发

        /// <summary>
        /// 执行单个检测器的检测
        /// </summary>
        /// <param name="checkerId">检测器ID</param>
        /// <param name="context">检测上下文</param>
        /// <returns>条件是否满足</returns>
        public static bool Check(string checkerId, ConditionCheckContext context)
        {
            var checker = GetChecker(checkerId);
            if (checker == null)
            {
                LogUtil.Warning($"[ConditionCheckerRegistry] 未找到检测器: {checkerId}");
                return false;
            }

            bool result = checker.Check(context);

            if (result)
            {
                checker.OnConditionMet(context);
            }
            else
            {
                checker.OnConditionNotMet(context);
            }

            return result;
        }

        /// <summary>
        /// 对指定Pawn执行所有指定频率的检测
        /// </summary>
        /// <param name="frequency">检测频率</param>
        /// <param name="pawn">目标Pawn</param>
        /// <returns>满足条件的检测器ID列表</returns>
        public static List<string> CheckAllForPawn(CheckFrequency frequency, Pawn pawn)
        {
            var results = new List<string>();
            var checkers = GetCheckersByFrequency(frequency);

            foreach (var checker in checkers)
            {
                if (!checker.IsEnabled)
                    continue;

                var context = new ConditionCheckContext(pawn);

                if (checker.Check(context))
                {
                    checker.OnConditionMet(context);
                    results.Add(checker.CheckerId);
                }
            }

            return results;
        }

        /// <summary>
        /// 执行所有指定频率的检测（遍历所有目标Pawn）
        /// </summary>
        /// <param name="frequency">检测频率</param>
        /// <returns>检测结果列表</returns>
        public static List<CheckResult> CheckAll(CheckFrequency frequency)
        {
            var results = new List<CheckResult>();
            var checkers = GetCheckersByFrequency(frequency);

            foreach (var checker in checkers)
            {
                if (!checker.IsEnabled)
                    continue;

                var targetPawns = checker.GetTargetPawns();

                foreach (var pawn in targetPawns)
                {
                    var context = new ConditionCheckContext(pawn);

                    // GetTargetPawns 已执行过过滤，批量路径直接跳过重复过滤。
                    bool met = checker is ConditionCheckerBase baseChecker
                        ? baseChecker.CheckAlreadyFiltered(context)
                        : checker.Check(context);
                    if (met)
                    {
                        checker.OnConditionMet(context);
                        results.Add(new CheckResult
                        {
                            CheckerId = checker.CheckerId,
                            Pawn = pawn,
                            IsConditionMet = true,
                            Detail = context.ResultDetail
                        });
                    }
                }
            }

            return results;
        }

        /// <summary>
        /// 执行指定检测器对所有目标Pawn的检测
        /// </summary>
        public static List<CheckResult> CheckForAllPawns(string checkerId)
        {
            var results = new List<CheckResult>();
            var checker = GetChecker(checkerId);

            if (checker == null || !checker.IsEnabled)
                return results;

            var targetPawns = checker.GetTargetPawns();

            foreach (var pawn in targetPawns)
            {
                var context = new ConditionCheckContext(pawn);

                // GetTargetPawns 已执行过过滤，批量路径直接跳过重复过滤。
                bool met = checker is ConditionCheckerBase baseChecker
                    ? baseChecker.CheckAlreadyFiltered(context)
                    : checker.Check(context);
                if (met)
                {
                    checker.OnConditionMet(context);
                    results.Add(new CheckResult
                    {
                        CheckerId = checker.CheckerId,
                        Pawn = pawn,
                        IsConditionMet = true,
                        Detail = context.ResultDetail
                    });
                }
            }

            return results;
        }

        #endregion

        #region 初始化和清理

        /// <summary>
        /// 初始化注册中心
        /// 从Def数据库加载所有ConditionCheckerDef定义的检测器
        /// </summary>
        public static void Initialize()
        {
            if (initialized)
                return;

            allCheckers.Clear();
            foreach (var list in checkersByFrequency.Values)
            {
                list.Clear();
            }

            // 注册内置检测器（显式注册，确保它们被加载）
            RegisterBuiltInCheckers();

            // 从Def数据库加载检测器
            foreach (var def in DefDatabase<ConditionCheckerDef>.AllDefs)
            {
                if (CheckerParameterFactory.Handles(def.checkerClass))
                {
                    def.checker = CheckerParameterFactory.Parse(def.checkerClass, def.checkerParameters, mixed: false);
                    if (def.checker == null) continue;
                    def.ConfigureChecker();
                }
                if (def.checker is PawnBodyPartChecker body && !body.Prepare()) continue;
                if (def.checker != null)
                {
                    Register(def.checker);
                }
            }

            

            initialized = true;
        }

        /// <summary>
        /// 注册所有内置检测器
        /// </summary>
        private static void RegisterBuiltInCheckers()
        {
            // 指定 Hediff 模式必须由带参数的配置或独立 Def 创建。
            foreach (var mode in Enum.GetValues<BodyPartCheckMode>())
                if (mode != BodyPartCheckMode.HasSpecificHediffType)
                    Register(new PawnBodyPartChecker { Mode = mode });

            // 时段检测器
            Register(new PawnTimeOfDayChecker());

            // 饮食状态检测器（注册默认模式，其他模式通过动态参数创建）
            Register(new PawnDietChecker());

            // 环境污染检测器（Biotech DLC）
            Register(new PawnPollutionChecker());

            // 精神状态检测器（默认 InAnyMentalState：处于任何精神状态）
            Register(new PawnMentalStateChecker());
        }

        /// <summary>
        /// 重置注册中心
        /// </summary>
        public static void Reset()
        {
            allCheckers.Clear();
            foreach (var list in checkersByFrequency.Values)
            {
                list.Clear();
            }
            initialized = false;
        }

        /// <summary>
        /// 清理冷却记录
        /// </summary>
        public static void CleanupCooldownRecords()
        {
            ConditionCheckerBase.CleanupCooldownRecords();
        }

        #endregion

        #region 调试工具

        /// <summary>
        /// 获取调试信息
        /// </summary>
        public static string GetDebugInfo()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== ConditionCheckerRegistry 调试信息 ===");
            sb.AppendLine($"总检测器数量: {allCheckers.Count}");
            sb.AppendLine();

            foreach (var kvp in checkersByFrequency)
            {
                sb.AppendLine($"频率 [{kvp.Key}]: {kvp.Value.Count} 个检测器");
                foreach (var checker in kvp.Value)
                {
                    sb.AppendLine($"  - {checker.CheckerId} (启用: {checker.IsEnabled})");
                }
            }

            return sb.ToString();
        }

        #endregion
    }

    /// <summary>
    /// 检测结果
    /// </summary>
    public class CheckResult
    {
        /// <summary>
        /// 检测器ID
        /// </summary>
        public string CheckerId { get; set; }

        /// <summary>
        /// 被检测的Pawn
        /// </summary>
        public Pawn Pawn { get; set; }

        /// <summary>
        /// 条件是否满足
        /// </summary>
        public bool IsConditionMet { get; set; }

        /// <summary>
        /// 结果详情
        /// </summary>
        public string Detail { get; set; }

        public override string ToString()
        {
            return $"[{CheckerId}] {Pawn?.LabelShort ?? "null"}: {(IsConditionMet ? "满足" : "不满足")}";
        }
    }
}

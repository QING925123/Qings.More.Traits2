using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 单个补丁类的装配记录
    /// 显式装配与 PatchAll 最大的区别就在这里：PatchAll 是「一锅端」，
    /// 装完只知道自己没抛异常，不知道到底装上了什么；
    /// 有了逐类记录，才能回答「谁装上了、装了几条、谁没装上、为什么」。
    /// </summary>
    public sealed class PatchAssemblyRecord
    {
        /// <summary>补丁类的类型</summary>
        public Type PatchType { get; }

        /// <summary>归属标签，取自归属审计结果，未声明时为空串</summary>
        public string Owner { get; }

        /// <summary>实际应用的补丁条数（PatchClassProcessor.Patch() 返回的列表长度）</summary>
        public int AppliedPatchCount { get; }

        /// <summary>失败原因，成功时为空串</summary>
        public string FailureMessage { get; }

        /// <summary>本条装配是否成功</summary>
        public bool Succeeded => string.IsNullOrEmpty(FailureMessage);

        /// <summary>补丁类的完整类型名，供报告输出</summary>
        public string FullName => PatchType?.FullName ?? "(未知类型)";

        /// <summary>
        /// 构造装配记录
        /// </summary>
        /// <param name="patchType">补丁类类型</param>
        /// <param name="owner">归属标签</param>
        /// <param name="appliedPatchCount">应用的补丁条数</param>
        /// <param name="failureMessage">失败原因，成功时传空串</param>
        public PatchAssemblyRecord(Type patchType, string owner, int appliedPatchCount, string failureMessage)
        {
            PatchType = patchType;
            Owner = owner ?? string.Empty;
            AppliedPatchCount = appliedPatchCount;
            FailureMessage = failureMessage ?? string.Empty;
        }
    }

    /// <summary>
    /// 补丁装配器
    ///
    /// 职责：把「归属审计」的结果当作装配输入，逐类显式装配补丁，
    /// 并记录每一类的装配结果，使整轮装配可枚举、可核验、可归因。
    ///
    /// 与 PatchAll 的三个关键差异：
    /// 1. 顺序确定 —— PatchAll 内部走 assembly.GetTypes()，其顺序运行时无保证；
    ///    这里按 FullName 序数排序，保证每次启动的装配顺序完全一致、可复现。
    /// 2. 异常隔离 —— PatchAll 是一整批，任何单个补丁类解析目标失败都会中断整批；
    ///    这里逐类 try/catch，一个类炸掉不影响其余任何一个。
    /// 3. 结果可查 —— 逐类记录应用条数与失败原因，供启动期报告与后续自省接口消费。
    ///
    /// 兜底：若归属审计返回空清单（审计自身失败或结果被清空），
    /// 本装配器会降级调用 harmony.PatchAll() 并记录错误——
    /// 宁可回到旧的粗放通路，也不能让补丁整批不生效。
    /// </summary>
    internal static class PatchAssembler
    {
        /// <summary>
        /// 装配记录缓存，null 表示尚未装配过
        /// </summary>
        private static List<PatchAssemblyRecord> cachedRecords;

        /// <summary>
        /// 累计应用的补丁条数
        /// </summary>
        private static int appliedCount;

        /// <summary>
        /// 装配失败的补丁类数
        /// </summary>
        private static int failedCount;

        /// <summary>
        /// 本轮是否走了 PatchAll 兜底路径
        /// </summary>
        private static bool usedFallback;

        /// <summary>
        /// 累计应用的补丁条数
        /// </summary>
        public static int AppliedCount => appliedCount;

        /// <summary>
        /// 装配失败的补丁类数
        /// </summary>
        public static int FailedCount => failedCount;

        /// <summary>
        /// 本轮是否走了 PatchAll 兜底路径
        /// </summary>
        public static bool UsedFallback => usedFallback;

        /// <summary>
        /// 执行显式装配
        /// 本方法幂等：已装配过则直接返回，避免重复打补丁。
        /// 若需要重新装配（例如热重载场景），调用方必须先 Reset()，
        /// 并自行承担「旧补丁未卸载就再次装配」的后果。
        /// </summary>
        /// <param name="harmony">主干 Harmony 实例</param>
        public static void Assemble(Harmony harmony)
        {
            // 幂等保护：重复调用不会重复装配
            if (cachedRecords != null)
            {
                return;
            }

            if (harmony == null)
            {
                LogUtil.Error("[PatchAssembler] 主干 Harmony 实例为 null，显式装配中止");
                cachedRecords = new List<PatchAssemblyRecord>();
                return;
            }

            List<PatchAssemblyRecord> records = new List<PatchAssemblyRecord>();
            appliedCount = 0;
            failedCount = 0;
            usedFallback = false;

            try
            {
                // 审计结果是本装配器的唯一输入源：它已经用反射确定了「哪些类型是补丁类」
                IReadOnlyList<PatchOwnershipEntry> entries = PatchOwnershipAuditor.Audit();

                if (entries == null || entries.Count == 0)
                {
                    // 审计没给出任何补丁类，说明审计本身出了问题（或程序集里确实没有补丁）。
                    // 此时不能静默装零个补丁——降级回 PatchAll，把装配退回到旧通路。
                    usedFallback = true;
                    LogUtil.Error("[PatchAssembler] 补丁归属审计未返回任何补丁类，显式装配降级为 PatchAll 兜底");
                    // 显式传程序集：Harmony 3.0.0.0-rc.7 起无参 PatchAll() 已标记 Obsolete
                    // （官方理由：内联/尾调用后自动探测程序集可能失准）。
                    harmony.PatchAll(typeof(PatchAssembler).Assembly);
                    cachedRecords = records;
                    return;
                }

                // 排序：assembly.GetTypes() 的顺序运行时无保证，
                // 显式排序让装配顺序可复现——这对「同一目标的多个 Postfix 谁先执行」很关键。
                List<PatchOwnershipEntry> ordered = new List<PatchOwnershipEntry>(entries);
                ordered.Sort(CompareEntriesByFullName);

                foreach (PatchOwnershipEntry entry in ordered)
                {
                    Type patchType = entry?.PatchType;
                    if (patchType == null)
                    {
                        continue;
                    }

                    try
                    {
                        PatchClassProcessor processor = harmony.CreateClassProcessor(patchType);

                        // Patch() 返回的是「本次成功应用的方法列表」（List<MethodInfo>），
                        // 用它的条数作为「这个补丁类打上了几条」的度量。
                        // 注意这里不是 List<Patch>——签名以 0Harmony 2.4.1 实测为准。
                        List<MethodInfo> applied = processor?.Patch();
                        int count = applied?.Count ?? 0;

                        appliedCount += count;
                        records.Add(new PatchAssemblyRecord(patchType, entry.Owner, count, string.Empty));
                    }
                    catch (Exception ex)
                    {
                        // 单个补丁类失败只跳过它自己，绝不让一个坏类型中断整轮装配
                        failedCount++;
                        records.Add(new PatchAssemblyRecord(patchType, entry.Owner, 0, ex.Message));
                        LogUtil.Error($"[PatchAssembler] 装配补丁类 {patchType.FullName} 失败: {ex}");
                    }
                }

                // P3：启动期输出「同目标多补丁」清单，方便排查补丁执行顺序问题
                LogSharedTargets(harmony);
            }
            catch (Exception ex)
            {
                // 最外层兜底：装配器本身出问题也不允许把异常抛回静态构造函数。
                // 静态构造函数抛异常会变成 TypeInitializationException，故障面会放大到整个程序集。
                LogUtil.Error($"[PatchAssembler] 显式装配过程异常: {ex}");
            }

            cachedRecords = records;
        }

        /// <summary>
        /// 获取装配记录
        /// </summary>
        /// <returns>装配记录的只读副本；尚未装配时返回空列表</returns>
        public static IReadOnlyList<PatchAssemblyRecord> GetRecords()
        {
            if (cachedRecords == null)
            {
                return new List<PatchAssemblyRecord>().AsReadOnly();
            }

            return cachedRecords.AsReadOnly();
        }

        // ================ 结构化统计补充（供启动报告排版取数） ================
        //
        // UsedFallback / FailedCount / AppliedCount 已在上面定义，这里只补两个聚合量，
        // 避免启动日志为了一个数字去解析 BuildSummary() 的整句文本。

        /// <summary> 参与装配的补丁类总数 </summary>
        public static int TotalCount => cachedRecords?.Count ?? 0;

        /// <summary> 装配成功的补丁类数 </summary>
        public static int SucceededCount => TotalCount - failedCount;

        /// <summary>
        /// 生成单行装配摘要
        /// 适合启动期日志：无论装了多少类都只占一行
        /// </summary>
        /// <returns>单行文本</returns>
        public static string BuildSummary()
        {
            if (usedFallback)
            {
                return "[QING 补丁装配报告] 显式装配已降级为 PatchAll 兜底（归属审计未返回补丁类）";
            }

            int total = cachedRecords?.Count ?? 0;
            int succeeded = total - failedCount;

            StringBuilder sb = new StringBuilder();
            sb.Append($"[QING 补丁装配报告] 显式装配 {total} 个补丁类，成功 {succeeded} / 失败 {failedCount}，共应用 {appliedCount} 条补丁");
            return sb.ToString();
        }

        /// <summary>
        /// 生成多行装配明细
        /// 适合调试模式：逐类列出归属标签、应用条数、失败原因
        /// </summary>
        /// <returns>多行文本</returns>
        public static string BuildDetailReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[QING 补丁装配明细]");

            if (cachedRecords == null || cachedRecords.Count == 0)
            {
                sb.AppendLine("  （无记录）");
                return sb.ToString();
            }

            foreach (PatchAssemblyRecord record in cachedRecords)
            {
                if (record.Succeeded)
                {
                    sb.AppendLine($"    · [{record.Owner}] {record.FullName} → {record.AppliedPatchCount} 条");
                }
                else
                {
                    sb.AppendLine($"    · [{record.Owner}] {record.FullName} 装配失败: {record.FailureMessage}");
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// 清空装配记录与统计，使 Assemble 可以再次执行。
        /// 注意：本方法不会卸载已装配的补丁，重复装配会造成同一补丁被应用多次，
        /// 因此仅用于测试与未来的热重载场景，常规流程不应调用。
        /// </summary>
        public static void Reset()
        {
            cachedRecords = null;
            appliedCount = 0;
            failedCount = 0;
            usedFallback = false;
        }

        /// <summary>
        /// P3：扫描本程序集已装配的补丁，把「同一目标方法挂了多个补丁类」的情况写到日志。
        /// 只做提示，不做任何合并或改动；同目标多补丁多为职责不同，属正常情况。
        /// </summary>
        private static void LogSharedTargets(Harmony harmony)
        {
            try
            {
                Assembly ownAssembly = typeof(PatchAssembler).Assembly;
                Dictionary<MethodBase, HashSet<Type>> targetMap = new Dictionary<MethodBase, HashSet<Type>>();
                List<MethodBase> multiTargets = new List<MethodBase>();

                foreach (MethodBase method in Harmony.GetAllPatchedMethods())
                {
                    HarmonyLib.Patches info = Harmony.GetPatchInfo(method);
                    if (info == null || method == null)
                    {
                        continue;
                    }

                    HashSet<Type> classes = null;
                    AccumulatePatchClasses(info.Prefixes, ownAssembly, ref classes);
                    AccumulatePatchClasses(info.Postfixes, ownAssembly, ref classes);
                    AccumulatePatchClasses(info.Transpilers, ownAssembly, ref classes);
                    AccumulatePatchClasses(info.Finalizers, ownAssembly, ref classes);
                    AccumulatePatchClasses(info.InnerPrefixes, ownAssembly, ref classes);
                    AccumulatePatchClasses(info.InnerPostfixes, ownAssembly, ref classes);
                    AccumulatePatchClasses(info.InnerFinalizers, ownAssembly, ref classes);

                    if (classes != null && classes.Count >= 2)
                    {
                        targetMap[method] = classes;
                        multiTargets.Add(method);
                    }
                }

                if (multiTargets.Count == 0)
                {
                    return;
                }

                multiTargets.Sort((a, b) => string.CompareOrdinal(
                    $"{a.DeclaringType?.FullName}.{a.Name}",
                    $"{b.DeclaringType?.FullName}.{b.Name}"));

                StringBuilder sb = new StringBuilder();
                sb.AppendLine($"[QING 同目标多补丁] 共 {multiTargets.Count} 个目标方法挂了多个补丁类（仅提示，不合并）：");
                foreach (MethodBase method in multiTargets)
                {
                    HashSet<Type> classes = targetMap[method];
                    List<string> names = new List<string>(classes.Count);
                    foreach (Type t in classes)
                    {
                        names.Add(t.Name);
                    }

                    names.Sort(StringComparer.Ordinal);
                    sb.AppendLine($"    · {method.DeclaringType?.FullName}.{method.Name} ← {names.Count} 个: {string.Join(", ", names)}");
                }

                LogUtil.Message(sb.ToString());
            }
            catch (Exception ex)
            {
                // 纯诊断日志，失败不影响装配结果
                LogUtil.Warning($"[PatchAssembler] 统计同目标多补丁失败: {ex.Message}");
            }
        }

        private static void AccumulatePatchClasses(IEnumerable<Patch> patches, Assembly ownAssembly, ref HashSet<Type> classes)
        {
            if (patches == null)
            {
                return;
            }

            foreach (Patch patch in patches)
            {
                MethodInfo patchMethod = patch?.PatchMethod;
                Type declaring = patchMethod?.DeclaringType;
                if (declaring == null || declaring.Assembly != ownAssembly)
                {
                    continue;
                }

                classes ??= new HashSet<Type>();
                classes.Add(declaring);
            }
        }

        /// <summary>
        /// 按完整类型名做序数比较，作为装配顺序的排序规则。
        /// 序数比较（而非文化相关比较）保证在任何语言环境下排序结果一致。
        /// </summary>
        private static int CompareEntriesByFullName(PatchOwnershipEntry a, PatchOwnershipEntry b)
        {
            string left = a?.FullName ?? string.Empty;
            string right = b?.FullName ?? string.Empty;
            return string.CompareOrdinal(left, right);
        }
    }
}

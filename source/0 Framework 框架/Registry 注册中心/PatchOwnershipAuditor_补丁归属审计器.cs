using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 补丁类的归属状态
    /// </summary>
    public enum PatchOwnershipStatus
    {
        /// <summary>已声明归属，且归属标签有效</summary>
        Declared,

        /// <summary>带 [HarmonyPatch] 但完全没有归属声明</summary>
        Undeclared,

        /// <summary>声明了归属，但标签为空或指向一个不存在的模块</summary>
        Dangling
    }

    /// <summary>
    /// 单个补丁类的归属审计条目
    /// </summary>
    public sealed class PatchOwnershipEntry
    {
        /// <summary>空的方法名列表，用于构造时兜底，避免每次 new</summary>
        private static readonly IReadOnlyList<string> EmptyMethodNames = new List<string>().AsReadOnly();

        /// <summary>空的目标描述列表，用于构造时兜底</summary>
        private static readonly IReadOnlyList<string> EmptyTargetDescriptions = new List<string>().AsReadOnly();

        /// <summary>补丁类的类型</summary>
        public Type PatchType { get; }

        /// <summary>声明的归属标签，未声明时为空串</summary>
        public string Owner { get; }

        /// <summary>归属状态</summary>
        public PatchOwnershipStatus Status { get; }

        /// <summary>本类上带 [HarmonyPatch] 的方法名列表，用于识别「仅方法级标注」的补丁类</summary>
        public IReadOnlyList<string> PatchedMethodNames { get; }

        /// <summary>
        /// 本类声明的补丁目标描述列表，形如 "TraitSet.GainTrait (Normal)"。
        /// 从 [HarmonyPatch] 特性直接读出，不需要运行时反查 Harmony 的补丁表，
        /// 因此本数据在装配之前就可获得，可用于「装配前的清单审阅」。
        /// </summary>
        public IReadOnlyList<string> TargetDescriptions { get; }

        /// <summary>补丁类的完整类型名，供报告输出</summary>
        public string FullName => PatchType?.FullName ?? "(未知类型)";

        /// <summary>
        /// 构造审计条目
        /// </summary>
        /// <param name="patchType">补丁类类型</param>
        /// <param name="owner">归属标签</param>
        /// <param name="status">归属状态</param>
        /// <param name="patchedMethodNames">方法级标注的方法名列表</param>
        /// <param name="targetDescriptions">声明的补丁目标描述列表</param>
        public PatchOwnershipEntry(Type patchType, string owner, PatchOwnershipStatus status,
            IReadOnlyList<string> patchedMethodNames, IReadOnlyList<string> targetDescriptions)
        {
            PatchType = patchType;
            Owner = owner ?? string.Empty;
            Status = status;
            PatchedMethodNames = patchedMethodNames ?? EmptyMethodNames;
            TargetDescriptions = targetDescriptions ?? EmptyTargetDescriptions;
        }
    }

    /// <summary>
    /// 补丁归属审计器
    ///
    /// 职责：遍历本程序集，把全部补丁类（类级或方法级带 [HarmonyPatch] 的类型）
    /// 按归属状态分成三类，给出「哪些补丁有主、哪些补丁游离、哪些标签写错了」的完整答案。
    ///
    /// 定位：本类是纯观测者，不参与任何装配动作。
    /// 无论审计过程出什么问题，都不允许影响已经完成的补丁装配——
    /// 所以最外层必须有兜底 try/catch，单个类型出错也只跳过它自己。
    /// </summary>
    public static class PatchOwnershipAuditor
    {
        /// <summary>
        /// 审计结果缓存，null 表示尚未审计过
        /// </summary>
        private static List<PatchOwnershipEntry> cachedEntries;

        /// <summary>
        /// 单个类型审计失败的计数，0 表示全量成功
        /// </summary>
        private static int failedTypeCount;

        /// <summary>
        /// 执行归属审计
        /// 结果做一次性缓存：本方法会在启动期被 PatchRegistry 调用，
        /// 也可能被调试工具反复调用，没有理由重复反射整个程序集。
        /// </summary>
        /// <returns>全部补丁类的归属条目</returns>
        public static IReadOnlyList<PatchOwnershipEntry> Audit()
        {
            if (cachedEntries != null)
            {
                return cachedEntries.AsReadOnly();
            }

            List<PatchOwnershipEntry> entries = new List<PatchOwnershipEntry>();
            failedTypeCount = 0;

            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                foreach (Type type in assembly.GetTypes())
                {
                    if (type == null || type.IsInterface)
                    {
                        continue;
                    }

                    try
                    {
                        // 只看直接贴在类上的标注，不使用 inherit 版本，
                        // 避免父类的 [HarmonyPatch] 被误算到子类头上
                        bool hasClassPatch = type.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0;
                        List<string> methodNames = CollectPatchedMethodNames(type);

                        // 类上和方法上都没有标注的类型不是补丁类，跳过
                        if (!hasClassPatch && methodNames.Count == 0)
                        {
                            continue;
                        }

                        QingPatchOwnerAttribute ownerAttr =
                            type.GetCustomAttributes(typeof(QingPatchOwnerAttribute), false).FirstOrDefault() as QingPatchOwnerAttribute;
                        string owner = ownerAttr?.Owner ?? string.Empty;

                        PatchOwnershipStatus status;
                        if (string.IsNullOrEmpty(owner))
                        {
                            // 完全没声明，或声明了空标签
                            status = PatchOwnershipStatus.Undeclared;
                        }
                        else if (PatchRegistry.IsKnownOwner(owner))
                        {
                            // 标签能对上已注册模块或框架保留标签
                            status = PatchOwnershipStatus.Declared;
                        }
                        else
                        {
                            // 声明了，但指向一个不存在的模块——通常是拼写错误
                            status = PatchOwnershipStatus.Dangling;
                        }

                        // 从 [HarmonyPatch] 特性直接读出补丁目标，供装配前的清单审阅使用
                        List<string> targets = CollectTargetDescriptions(type);

                        entries.Add(new PatchOwnershipEntry(type, owner, status,
                            methodNames.AsReadOnly(), targets.AsReadOnly()));
                    }
                    catch (Exception ex)
                    {
                        // 单个类型出错只跳过它自己，不让一个坏类型废掉整轮审计
                        failedTypeCount++;
                        LogUtil.Error($"[PatchOwnershipAuditor] 审计类型 {type.FullName} 失败: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                // 最外层兜底：审计是观测者，任何情况都不允许把异常抛回给调用方
                LogUtil.Error($"[PatchOwnershipAuditor] 审计程序集失败: {ex.Message}");
            }

            cachedEntries = entries;
            return cachedEntries.AsReadOnly();
        }

        /// <summary>
        /// 按状态筛选审计条目
        /// </summary>
        /// <param name="status">目标状态</param>
        /// <returns>符合状态的条目列表</returns>
        public static IReadOnlyList<PatchOwnershipEntry> GetEntries(PatchOwnershipStatus status)
        {
            List<PatchOwnershipEntry> result = new List<PatchOwnershipEntry>();
            foreach (PatchOwnershipEntry entry in Audit())
            {
                if (entry.Status == status)
                {
                    result.Add(entry);
                }
            }

            return result.AsReadOnly();
        }

        /// <summary>
        /// 统计某状态的条目数量
        /// </summary>
        /// <param name="status">目标状态</param>
        /// <returns>数量</returns>
        public static int CountOf(PatchOwnershipStatus status)
        {
            int count = 0;
            foreach (PatchOwnershipEntry entry in Audit())
            {
                if (entry.Status == status)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// 审计覆盖的补丁类总数（供启动报告排版取数，不必重复走 CountOf 求和）
        /// </summary>
        public static int TotalCount => Audit().Count;

        /// <summary>
        /// 生成单行审计摘要
        /// 适合启动期日志：无论游离多少都只占一行，不刷屏
        /// </summary>
        /// <returns>单行文本</returns>
        public static string BuildSummary()
        {
            int total = Audit().Count;
            int declared = CountOf(PatchOwnershipStatus.Declared);
            int undeclared = CountOf(PatchOwnershipStatus.Undeclared);
            int dangling = CountOf(PatchOwnershipStatus.Dangling);

            StringBuilder sb = new StringBuilder();
            sb.Append($"[QING 补丁归属审计] 已声明 {declared} 处 / 游离 {undeclared} 处 / 悬空 {dangling} 处（共 {total} 个补丁类）");

            if (failedTypeCount > 0)
            {
                sb.Append($"，审计失败 {failedTypeCount} 个类型");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 生成多行审计明细
        /// 适合调试模式：按状态分组，逐条列出补丁类的完整类型名
        /// </summary>
        /// <returns>多行文本</returns>
        public static string BuildDetailReport()
        {
            IReadOnlyList<PatchOwnershipEntry> entries = Audit();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[QING 补丁归属明细]");

            AppendGroup(sb, entries, PatchOwnershipStatus.Declared, "已声明归属");
            AppendGroup(sb, entries, PatchOwnershipStatus.Dangling, "悬空（标签指向不存在的模块）");
            AppendGroup(sb, entries, PatchOwnershipStatus.Undeclared, "游离（未声明归属）");

            return sb.ToString();
        }

        /// <summary>
        /// 把某一状态的条目追加进报告
        /// </summary>
        private static void AppendGroup(StringBuilder sb, IReadOnlyList<PatchOwnershipEntry> entries,
            PatchOwnershipStatus status, string title)
        {
            List<PatchOwnershipEntry> group = new List<PatchOwnershipEntry>();
            foreach (PatchOwnershipEntry entry in entries)
            {
                if (entry.Status == status)
                {
                    group.Add(entry);
                }
            }

            if (group.Count == 0)
            {
                sb.AppendLine($"  {title}：无");
                return;
            }

            sb.AppendLine($"  {title}：{group.Count} 处");
            foreach (PatchOwnershipEntry entry in group)
            {
                // 未声明的没有标签可显示，只列类型名；其余带上归属标签
                if (status == PatchOwnershipStatus.Undeclared)
                {
                    sb.AppendLine($"    · {entry.FullName}");
                }
                else
                {
                    sb.AppendLine($"    · {entry.FullName} → {entry.Owner}");
                }
            }
        }

        /// <summary>
        /// 收集某类型上带 [HarmonyPatch] 标注的方法名
        /// 用于覆盖「类上没有标注、只在方法上标注」的补丁形态，
        /// 这类补丁如果不检测方法级标注就会从审计里整批漏掉。
        /// </summary>
        private static List<string> CollectPatchedMethodNames(Type type)
        {
            List<string> names = new List<string>();

            // DeclaredOnly：只看本类自己声明的方法，不把继承来的算进来
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            foreach (MethodInfo method in methods)
            {
                if (method.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0)
                {
                    names.Add(method.Name);
                }
            }

            return names;
        }

        /// <summary>
        /// 收集某类型声明的全部补丁目标描述
        /// 类级标注与方法级标注都要收：只收类级会漏掉「仅方法级标注」的补丁类。
        /// HarmonyPatch 继承自 HarmonyMethod，因此可以直接从特性实例上读
        /// declaringType / methodName / method / methodType 这些公开字段。
        /// </summary>
        private static List<string> CollectTargetDescriptions(Type type)
        {
            List<string> targets = new List<string>();

            // 类级标注
            foreach (object attr in type.GetCustomAttributes(typeof(HarmonyPatch), false))
            {
                string desc = DescribeTarget(attr as HarmonyPatch);
                if (!string.IsNullOrEmpty(desc))
                {
                    targets.Add(desc);
                }
            }

            // 方法级标注
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);

            foreach (MethodInfo method in methods)
            {
                foreach (object attr in method.GetCustomAttributes(typeof(HarmonyPatch), false))
                {
                    string desc = DescribeTarget(attr as HarmonyPatch);
                    if (!string.IsNullOrEmpty(desc))
                    {
                        targets.Add(desc);
                    }
                }
            }

            return targets;
        }

        /// <summary>
        /// 把一个 [HarmonyPatch] 特性翻译成人类可读的目标描述
        /// 优先用申明的类型名/方法名；写的是 MethodInfo 时回退到方法本身的信息。
        /// </summary>
        private static string DescribeTarget(HarmonyPatch patch)
        {
            // Harmony 的真实结构（0Harmony 2.4.1 实测，勿凭印象改写）：
            //   HarmonyPatch : HarmonyAttribute，目标信息并不直接挂在 HarmonyPatch 上，
            //   而是放在它的公开字段 HarmonyMethod info 里。
            //   所以必须先取 info，再读 declaringType / methodName / method。
            HarmonyMethod info = patch?.info;
            if (info == null)
            {
                return "(未指定目标)";
            }

            // 目标类型：先看特性里声明的，再看 MethodInfo 的声明类型
            string typeName = info.declaringType?.Name;
            if (string.IsNullOrEmpty(typeName))
            {
                typeName = info.method?.DeclaringType?.Name;
            }

            // 目标方法名：先看特性里声明的，再看 MethodInfo 的名字
            string methodName = info.methodName;
            if (string.IsNullOrEmpty(methodName))
            {
                methodName = info.method?.Name;
            }

            // 用 ToString 而不是硬编码枚举成员名，避免依赖 Harmony 内部的枚举取值
            string kind = info.methodType.HasValue ? info.methodType.Value.ToString() : "Normal";

            if (string.IsNullOrEmpty(typeName) && string.IsNullOrEmpty(methodName))
            {
                return "(未指定目标)";
            }

            return $"{typeName}.{methodName} ({kind})";
        }
    }
}

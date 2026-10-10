using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 补丁注册中心 - 统一管理和注册所有补丁模块
    /// 负责发现和初始化所有实现 IPatchModule 接口的模块。
    /// 同时作为补丁总线的唯一入口：主干通道由此签发，分线通道必须经此登记，
    /// 补丁实例的创建权、降级理由的解释权、统一卸载的执行权都收归本类。
    ///
    /// ── 四条通道契约 ──
    /// 1. 主干契约：所有补丁默认走主干通道。取实例只有两个合法入口——
    ///    <see cref="MainHarmony"/>（主干）与 <see cref="GetFallbackChannel"/>（分线），
    ///    任何地方都不得自行 new Harmony。
    /// 2. 分线契约：分线是登记制而非豁免制。申请方必须给出通道 ID、降级原因与责任人；
    ///    分线通道同样受本类的自省与统一卸载管辖，只是拥有独立 Harmony ID。
    /// 3. 装配契约：补丁类由 PatchAssembler 按完整类型名做序数序显式装配，逐类隔离失败；
    ///    模块由本类按 ModuleName 做序数序注册，装配成功才登记、失败即回滚。
    ///    两处排序都不是装饰——assembly.GetTypes() 的顺序运行时无保证，不排序会让装配顺序不可复现。
    /// 4. 审计契约：每个带 [HarmonyPatch] 的类都必须带 QingPatchOwner 声明归属，
    ///    标签要么是某个已注册模块的 ModuleName，要么是框架保留标签（见 frameworkOwners）。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class PatchRegistry
    {
        /// <summary>
        /// 主干通道的 Harmony ID
        /// </summary>
        public const string MainHarmonyId = "Q.M.Patch";

        /// <summary>
        /// 已注册的模块列表
        /// </summary>
        private static readonly List<IPatchModule> registeredModules = [];

        /// <summary>
        /// 已登记的分线通道，键为通道 ID
        /// </summary>
        private static readonly Dictionary<string, PatchFallbackChannel> fallbackChannels = new();

        /// <summary>
        /// 框架保留归属标签
        /// 这些标签不对应任何 IPatchModule，而是框架自身各层的逻辑归属。
        /// 归属审计时与模块名取并集，避免框架级补丁被误判为悬空标签。
        /// </summary>
        private static readonly HashSet<string> frameworkOwners = new HashSet<string>(StringComparer.Ordinal)
        {
            "Framework",
            "Core",
            "Compatibility",
            // 以下三个标签同样不对应 IPatchModule，
            // 而是「被模块名覆盖不到、但确实成体系」的功能域：健康状态组件、护盾子系统、内容定义层。
            // 归属审计时与模块名取并集，避免这些补丁被误判为悬空标签。
            "Hediff",
            "Shield",
            "Content"
        };

        /// <summary>
        /// 主干 Harmony 实例
        /// </summary>
        private static readonly Harmony harmony;

        /// <summary>
        /// 主干通道的 Harmony 实例
        /// 模块与补丁类应通过本属性获取实例，禁止自行 new Harmony(主干 ID)
        /// </summary>
        public static Harmony MainHarmony => harmony;

        /// <summary>
        /// 静态构造函数 - 在程序集加载时自动执行
        /// </summary>
        static PatchRegistry()
        {
            LogUtil.Message("[QING PatchRegistry] 开始初始化...");
            harmony = new Harmony(MainHarmonyId);

            // 自动发现并注册所有补丁模块
            DiscoverAndRegisterModules();

            // 显式装配：先审计拿到补丁类清单，再逐类装配。
            //
            // 顺序至关重要——审计必须发生在装配之前，因为审计结果就是装配的输入源。
            // 这里与 PatchAll 时代的根本差异：
            //   · PatchAll 是黑盒批量装配，装完只知道自己没抛异常，不知道装上了什么；
            //   · 显式装配逐类 try/catch，一个补丁类炸掉不影响其余任何一个，
            //     并逐类记录应用条数与失败原因，使整轮装配可枚举、可核验、可归因。
            // 装配器内部自带兜底：审计若返回空清单会降级回 PatchAll，绝不装零个补丁。
            //
            // 异常隔离仍然必要：本类的静态构造函数先于所有分线补丁执行
            // （分线补丁要通过 GetFallbackChannel 取实例，会触发本类初始化），
            // 一旦异常逃逸，故障面会从「一个补丁没打上」放大成「全部补丁和分线一起失效」。
            try
            {
                PatchAssembler.Assemble(harmony);
                LogUtil.Message(PatchAssembler.BuildSummary());
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 显式装配失败，批量补丁注册中断: {ex.Message}");
            }

            // 补丁归属审计摘要：紧跟在装配摘要之后输出，
            // 让「装了多少个类」与「归属分布如何」相邻可读，便于一眼核对。
            // 审计是纯观测者，任何失败都不允许影响上方的装配结果。
            try
            {
                LogUtil.Message(PatchOwnershipAuditor.BuildSummary());

                if (PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Undeclared) > 0
                    || PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Dangling) > 0)
                {
                    LogUtil.Message("[QING PatchRegistry] 存在未声明归属或标签无效的补丁类，开启调试日志可查看明细");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 补丁归属审计失败: {ex.Message}");
            }

            // 调试模式下输出通道总览、装配明细与归属明细，便于确认主干与分线的实际分布
            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message(BuildChannelReport());

                // 装配明细：逐类列出归属标签、应用条数与失败原因，
                // 这是显式装配相对 PatchAll 最实用的增量信息
                LogUtil.Message(PatchAssembler.BuildDetailReport());

                // 归属明细同样只在调试模式输出：游离补丁有上百条，常驻日志会淹掉有用信息
                if (PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Undeclared) > 0
                    || PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Dangling) > 0)
                {
                    LogUtil.Message(PatchOwnershipAuditor.BuildDetailReport());
                }
            }
        }

        /// <summary>
        /// 发现并注册所有补丁模块
        /// </summary>
        private static void DiscoverAndRegisterModules()
        {
            try
            {
                // 获取当前程序集
                Assembly assembly = Assembly.GetExecutingAssembly();

                // 查找所有实现 IPatchModule 接口的非抽象类
                var moduleTypes = assembly.GetTypes()
                    .Where(t => typeof(IPatchModule).IsAssignableFrom(t)
                                && !t.IsInterface
                                && !t.IsAbstract
                                && !t.IsGenericType);

                // 先全部实例化、再排序、最后注册。
                // 排序必须放在实例化之后，因为 ModuleName 是实例属性而不是类型名。
                // 这里必须显式排序：assembly.GetTypes() 的返回顺序在运行时没有任何保证，
                // 不排序会让模块装配顺序每次启动都可能不同，
                // 进而让「多个模块补同一目标时谁先注册」变成不可复现的行为。
                // 按 ModuleName 做序数排序后，装配顺序完全由名称决定，可复现、可审阅。
                List<IPatchModule> instances = [];

                foreach (Type type in moduleTypes)
                {
                    try
                    {
                        // 创建实例
                        instances.Add((IPatchModule)Activator.CreateInstance(type));
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[PatchRegistry] 创建模块实例失败 {type.Name}: {ex.Message}");
                    }
                }

                instances.Sort(CompareModulesByName);

                // 注册模块（RegisterModule 内部负责装配失败的隔离与回滚）
                foreach (IPatchModule module in instances)
                {
                    RegisterModule(module);
                }

                LogUtil.Message($"[PatchRegistry] 成功注册 {registeredModules.Count} 个补丁模块");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 发现模块时出错: {ex.Message}");
            }
        }

        /// <summary>
        /// 模块装配顺序的排序规则：按 ModuleName 做序数比较
        ///
        /// 用序数比较而非文化相关比较，保证在任何语言环境下排序结果完全一致；
        /// null 与空值统一归一为空字符串，避免排序过程中抛异常。
        /// </summary>
        private static int CompareModulesByName(IPatchModule a, IPatchModule b)
        {
            string left = a?.ModuleName ?? string.Empty;
            string right = b?.ModuleName ?? string.Empty;
            return string.CompareOrdinal(left, right);
        }

        /// <summary>
        /// 注册单个模块
        /// </summary>
        /// <param name="module">要注册的模块</param>
        public static void RegisterModule(IPatchModule module)
        {
            if (module == null) return;

            if (registeredModules.Contains(module)) return;

            // 先装配、后登记。
            // 原实现是先 Add 再 Patch：一旦 Patch 抛异常，模块已经留在 registeredModules 里，
            // 但它的补丁并没有打上——列表与实际状态不一致，此后 UnregisterModule
            // 还会去 Unpatch 一个从未装配过的模块。
            // 改成「装配成功才登记」，失败时尽力回滚半装配状态。
            try
            {
                module.Patch(harmony);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 模块装配失败 {module.ModuleName}: {ex.Message}");

                // 尽力回滚：Patch 可能已经打上了部分补丁，Unpatch 一次把半成品清掉。
                // 回滚本身也可能失败（前面的失败往往已经破坏了内部状态），
                // 所以再包一层，避免回滚异常盖掉真正的失败原因。
                try
                {
                    module.Unpatch(harmony);
                }
                catch (Exception rollbackEx)
                {
                    LogUtil.Error($"[PatchRegistry] 模块回滚失败 {module.ModuleName}: {rollbackEx.Message}");
                }

                return;
            }

            registeredModules.Add(module);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[PatchRegistry] 已注册模块: {module.ModuleName}");
            }
        }

        /// <summary>
        /// 反注册单个模块
        /// </summary>
        /// <param name="module">要反注册的模块</param>
        public static void UnregisterModule(IPatchModule module)
        {
            if (module == null) return;

            if (registeredModules.Contains(module))
            {
                module.Unpatch(harmony);
                registeredModules.Remove(module);

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogUtil.Message($"[PatchRegistry] 已反注册模块: {module.ModuleName}");
                }
            }
        }

        /// <summary>
        /// 获取所有已注册的模块
        /// </summary>
        /// <returns>模块列表的副本</returns>
        public static IReadOnlyList<IPatchModule> GetRegisteredModules()
        {
            return registeredModules.AsReadOnly();
        }

        /// <summary>
        /// 获取指定名称的模块
        /// </summary>
        /// <param name="moduleName">模块名称</param>
        /// <returns>找到的模块，未找到则返回null</returns>
        public static IPatchModule GetModule(string moduleName)
        {
            return registeredModules.FirstOrDefault(m => m.ModuleName == moduleName);
        }

        /// <summary>
        /// 反注册所有模块
        /// </summary>
        public static void UnregisterAllModules()
        {
            foreach (var module in registeredModules.ToList())
            {
                UnregisterModule(module);
            }
        }

        /// <summary>
        /// 签发一条分线通道
        /// 分线通道仍然受总线登记、自省与统一卸载管辖，
        /// 只是拥有独立的 Harmony ID，用于承载主干总线覆盖不到的场景。
        /// </summary>
        /// <param name="channelId">通道 ID，即 Harmony 实例 ID</param>
        /// <param name="reason">降级原因，必填</param>
        /// <param name="owner">责任人，通常是申请该通道的源文件名</param>
        /// <param name="targetMod">目标 Mod 名，ExternalModCompat 场景必填</param>
        /// <returns>该通道的 Harmony 实例；通道 ID 非法时回退为主干实例</returns>
        public static Harmony GetFallbackChannel(string channelId, PatchFallbackReason reason, string owner, string targetMod = null)
        {
            if (string.IsNullOrEmpty(channelId))
            {
                LogUtil.Error("[PatchRegistry] GetFallbackChannel 收到空的通道 ID，已回退到主干通道");
                return harmony;
            }

            // 同一通道 ID 只签发一次，重复申请直接复用，
            // 避免同 ID 的 Harmony 实例被反复创建、互相覆盖
            if (fallbackChannels.TryGetValue(channelId, out PatchFallbackChannel existing))
            {
                return existing.Instance;
            }

            Harmony channel = new Harmony(channelId);
            fallbackChannels[channelId] = new PatchFallbackChannel(channelId, reason, owner, targetMod, channel);

            // 声明为外部 Mod 兼容却没有写目标 Mod，属于登记信息不完整，必须报出来
            if (reason == PatchFallbackReason.ExternalModCompat && string.IsNullOrEmpty(targetMod))
            {
                LogUtil.Error($"[PatchRegistry] 分线通道 {channelId} 声明为外部 Mod 兼容，但未填写目标 Mod");
            }

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[PatchRegistry] 已签发分线通道: {channelId}（原因 {reason}，责任人 {owner}）");
            }

            return channel;
        }

        /// <summary>
        /// 获取所有已登记的分线通道
        /// </summary>
        /// <returns>分线通道列表的副本</returns>
        public static IReadOnlyList<PatchFallbackChannel> GetFallbackChannels()
        {
            return fallbackChannels.Values.ToList().AsReadOnly();
        }

        /// <summary>
        /// 生成补丁通道总览报告
        /// 用于回答「现在一共存在几条通道、每条为什么存在、归谁负责、各承载了多少条补丁」
        /// </summary>
        /// <returns>多行文本报告</returns>
        public static string BuildChannelReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[QING 补丁通道总览]");
            sb.AppendLine($"  主干通道 {MainHarmonyId}：已注册模块 {registeredModules.Count} 个，承载补丁 {CountPatchesByOwner(MainHarmonyId)} 条");

            if (fallbackChannels.Count == 0)
            {
                sb.AppendLine("  分线通道：无");
            }
            else
            {
                sb.AppendLine($"  分线通道：{fallbackChannels.Count} 条");
                foreach (PatchFallbackChannel channel in fallbackChannels.Values)
                {
                    string targetPart = string.IsNullOrEmpty(channel.TargetMod)
                        ? string.Empty
                        : $" → {channel.TargetMod}";
                    sb.AppendLine($"    · {channel.ChannelId}｜原因 {channel.Reason}｜责任人 {channel.Owner}{targetPart}｜承载补丁 {CountPatchesByOwner(channel.ChannelId)} 条");
                }
            }

            sb.AppendLine("  注：承载补丁按「补丁方法条数」计——一个目标方法上挂 3 个 Prefix 计 3 条，");
            sb.AppendLine("      与装配报告的「目标方法数」不是同一口径，两者合看才是完整图景。");

            return sb.ToString();
        }

        /// <summary>
        /// 统计某个 Harmony ID 实际承载的补丁条数
        ///
        /// 存在意义：装配报告只覆盖带 [HarmonyPatch] 的补丁类，
        /// 各模块通过 harmony.Patch 手工打上的补丁、以及分线通道打上的补丁都不在其中，
        /// 直接照装配报告念数字会长期低报。本方法按 owner 过滤，把这个缺口补上。
        ///
        /// 口径：数的是「补丁方法条数」，即 patch.owner == harmonyId 的 Patch 条目个数，
        /// 与 PatchClassProcessor.Patch() 返回的「目标方法数」口径不同，两者互补。
        /// </summary>
        /// <param name="harmonyId">Harmony ID，即补丁的 owner</param>
        /// <returns>该 ID 名下的补丁方法条数；入库失败时返回已数到的部分</returns>
        private static int CountPatchesByOwner(string harmonyId)
        {
            if (string.IsNullOrEmpty(harmonyId))
            {
                return 0;
            }

            int count = 0;

            try
            {
                // GetAllPatchedMethods 是 Harmony 的静态方法（实例版才叫 GetPatchedMethods，别混），
                // 返回的是全 AppDomain 被任何 Harmony ID 补过的方法，
                // 因此必须再用 patch.owner 过滤一次，否则会把其他 Mod 的补丁一并算进来。
                foreach (MethodBase method in Harmony.GetAllPatchedMethods())
                {
                    if (method == null)
                    {
                        continue;
                    }

                    // 必须写全限定名 HarmonyLib.Patches：本项目存在命名空间 QING_Traits.Patches，
                    // 裸写 Patches 会被解析成那个命名空间（CS0118），而不是补丁信息类型。
                    HarmonyLib.Patches patches = Harmony.GetPatchInfo(method);
                    if (patches == null)
                    {
                        continue;
                    }

                    count += CountOwnedPatches(patches.Prefixes, harmonyId);
                    count += CountOwnedPatches(patches.Postfixes, harmonyId);
                    count += CountOwnedPatches(patches.Transpilers, harmonyId);
                    count += CountOwnedPatches(patches.Finalizers, harmonyId);
                }
            }
            catch (Exception ex)
            {
                // 统计纯属观测，失败绝不允许影响任何功能，记一条错误后返回已数到的部分
                LogUtil.Error($"[PatchRegistry] 统计通道 {harmonyId} 的补丁条数失败: {ex.Message}");
            }

            return count;
        }

        /// <summary>
        /// 统计一组补丁中属于指定 owner 的条数
        /// </summary>
        /// <param name="patches">补丁集合，可能为 null</param>
        /// <param name="harmonyId">Harmony ID</param>
        /// <returns>命中条数</returns>
        private static int CountOwnedPatches(IEnumerable<Patch> patches, string harmonyId)
        {
            if (patches == null)
            {
                return 0;
            }

            int count = 0;

            foreach (Patch patch in patches)
            {
                if (patch != null && string.Equals(patch.owner, harmonyId, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// 统一卸载主干通道与全部分线通道
        /// 补上此前「只能卸载主干、分线需要逐个点名」的能力缺口
        /// </summary>
        public static void UnpatchAllChannels()
        {
            UnregisterAllModules();

            foreach (PatchFallbackChannel channel in fallbackChannels.Values)
            {
                try
                {
                    channel.Instance.UnpatchAll(channel.ChannelId);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[PatchRegistry] 卸载分线通道 {channel.ChannelId} 失败: {ex.Message}");
                }
            }

            try
            {
                harmony.UnpatchAll(MainHarmonyId);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 卸载主干通道失败: {ex.Message}");
            }

            LogUtil.Message($"[PatchRegistry] 已卸载主干通道与 {fallbackChannels.Count} 条分线通道");
        }

        /// <summary>
        /// 获取框架保留归属标签
        /// 这些标签不对应任何 IPatchModule，而是框架自身各层的逻辑归属。
        /// 对外暴露的目的：让审计器、监视面板等消费方能看到标签全貌，
        /// 不必各自硬编码一份副本——那种副本迟早会和 frameworkOwners 漂移，
        /// 而漂移后的表现是「补丁被误判为悬空标签」，极难反查。
        /// </summary>
        /// <returns>保留标签的只读副本</returns>
        public static IReadOnlyList<string> GetFrameworkOwners()
        {
            return frameworkOwners.ToList().AsReadOnly();
        }

        /// <summary>
        /// 判断一个归属标签是否有效
        /// 有效 = 框架保留标签，或某个已注册模块的 ModuleName。
        /// 归属审计用它来区分「已声明」与「悬空」，
        /// 这样审计器只需问总线「这个标签认不认识」，不必反向依赖注册表的内部结构。
        /// </summary>
        /// <param name="owner">归属标签</param>
        /// <returns>标签有效返回 true</returns>
        public static bool IsKnownOwner(string owner)
        {
            if (string.IsNullOrEmpty(owner))
            {
                return false;
            }

            if (frameworkOwners.Contains(owner))
            {
                return true;
            }

            foreach (IPatchModule module in registeredModules)
            {
                if (module != null && string.Equals(module.ModuleName, owner, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 获取补丁归属审计报告
        /// 对外查询入口，回答「现在有多少补丁类有主、多少游离、多少标签写错了」
        /// </summary>
        /// <param name="detail">true 返回逐条明细，false 只返回单行摘要</param>
        /// <returns>报告文本</returns>
        public static string GetPatchOwnershipReport(bool detail = false)
        {
            return detail ? PatchOwnershipAuditor.BuildDetailReport() : PatchOwnershipAuditor.BuildSummary();
        }

        /// <summary>
        /// 生成一页式补丁体系诊断报告
        /// 把三份报告拼在一起：通道总览（有哪些通道、各承载多少条补丁）、
        /// 装配摘要（多少补丁类装上去了、失败几个）、
        /// 归属摘要（多少有主、多少游离、多少标签写错）。
        /// 供监视面板与故障排查一次性取用，省去调用方自己拼三段并各自兜异常。
        /// </summary>
        /// <param name="detail">true 时附带装配明细与归属明细</param>
        /// <returns>多行文本报告</returns>
        public static string BuildFullDiagnosticReport(bool detail = false)
        {
            StringBuilder sb = new StringBuilder();

            // 三段各自独立兜异常：诊断面板最忌讳的就是「想看现状时报告本身炸了」，
            // 任何一段失败都不该让另外两段也拿不到。
            try
            {
                sb.Append(BuildChannelReport());
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[QING 补丁通道总览] 生成失败: {ex.Message}");
            }

            try
            {
                sb.AppendLine(PatchAssembler.BuildSummary());
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[QING 补丁装配报告] 生成失败: {ex.Message}");
            }

            try
            {
                sb.AppendLine(PatchOwnershipAuditor.BuildSummary());
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[QING 补丁归属审计] 生成失败: {ex.Message}");
            }

            if (!detail)
            {
                return sb.ToString();
            }

            try
            {
                sb.Append(PatchAssembler.BuildDetailReport());
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[QING 补丁装配明细] 生成失败: {ex.Message}");
            }

            try
            {
                sb.Append(PatchOwnershipAuditor.BuildDetailReport());
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[QING 补丁归属明细] 生成失败: {ex.Message}");
            }

            return sb.ToString();
        }
    }
}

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
    internal static class PatchRegistry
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
            bool assembleFailed = false;
            string assembleError = null;
            // 启动计时：补丁装配。这是启动期最重的一段（逐类反射 + Harmony 补丁织入），
            // 用成对写法而不是 using —— 中间夹着 catch，包起来反而看不清边界。
            long assembleStart = StartupTiming.Now();
            try
            {
                PatchAssembler.Assemble(harmony);
            }
            catch (Exception ex)
            {
                assembleFailed = true;
                assembleError = ex.Message;
                LogUtil.Error($"[PatchRegistry] 显式装配失败，批量补丁注册中断: {ex}");
            }
            StartupTiming.Mark("patches.assemble", assembleStart);

            // 补丁归属审计：先单独跑一遍把结果写进缓存，后面的排版只读缓存，
            // 不会因为审计本身出错而连统计数字都拿不到。
            // 审计是纯观测者，任何失败都不允许影响上方的装配结果。
            bool auditFailed = false;
            string auditError = null;
            // 启动计时：补丁归属审计。它会反射扫描全部类型，与装配同一量级，
            // 单独计时才能分清「装配慢」与「审计慢」。
            long auditStart = StartupTiming.Now();
            try
            {
                PatchOwnershipAuditor.Audit();
            }
            catch (Exception ex)
            {
                auditFailed = true;
                auditError = ex.Message;
                LogUtil.Error($"[PatchRegistry] 补丁归属审计失败: {ex}");
            }
            StartupTiming.Mark("patches.audit", auditStart);

            // 摘要（常驻可见）与明细（受 ShowDebugLog 控制）不在静态构造里直接输出。
            //
            // 原因有两条：
            //   1) 时序——本类的静态构造函数先于所有分线补丁执行，此刻 fallbackChannels 还是空的，
            //      直接读会把「8 条分线」报成 0 条；而且补丁类各自的静态构造会把日志夹进区块中间，
            //      把好不容易排好的对齐撕碎。
            //   2) 排版——整块报告必须在同一时刻连续吐出，左边缘的对齐才有意义。
            //
            // LongEventHandler.ExecuteWhenFinished 会把回调排到加载长事件结束后执行：
            // 那时所有补丁类都已静态构造完毕、分线通道齐全，且仍在主菜单出现之前，玩家看得见。
            // 若调用时没有进行中的长事件，该方法会同步执行，退化成原来的行为，不会更糟。
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                LogStartupReport(assembleFailed, assembleError, auditFailed, auditError);

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogStartupDetails();
                }

                // 无论明细开关是否打开都要清空延迟缓冲：开关关闭时 LogUtil.Detail 不产出任何内容，
                // 但缓冲区里的字符串仍然占着内存，不能留到下次进入主菜单。
                LogUtil.FlushDeferredDetails();
            });
        }

        /// <summary>
        /// 输出启动自检摘要（常规可见，不受 ShowDebugLog 开关控制）。
        ///
        /// 区块标题也由本方法输出：整块报告现在被 LongEventHandler 收拢到加载结束时一次性打印，
        /// 标题与条目必然连续，不会出现「标题孤零零、条目迟到几十行」的破排版。
        /// </summary>
        private static void LogStartupReport(bool assembleFailed, string assembleError,
            bool auditFailed, string auditError)
        {
            // 先算账、后打印：标题里的「N 项就绪 / M 项待补」需要提前知道全部结果
            int undeclared = 0;
            int dangling = 0;
            if (!auditFailed)
            {
                undeclared = PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Undeclared);
                dangling = PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Dangling);
            }

            int pending = 0;
            if (assembleFailed || PatchAssembler.UsedFallback || PatchAssembler.FailedCount > 0) pending++;
            if (auditFailed || undeclared > 0 || dangling > 0) pending++;

            // 五项体检：工作器 / 公式 / 补丁 / 通道 / 归属
            LogUtil.Section(pending > 0
                ? $"青的更多特性 2 · 启动自检（{5 - pending} 项就绪 · {pending} 项待补）"
                : "青的更多特性 2 · 启动自检（全部就绪）");

            // ---- 工作器 ----
            // 「跳过 N 个」只在真有 TraitDef 未加载时显示（多为未装 DLC 导致的条件化 Def），
            // 一切正常时不占版面。
            LogUtil.Item("工作器", $"{TraitWorkerRegistry.RegisteredCount} 个"
                + (TraitWorkerRegistry.SkippedCount > 0
                    ? $" · 跳过 {TraitWorkerRegistry.SkippedCount} 个（特性未加载）"
                    : "")
                + $" · Tick {TraitWorkerRegistry.TickWorkerCount}"
                + $" / Rare {TraitWorkerRegistry.TickRareWorkerCount}"
                + $" / Long {TraitWorkerRegistry.TickLongWorkerCount}");

            // ---- 公式 ----
            int formulaApplied = QING_LevelStageFormulaApplier.AppliedCount;
            LogUtil.Item("公式", formulaApplied > 0
                ? $"{formulaApplied} 个 HediffDef 已烘焙"
                : "无需烘焙（无配方型 HediffDef）");

            // ---- 补丁装配 ----
            if (assembleFailed)
            {
                LogUtil.Fail("补丁", $"显式装配中断：{assembleError}");
            }
            else if (PatchAssembler.UsedFallback)
            {
                LogUtil.Hint("补丁", "显式装配已降级为 PatchAll 兜底（归属审计未返回补丁类）");
            }
            else if (PatchAssembler.FailedCount > 0)
            {
                LogUtil.Fail("补丁", $"{PatchAssembler.TotalCount} 类 · 失败 {PatchAssembler.FailedCount}"
                    + "（开启「详细日志」可查）");
            }
            else
            {
                LogUtil.Item("补丁", $"{PatchAssembler.TotalCount} 类"
                    + $" · {PatchAssembler.AppliedCount} 条 · 失败 0");
            }

            // ---- 通道：主干模块数与分线通道数，外加主干通道实际承载的补丁条数 ----
            LogUtil.Item("通道", $"{registeredModules.Count} 主干 + {fallbackChannels.Count} 分线"
                + $" · {CountPatchesByOwner(MainHarmonyId)} 条在管");

            // ---- 补丁归属 ----
            if (auditFailed)
            {
                LogUtil.Fail("归属", $"审计失败：{auditError}");
                return;
            }

            LogUtil.Item("归属", $"{PatchOwnershipAuditor.CountOf(PatchOwnershipStatus.Declared)} 已声明"
                + $" / {undeclared} 游离 / {dangling} 悬空");

            // 归属不完整时给一条明确指引，而不是让玩家自己去猜该看哪里
            if (undeclared > 0 || dangling > 0)
            {
                LogUtil.Hint("待补", $"{undeclared + dangling} 个补丁类归属不完整"
                    + "（开启「详细日志」可查）");
            }
        }

        /// <summary>
        /// 输出启动自检明细（受 ShowDebugLog 开关控制）。
        ///
        /// 与旧实现的关键差异：不再把含换行符的多行字符串塞进一次 Log.Message。
        /// 1.7 的日志窗口行高被 Math.Min(30f, ...) 封顶，多行文本会被裁成两行，
        /// 所以这里改成「一个区块一条标题 + 每个条目单独一条日志」，
        /// 并用 LogUtil.DetailItem 折行，避免几十个模块名各占一行。
        /// </summary>
        private static void LogStartupDetails()
        {
            // 明细区块的「只打一次标题」状态复位（本方法目前只跑一次，留着防止将来重入）
            ownershipDetailHeaderPrinted = false;

            // ---- 模块：14 个模块名折成一行 ----
            if (registeredModules.Count > 0)
            {
                List<string> moduleNames = new List<string>(registeredModules.Count);
                foreach (IPatchModule module in registeredModules)
                {
                    if (module != null) moduleNames.Add(module.ModuleName);
                }

                LogUtil.Detail($"补丁模块 {moduleNames.Count} 个");
                LogUtil.DetailItem(LogUtil.Join(moduleNames));
            }

            // ---- 分线通道：通道 ID ｜ 原因 ｜ 责任人 ｜ 承载条数 ----
            if (fallbackChannels.Count > 0)
            {
                LogUtil.Detail($"分线通道 {fallbackChannels.Count} 条");
                foreach (PatchFallbackChannel channel in fallbackChannels.Values)
                {
                    string targetPart = string.IsNullOrEmpty(channel.TargetMod)
                        ? string.Empty
                        : $" → {channel.TargetMod}";
                    LogUtil.DetailItem($"{channel.ChannelId}｜{channel.Reason}｜{channel.Owner}{targetPart}"
                        + $"｜{CountPatchesByOwner(channel.ChannelId)} 条");
                }
            }

            // ---- 装配失败项：成功的 93 类不再逐条列（纯噪音），只列失败的 ----
            IReadOnlyList<PatchAssemblyRecord> records = PatchAssembler.GetRecords();
            List<PatchAssemblyRecord> failedRecords = new List<PatchAssemblyRecord>();
            for (int i = 0; i < records.Count; i++)
            {
                if (!records[i].Succeeded) failedRecords.Add(records[i]);
            }

            if (failedRecords.Count > 0)
            {
                LogUtil.Detail($"装配失败 {failedRecords.Count} 条");
                foreach (PatchAssemblyRecord record in failedRecords)
                {
                    LogUtil.DetailItem($"[{record.Owner}] {record.FullName}：{record.FailureMessage}");
                }
            }

            // ---- 归属异常项：游离与悬空的类型名 ----
            AppendOwnershipDetail(PatchOwnershipStatus.Dangling, "悬空");
            AppendOwnershipDetail(PatchOwnershipStatus.Undeclared, "游离");

            // 延迟明细（外部 Mod 兼容等）由调用方在最后统一 Flush，这里不重复输出
        }

        /// <summary>「补丁归属」明细区块的标题是否已输出（同一次报告只出一次标题）</summary>
        private static bool ownershipDetailHeaderPrinted;

        /// <summary>归属条目并入单行显示的数量上限，超过则逐条展开</summary>
        private const int MaxInlineOwnershipEntries = 3;

        /// <summary>
        /// 追加某一归属状态的明细条目（无则整段跳过，避免打出「（无）」占位噪音）
        /// </summary>
        private static void AppendOwnershipDetail(PatchOwnershipStatus status, string title)
        {
            IReadOnlyList<PatchOwnershipEntry> entries = PatchOwnershipAuditor.GetEntries(status);
            if (entries == null || entries.Count == 0) return;

            // 悬空与游离共用「补丁归属」一个区块标题，标题只在第一次有内容时输出
            if (!ownershipDetailHeaderPrinted)
            {
                LogUtil.Detail("补丁归属");
                ownershipDetailHeaderPrinted = true;
            }

            // 数量少就并成一行（游离通常只有一两个），多了才展开，免得半屏都是类型名
            if (entries.Count <= MaxInlineOwnershipEntries)
            {
                List<string> names = new List<string>(entries.Count);
                for (int i = 0; i < entries.Count; i++)
                {
                    names.Add(FormatOwnershipEntry(status, entries[i]));
                }

                LogUtil.DetailItem($"{title}（{entries.Count}）：{string.Join("、", names)}");
                return;
            }

            LogUtil.DetailItem($"{title}（{entries.Count}）：");
            for (int i = 0; i < entries.Count; i++)
            {
                LogUtil.DetailItem("  " + FormatOwnershipEntry(status, entries[i]));
            }
        }

        /// <summary>统一条目格式：游离本来就没有归属模块，只给类型名</summary>
        private static string FormatOwnershipEntry(PatchOwnershipStatus status, PatchOwnershipEntry entry)
        {
            return status == PatchOwnershipStatus.Undeclared
                ? entry.FullName
                : $"{entry.FullName} → {entry.Owner}";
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
                        LogUtil.Error($"[PatchRegistry] 创建模块实例失败 {type.Name}: {ex}");
                    }
                }

                instances.Sort(CompareModulesByName);

                // 注册模块（RegisterModule 内部负责装配失败的隔离与回滚）
                foreach (IPatchModule module in instances)
                {
                    RegisterModule(module);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 发现模块时出错: {ex}");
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
                LogUtil.Error($"[PatchRegistry] 模块装配失败 {module.ModuleName}: {ex}");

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

            // 模块注册不再逐条打印：14 个模块各占一行纯属刷屏，
            // 改为在启动自检的明细区一次性折行列出（见 LogStartupDetails）。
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

            // 通道签发不再逐条打印：8 条「已签发分线通道...」会淹掉摘要，
            // 改为在启动自检的明细区统一列出（见 LogStartupDetails）。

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
                LogUtil.Error($"[PatchRegistry] 统计通道 {harmonyId} 的补丁条数失败: {ex}");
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
                    LogUtil.Error($"[PatchRegistry] 卸载分线通道 {channel.ChannelId} 失败: {ex}");
                }
            }

            try
            {
                harmony.UnpatchAll(MainHarmonyId);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[PatchRegistry] 卸载主干通道失败: {ex}");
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

using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 堆叠限制修复器。
    ///
    /// 背景：本 Mod 的几件关键物品（特性提取剂 / 移除剂 / 复制剂 / 突变剂 / 特性磁盘 / 提纯剂）
    /// 必须在世界上以「堆叠数恒为 1」存在，原因是它们要么一边使用一边存储状态
    /// （例如特性复制剂第一次使用存储特性、第二次使用注入），要么各自持有独立实例数据
    /// （例如突变剂 CompMutationTraits.Traits）。一旦被外部 Mod 提升堆叠上限，
    /// 就会出现「两个不同特性的突变剂叠在一起」「用了其中一个、另一个的特性数据错乱」这类问题。
    ///
    /// 三道防线（按执行顺序）：
    ///   防线 0【源头】  各 ThingDef 的 XML 已显式声明 &lt;stackLimit&gt;1&lt;/stackLimit&gt;，
    ///                   原版 ThingDef.stackLimit 字段默认值也是 1，这是最可靠的一层。
    ///   防线 1【拦截】  Patch 外部堆叠类 Mod（OgreStack）的改写方法，它一改完我们立刻改回来。
    ///   防线 2【兜底】  多层延迟长事件，在启动流程后段再强制扫一遍，覆盖「不经过已知改写方法」的情况。
    ///
    /// 免责说明：OgreStack 为闭源 Mod，本文件不对其内部实现做任何断言。
    ///           防线 1 是「假设它经由 ModifyStackSizes 改写」的保守拦截；
    ///           正因为无法确认它的全部改写路径，防线 2 才会保留多层延迟兜底。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class StackLimitFixer
    {
        /// <summary>
        /// 必须始终保持「堆叠数为 1」的物品 defName 清单。
        ///
        /// 命名提醒：本 Mod 中部分物品的 defName 带 QING_ 前缀、部分不带，
        /// 填写时必须与 XML 中的 defName 逐字一致，
        /// 否则 GetNamedSilentFail 只会静默返回 null，监控条目会彻底失效且难以察觉。
        /// 每一项都已核对 MoreTraits/1.6/Defs/Items/Trait_Item.xml 中的实际写法。
        /// </summary>
        private static readonly List<string> DefsToFix = new List<string>
        {
            // ── 有状态物品：使用过程中会存/取数据，堆叠必然导致数据紊乱 ──
            "TraitExtractor",                  // 特性提取剂（第一次使用提取特性并存储）
            "TraitRemover",                    // 特性移除剂
            "QING_TraitCopier",                // 特性复制剂（第一次存储、第二次注入）
            "QING_TraitMutationAgent",         // 特性突变剂（CompMutationTraits 各持有一份随机特性）

            // ── 唯一性高级物品：堆叠无收益，且会破坏"一件一物"的呈现与逻辑 ──
            "QING_ArchotechTraitExtractor",    // 超凡特性提取剂
            "QING_TraitDisk",                  // 特性磁盘（磁盘记录单一特性，堆叠会混淆）
            "QING_CharacteristicPurifiers"     // 特性提纯剂
        };

        /// <summary>
        /// DefsToFix 的快速查询集合，避免在 SpawnSetup 这个高频路径上做线性查找。
        /// 与 DefsToFix 同时初始化，两者内容必须保持一致。
        /// </summary>
        private static readonly HashSet<string> DefNamesToFixSet = new HashSet<string>(DefsToFix);

        /// <summary>
        /// 已经报告过堆叠异常的 defName，用于把诊断日志限制为「每种物品只报一次」。
        /// 纯主线程访问（SpawnSetup 只会从主线程调用），无需加锁。
        /// </summary>
        private static readonly HashSet<string> ReportedStackAnomalies = new HashSet<string>();

        static StackLimitFixer()
        {
            // 防线 1：拦截已知的堆叠类 Mod
            PatchOgreStack();

            // 诊断：监控这些物品在生成时是否已经带着非法堆叠数
            PatchSpawnSetupDiagnostics();

            // 防线 2：多层延迟长事件兜底。
            // 嵌套 QueueLongEvent 保证事件在主线程队列中按序追加执行，
            // 最内层放在启动流程末尾，用来覆盖「启动阶段结束后才发生的改写」。
            LongEventHandler.QueueLongEvent(() =>
            {
                LongEventHandler.QueueLongEvent(() =>
                {
                    LongEventHandler.QueueLongEvent(() =>
                    {
                        ForceFixStackLimits("Final Fallback");
                    }, "QING_StackFix_Final", false, null);
                }, "QING_StackFix_Delay1", false, null);
            }, "QING_StackFix_Delay2", false, null);
        }

        /// <summary>
        /// 防线 1：如果检测到 OgreStack，就拦截它的堆叠上限改写方法。
        /// 注意：这里用反射按类型名查找，OgreStack 不存在时静默跳过，不产生任何报错。
        /// </summary>
        private static void PatchOgreStack()
        {
            try
            {
                Type ogreType = AccessTools.TypeByName("OgreStack.OgreStackMod");
                if (ogreType == null)
                {
                    // 未安装 OgreStack：本层无需工作，防线 0 与防线 2 已足够
                    return;
                }

                MethodInfo targetMethod = AccessTools.Method(ogreType, "ModifyStackSizes");
                if (targetMethod == null)
                {
                    // 对方改了方法名：记录一条警告便于日后跟进，但不影响游戏运行
                    LogUtil.Warning("[QING_Traits] Detected OgreStack but could not find ModifyStackSizes; stack limit protection relies on delayed fallback only.");
                    return;
                }

                // 走总线申请分线通道：目标方法来自 OgreStack 模组，
                // 运行时才能确定其是否在场与是否改了方法名，属于外部 Mod 兼容场景。
                // 通道 ID 已由 "QING.StackFix" 对齐为 "QING_Traits.StackFix"，前缀与项目其余分线一致。
                QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                    "QING_Traits.StackFix",
                    QING_Traits.PatchSystem.PatchFallbackReason.ExternalModCompat,
                    "StackLimitFixer_堆叠限制修复.cs",
                    "OgreStack").Patch(
                    targetMethod,
                    postfix: new HarmonyMethod(typeof(StackLimitFixer), nameof(OgreStack_Postfix))
                );
                LogUtil.Message("[QING_Traits] Detected OgreStack. Applied compatibility patch to prevent item stacking.");
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] Failed to patch OgreStack: {ex.Message}");
            }
        }

        /// <summary>
        /// 诊断层：挂在 Thing 与 ThingWithComps 的 SpawnSetup 上，
        /// 一旦发现清单内物品带着 stackCount &gt; 1 生成，就记录是谁触发的。
        ///
        /// 为什么要挂两个类型：
        ///   - Thing 是基类，覆盖所有直接继承它的物品；
        ///   - ThingWithComps 重写了 SpawnSetup，本 Mod 这些物品都带 comps，走的是这一支。
        ///   两支都挂才能保证不漏。
        ///
        /// 为什么放在 SpawnSetup 而不是别处：
        ///   原版 Thing.SpawnSetup(stkl) 里本身就有「stackCount &gt; def.stackLimit 就截断并报错」的保底，
        ///   我们的前缀比它更早执行，因此能拿到【被截断之前的真实堆叠数】，
        ///   这样日志里同时能看到「为什么会截断」。
        /// </summary>
        private static void PatchSpawnSetupDiagnostics()
        {
            try
            {
                // 走总线申请分线通道：诊断层挂在原版 SpawnSetup 上，
                // 调用频率远高于主干补丁，需要能单独观测与单独关闭。
                // 通道 ID 已由 "QING.StackFix.Diagnostics" 对齐为 "QING_Traits.StackFix.Diagnostics"。
                //
                // 注意：本条与上面的 OgreStack 兼容补丁【不合并】到同一条通道——
                // 两者降级原因不同（ExternalModCompat vs PerformanceIsolation），
                // 责任边界也不同：诊断层要能单独关掉而不影响 OgreStack 兼容，
                // 合并后就会失去这个粒度。前缀对齐即可，粒度不能丢。
                Harmony harmony = QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                    "QING_Traits.StackFix.Diagnostics",
                    QING_Traits.PatchSystem.PatchFallbackReason.PerformanceIsolation,
                    "StackLimitFixer_堆叠限制修复.cs");
                MethodInfo prefixMethod = AccessTools.DeclaredMethod(
                    typeof(StackLimitFixer), nameof(SpawnSetup_Prefix));

                if (prefixMethod == null)
                {
                    LogUtil.Warning("[QING_Traits] Stack diagnostics disabled: could not resolve SpawnSetup_Prefix.");
                    return;
                }

                // Thing：基类实现，覆盖所有直接继承它的物品
                PatchSpawnSetup(harmony, typeof(Thing), prefixMethod);

                // ThingWithComps：重写了 SpawnSetup，带 comps 的物品走这里
                PatchSpawnSetup(harmony, typeof(ThingWithComps), prefixMethod);
            }
            catch (Exception ex)
            {
                // 诊断属于附加能力，失败绝不能拖累游戏启动
                LogUtil.Warning($"[QING_Traits] Failed to install stack diagnostics: {ex.Message}");
            }
        }

        /// <summary>
        /// 对指定类型上声明的 SpawnSetup 挂前缀补丁。类型或方法缺失时静默跳过。
        /// </summary>
        private static void PatchSpawnSetup(Harmony harmony, Type thingType, MethodInfo prefixMethod)
        {
            MethodInfo original = AccessTools.DeclaredMethod(thingType, "SpawnSetup");
            if (original == null)
            {
                return;
            }

            harmony.Patch(original, prefix: new HarmonyMethod(prefixMethod));
        }

        /// <summary>
        /// 诊断前缀：物品生成时检查它是否属于「必须堆叠数为 1」的清单。
        /// 命中异常则记录一次警告，同种物品只报一次，避免刷屏。
        ///
        /// 返回值恒为 true —— 本方法只观察，绝不改变原版行为。
        /// </summary>
        public static bool SpawnSetup_Prefix(Thing __instance)
        {
            try
            {
                // SpawnSetup 会覆盖全部 Thing，绝大多数不是我们关心的物品，
                // 所以第一层过滤必须极快：先判空，再做 O(1) 的集合查找。
                if (__instance == null || __instance.def == null)
                {
                    return true;
                }

                string defName = __instance.def.defName;
                if (defName == null || !DefNamesToFixSet.Contains(defName))
                {
                    return true;
                }

                // 同一件物品的多次刷新（读档、重新生成）只报告一次，防止日志被灌满；
                // 之后再次出现不同数量的异常也不会再报，这是刻意为之的取舍：
                // 诊断的价值在于「告诉我们确实发生了」，而不在于记录每一次发生。
                if (!ReportedStackAnomalies.Add(defName))
                {
                    return true;
                }

                if (__instance.stackCount > 1)
                {
                    // 注意：此处必须输出英文格式的标识信息，方便玩家复制粘贴给我们排查。
                    // 这里刻意不使用 Translate() —— 这是面向开发者的诊断信息，
                    // 中文玩家看到 defName 与数字反而更容易定位问题，也省去翻译维护成本。
                    LogUtil.Warning(
                        $"[QING_Traits] Stack anomaly: {__instance.def.defName} ({__instance.def.label}) spawned with " +
                        $"stackCount={__instance.stackCount} but it must always be 1. " +
                        $"Current stackLimit={__instance.def.stackLimit}. " +
                        $"An external stack-size mod likely raised the limit of this def.");
                }
                else
                {
                    // stackCount 正常但 def.stackLimit 被改大：同样值得记录，
                    // 因为这说明外部 Mod 已经改写了定义，后续生成随时可能出现堆叠。
                    LogUtil.Warning(
                        $"[QING_Traits] Stack limit anomaly: {__instance.def.defName} ({__instance.def.label}) has " +
                        $"stackLimit={__instance.def.stackLimit} but it must always be 1. " +
                        $"An external stack-size mod likely modified this def.");
                }
            }
            catch (Exception ex)
            {
                // 观察者自身绝不能成为崩溃源：任何异常都吞掉，只留一条静默记录
                LogUtil.Warning($"[QING_Traits] Stack diagnostics prefix error: {ex.Message}");
            }

            // 恒返回 true，交还原版继续正常生成流程
            return true;
        }

        /// <summary>
        /// OgreStack 改写堆叠上限后的后置处理：立刻把清单内物品的上限改回 1。
        /// </summary>
        public static void OgreStack_Postfix()
        {
            ForceFixStackLimits("OgreStack Postfix");
        }

        /// <summary>
        /// 把清单内物品的 stackLimit 强制改回 1。
        ///
        /// 只修改 Def（原型），不触碰任何已存在于世界上的物品实例 ——
        /// Thing.stackCount 是存档中的独立字段，改 Def 不会追溯修改已有堆叠，
        /// 因此本方法不会造成「已有物品凭空丢失」。
        /// </summary>
        private static void ForceFixStackLimits(string source)
        {
            bool anyChanged = false;
            foreach (string defName in DefsToFix)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def != null && def.stackLimit > 1)
                {
                    def.stackLimit = 1;
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                LogUtil.Message($"[QING_Traits] Stack limits enforced to 1 by {source}.");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 层级公式生成器 —— 启动期一次性把「公式」烘焙成 HediffDef.stages
    ///
    /// 【设计意图】
    /// 手写 N 个 stage 极其啰嗦，尤其是指数成长（如每层 ×1.05 一直堆到 20 层）。
    /// 本类在游戏启动阶段（Def 全部加载完成、StaticConstructorOnStartup 触发时）
    /// 扫描所有 HediffDef，发现挂载了 ModExtension_QING_LevelStageFormula 的 def，
    /// 就按其公式生成完整 stages 列表并直接写入 def.stages。
    ///
    /// 【为什么放在启动期而不是运行时】
    ///   - 只构建一次，之后所有属性计算走原版 StatWorker 路径，零额外开销
    ///   - 不修改全局 maxSeverity，不会污染其它 mod 或存档
    ///   - 生成的 stages 是「真实存在的档位」，属性面板、UI 都能正常读取
    ///
    /// 【安全约束】
    ///   - 仅当 def.stages 为空时才生成；已有手写 stages 的 def 一律跳过并打警告
    ///   - 仅处理 hediffClass 是 Hediff_QING_Level（或其子类）的 def
    ///   - 同时挂载 ModExtension_QING_ContinuousStage 的 def 直接跳过（曲线模式优先）
    ///   - 用一个静态标志防止重复执行（例如开发者模式重载 Def 时）
    /// </summary>
    [StaticConstructorOnStartup]
    public static class QING_LevelStageFormulaApplier
    {
        /// <summary>本模块在日志中显示的名称</summary>
        private const string ModuleName = "层级公式生成器";

        /// <summary>是否已执行过（防止重复烘焙）</summary>
        private static bool applied;

        /// <summary>本次启动实际烘焙的 HediffDef 数量（供启动自检报告读取）</summary>
        public static int AppliedCount { get; private set; }

        /// <summary>
        /// 静态构造函数：由 RimWorld 在 Def 加载完成后自动调用。
        /// </summary>
        static QING_LevelStageFormulaApplier()
        {
            ApplyAll();
        }

        /// <summary>
        /// 扫描全部 HediffDef 并按公式生成 stages。
        /// </summary>
        private static void ApplyAll()
        {
            if (applied) return;
            applied = true;

            List<HediffDef> allDefs = DefDatabase<HediffDef>.AllDefsListForReading;
            if (allDefs == null) return;

            int appliedCount = 0;

            foreach (HediffDef def in allDefs)
            {
                // 防御性空值检查：Def 列表理论上不会出现 null，但读档/热重载时不可假设
                if (def == null) continue;

                ModExtension_QING_LevelStageFormula ext =
                    def.GetModExtension<ModExtension_QING_LevelStageFormula>();
                if (ext == null) continue;

                // 只处理「可堆叠层级状态」，避免误伤其它 Hediff
                if (def.hediffClass == null || !typeof(Hediff_QING_Level).IsAssignableFrom(def.hediffClass))
                {
                    LogUtil.Warning(ModuleName,
                        $"定义 {def.defName} 挂载了层级公式扩展，但 hediffClass 不是 Hediff_QING_Level，已跳过。");
                    continue;
                }

                // 曲线模式与公式模式互斥：曲线模式下 stages 不生效，公式烘焙无意义
                if (def.HasModExtension<ModExtension_QING_ContinuousStage>())
                {
                    LogUtil.Warning(ModuleName,
                        $"定义 {def.defName} 同时挂载了连续曲线扩展，公式扩展不生效（以曲线模式为准），已跳过。");
                    continue;
                }

                // 已有手写 stages：绝不覆盖玩家的手写配置
                if (def.stages != null && def.stages.Count > 0)
                {
                    LogUtil.Warning(ModuleName,
                        $"定义 {def.defName} 已存在手写 stages（{def.stages.Count} 档），公式扩展不生效，已跳过。");
                    continue;
                }

                // 真正烘焙：把公式算出的档位列表直接写入 def
                try
                {
                    def.stages = ext.BuildStages();
                    appliedCount++;
                }
                catch (Exception ex)
                {
                    // 单个 def 失败不影响其它 def，也不让异常打断 Def 加载流程
                    LogUtil.Error(ModuleName,
                        $"定义 {def.defName} 生成 stages 失败，已跳过：{ex.Message}");
                }
            }

            // 不在加载期直接打日志：此时补丁类还没完成静态构造，日志会被夹在别人的输出中间。
            // 只把数量记下来，由 PatchRegistry 的启动自检统一排版输出。
            AppliedCount = appliedCount;
        }
    }
}

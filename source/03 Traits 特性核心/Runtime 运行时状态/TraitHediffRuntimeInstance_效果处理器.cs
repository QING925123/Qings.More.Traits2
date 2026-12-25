using System;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 效果处理

        /// <summary>
        /// 检查是否到达间隔检查时间，并返回是否应该应用/移除效果
        ///
        /// 性能优化v3（统一检查间隔 + 分级响应）：
        /// 1. 立即赋予模式也使用间隔检查机制，避免每Tick都执行完整条件检测
        /// 2. 动态分级间隔：未附加时60Tick（1秒）快速响应，已附加时180Tick（3秒）降低开销
        /// 3. 统一 lastCheckTicks 字典管理，避免两套机制重复代码
        /// 4. 状态已附加时降低66%的检测频率，显著提升大场景性能
        ///
        /// 性能优化v2：接受外部传入的 currentTick 参数，避免重复获取
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="isForced">是否强制模式</param>
        /// <param name="shouldApply">输出：是否应该应用效果</param>
        /// <param name="shouldRemove">输出：是否应该移除效果</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        /// <returns>是否需要进行条件判断（true=需要进一步判断，false=未到时间）</returns>
        private bool ShouldCheckEffect(HediffApplicationConfig config, bool isForced, out bool shouldApply, out bool shouldRemove, int currentTick = -1)
        {
            shouldApply = false;
            shouldRemove = false;

            // 强制模式：跳过间隔检查，但仍需对有持续条件的配置执行条件判断
            // 修复（v3.1）：原逻辑在强制模式下直接 shouldApply=true，
            // 导致天赋异禀、合成代谢工艺等心情条件配置在特性刚添加时无视心情条件直接赋予Hediff
            if (isForced)
            {
                // 非持续条件类（静态配置）：直接应用
                if (!config.NeedsContinuousCheck)
                {
                    shouldApply = true;
                    return false;
                }

                // 持续条件类：必须执行条件检查
                // 例如心情>=90才触发的天赋异禀，在强制模式下也要先检查心情值
                if (CheckConditions(config))
                {
                    shouldApply = true;
                }
                else
                {
                    // 条件不满足：移除已有的Hediff（处理特性重新添加场景下残留的旧状态）
                    shouldRemove = true;
                }
                return false;
            }

            // 统一使用 lastCheckTicks 字典管理检查间隔
            lastCheckTicks ??= [];

            // 获取当前Tick
            int tick = currentTick >= 0 ? currentTick : GenTicks.TicksGame;

            // ✅ v3优化：动态分级检查间隔
            // 未附加状态：60Tick（1秒）快速响应环境变化
            // 已附加状态：180Tick（3秒）降低持续检测开销
            bool hasHediff = pawn.SafeHasHediff(config.hediffDef);
            int baseInterval = hasHediff ? 180 : 60;

            // 如果配置了自定义间隔，优先使用配置值
            int checkInterval = config.checkIntervalOverride > 0 ? config.checkIntervalOverride : baseInterval;

            // 首次检查：初始化时间戳，不执行检测（避免初始化瞬间的性能尖峰）
            if (!lastCheckTicks.TryGetValue(config.hediffDef, out _))
            {
                lastCheckTicks[config.hediffDef] = tick;

                // 立即赋予模式 + 条件触发类：首次仍需检查（确保状态正确）
                if (config.applyImmediately && config.NeedsContinuousCheck)
                {
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                    }
                    else
                    {
                        shouldRemove = true;
                    }
                    return false;
                }

                // 非立即赋予模式 或 非条件触发类：让调用方处理
                return true;
            }

            // 未到检查时间：跳过
            if (tick - lastCheckTicks[config.hediffDef] < checkInterval)
            {
                return false;
            }

            // 到达检查时间：更新时间戳并执行检测
            lastCheckTicks[config.hediffDef] = tick;

            // ========== 立即赋予模式 ==========
            if (config.applyImmediately)
            {
                // 条件触发类：执行条件检查
                if (config.NeedsContinuousCheck)
                {
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                    }
                    else
                    {
                        shouldRemove = true;
                    }
                    return false;  // 已完成判断
                }

                // 非条件触发类：直接应用
                shouldApply = true;
                return false;
            }

            // ========== 非立即赋予模式 ==========
            if (config.NeedsContinuousCheck)
            {
                if (CheckConditions(config))
                {
                    shouldApply = true;
                }
                else
                {
                    shouldRemove = true;
                }
            }
            else
            {
                shouldApply = true;
            }

            return false;
        }

        /// <summary>
        /// 处理自身效果
        /// 
        /// 性能优化v2：接受外部传入的 currentTick 参数，传递给 ShouldCheckEffect
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="isForced">是否强制模式</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        private void HandleSelfEffect(HediffApplicationConfig config, bool isForced, int currentTick = -1)
        {

            // 使用统一的间隔检查逻辑（避免代码重复）
            bool needsConditionCheck = ShouldCheckEffect(config, isForced, out bool shouldApply, out bool shouldRemove, currentTick);

            if (needsConditionCheck)
            {
                // 修复（v3.1）：强制模式下也必须检查持续条件
                // 原 isForced 分支直接 shouldApply=true，导致心情条件等被绕过
                if (isForced)
                {
                    if (config.NeedsContinuousCheck)
                    {
                        if (CheckConditions(config))
                        {
                            shouldApply = true;
                        }
                        else
                        {
                            shouldRemove = true;
                        }
                    }
                    else
                    {
                        shouldApply = true;
                    }
                }
                else if (config.NeedsContinuousCheck)
                {
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                    }
                    else
                    {
                        shouldRemove = true;
                    }
                }
                else
                {
                    shouldApply = true;
                }
            }

            if (shouldApply)
            {
                ApplyToPawn(pawn, config, isForced);
            }
            else if (shouldRemove)
            {
                RemoveHediffFromPawn(pawn, config.hediffDef);
            }
        }

        /// <summary>
        /// 处理范围效果
        ///
        /// 性能优化v2：接受外部传入的 currentTick 参数，传递给 ShouldCheckEffect
        /// 修复v3：移除isSelfManaged限制，确保所有状态在条件失效时都能被正确移除
        /// 修复说明：虚天同契的VoidCalling状态在取消征召后无法移除的问题
        /// </summary>
        /// <param name="config">健康状态配置</param>
        /// <param name="isForced">是否强制模式</param>
        /// <param name="isSelfManaged">是否是自管理健康状态</param>
        /// <param name="currentTick">当前游戏Tick（由 Tick() 方法传入，-1 时自行获取）</param>
        private void HandleRadiusEffect(HediffApplicationConfig config, bool isForced, bool isSelfManaged = false, int currentTick = -1)
        {
            if (pawn.Map == null && !isForced) return;

            // 使用统一的间隔检查逻辑（避免代码重复）
            bool needsConditionCheck = ShouldCheckEffect(config, isForced, out bool shouldApply, out bool shouldRemove, currentTick);

            if (needsConditionCheck)
            {
                if (isForced)
                {
                    if (config.NeedsContinuousCheck)
                    {
                        if (CheckConditions(config))
                        {
                            shouldApply = true;
                            shouldRemove = false;
                        }
                        else
                        {
                            shouldApply = false;
                            shouldRemove = true;
                        }
                    }
                    else
                    {
                        shouldApply = true;
                        shouldRemove = false;
                    }
                }
                else if (config.NeedsContinuousCheck)
                {
                    if (CheckConditions(config))
                    {
                        shouldApply = true;
                        shouldRemove = false;
                    }
                    else
                    {
                        shouldApply = false;
                        shouldRemove = true;
                    }
                }
                else
                {
                    shouldApply = true;
                    shouldRemove = false;
                }
            }

            if (shouldApply)
            {
                ApplyRadiusEffect(config, isSelfManaged, isForced);
            }
            else if (shouldRemove)
            {
                // ✅ 核心修复：移除!isSelfManaged条件限制
                // 原因：VoidCalling等普通Hediff不是自管理状态，但原逻辑会跳过它们的移除操作
                // 现在统一处理：只要shouldRemove=true就执行移除，无论是否自管理
                RemoveAllHediffsForApplication(config);
            }
            else
            {
                // 未到重算间隔时仅处理离图和越界，完整扫描已在 ApplyRadiusEffect 内完成清理。
                CleanupAffectedPawns(config);
            }
        }

        /// <summary>
        /// 处理击杀触发效果
        /// </summary>
        private void HandleKillTrigger(HediffApplicationConfig config)
        {
            bool isActive = IsKillEffectActive(config);
            bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

            if (isActive)
            {
                // 击杀效果处于活跃期
                if (config.affectSelf)
                {
                    ApplyToPawn(pawn, config);
                }

                if (config.IsRadiusEffect)
                {
                    ApplyRadiusEffect(config, isSelfManaged);
                }
            }
            else if (!isSelfManaged)
            {
                // 击杀效果已过期，只有非自管理健康状态才会被移除
                RemoveAllHediffsForApplication(config);
            }
        }

        #endregion
    }
}

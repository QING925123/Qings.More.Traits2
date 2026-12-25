using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using QING_Traits.ConditionCheckers;

namespace QING_Traits
{

    /// <summary>解析参数，管理组合检查上下文的借用与归还，并处理配置校验和首次检查。</summary>
    public partial class QING_HediffComp_DynamicTrigger
    {
        #region 参数解析工具方法

        /// <summary>
        /// 解析目标类型字符串为 LivingThingKind 枚举
        /// 支持单个值或逗号分隔的组合值
        /// </summary>
        private static LivingThingKind ParseTargetKinds(string value)
        {
            if (string.IsNullOrEmpty(value))
                return LivingThingKind.All;

            LivingThingKind result = LivingThingKind.None;
            var parts = value.Split(',');

            foreach (var part in parts)
            {
                string trimmed = part.Trim().ToLowerInvariant();
                result |= trimmed switch
                {
                    "humanlike" or "human" or "pawn" => LivingThingKind.Humanlike,
                    "animal" or "creature" => LivingThingKind.Animal,
                    "mechanoid" or "mech" => LivingThingKind.Mechanoid,
                    "all" or "any" => LivingThingKind.All,
                    _ => LivingThingKind.None
                };
            }

            // 如果解析结果为空，默认返回All
            return result == LivingThingKind.None ? LivingThingKind.All : result;
        }

        /// <summary>
        /// 解析检测模式字符串为 NearbyLivingThingCheckMode 枚举
        /// </summary>
        private static NearbyLivingThingCheckMode ParseCheckMode(string value)
        {
            return value?.ToLowerInvariant() switch
            {
                "hastarget" or "hasnearby" or "has" or "any" => NearbyLivingThingCheckMode.HasTarget,
                "counttargets" or "count" => NearbyLivingThingCheckMode.CountTargets,
                "hastargetwithtrait" or "withtrait" or "trait" => NearbyLivingThingCheckMode.HasTargetWithTrait,
                "hashostiletarget" or "hostile" => NearbyLivingThingCheckMode.HasHostileTarget,
                "hasfriendlytarget" or "friendly" => NearbyLivingThingCheckMode.HasFriendlyTarget,
                "haswildtarget" or "wild" => NearbyLivingThingCheckMode.HasWildTarget,
                _ => NearbyLivingThingCheckMode.HasTarget
            };
        }

        /// <summary>
        /// 解析敌对性过滤模式字符串为 HostileFilterMode 枚举
        /// </summary>
        private static HostileFilterMode ParseHostileMode(string value)
        {
            return value?.ToLowerInvariant() switch
            {
                "any" or "none" => HostileFilterMode.Any,
                "hostileonly" or "hostile" => HostileFilterMode.HostileOnly,
                "nonhostile" or "neutral" => HostileFilterMode.NonHostile,
                "samefactiononly" or "samefaction" or "ally" => HostileFilterMode.SameFactionOnly,
                _ => HostileFilterMode.Any
            };
        }

        #endregion

        private bool EvaluateMultipleCheckers(Pawn pawn)
        {
            // 确保检测器已初始化并缓存
            EnsureCheckersInitialized();

            var checkers = cachedMultiCheckers;
            if (checkers == null || checkers.Length == 0)
                return false;

            using var lease = CreateCheckerContext(pawn);
            var context = lease.Context;

            if (Props.conditionLogic == QING_ConditionLogic.Or)
            {
                foreach (var checker in checkers)
                {
                    if (checker != null && checker.Check(context))
                    {
                        return true;
                    }
                }
                return false;
            }
            else
            {
                foreach (var checker in checkers)
                {
                    if (checker == null || !checker.Check(context))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        // 仅内建的同步检测器借用。检测期间槽位为空，重入时不会改写外层的角色和参数。
        private readonly ref struct CheckerLease(ConditionCheckContext context, bool reusable)
        {
            internal readonly ConditionCheckContext Context = context;
            public void Dispose()
            {
                if (!reusable) return;
                Context.Room = null;
                Context.Map = null;
                Context.Pawn = null;
                Context.Source = null;
                Context.Instigator = null;
                Context.DamageInfo = null;
                Context.ResultDetail = null;
                Context.IsConditionMet = false;
                Context.ExtraData.Clear();
                spareContext = Context;
            }
        }

        private CheckerLease CreateCheckerContext(Pawn pawn)
        {
            var context = usesRegistryChecker ? null : spareContext;
            if (context == null)
                context = new ConditionCheckContext(pawn);
            else
            {
                spareContext = null;
                context.Pawn = pawn;
                context.CurrentTick = GenTicks.TicksGame;
            }
            context.IncludeDetail = false;

            if (Props.checkerParameters != null && Props.checkerParameters.Count > 0)
            {
                foreach (var param in Props.checkerParameters)
                {
                    if (param != null && !string.IsNullOrEmpty(param.key))
                    {
                        context.SetExtraData(param.key, param.value);
                    }
                }
            }

            return new CheckerLease(context, !usesRegistryChecker);
        }

        // ═══════════════════════════════════════════════════════════
        // 过滤条件检查
        // ═══════════════════════════════════════════════════════════

        private bool CheckFilterConditions(Pawn pawn)
        {
            if (Props.requireDrafted && !pawn.Drafted) return false;
            if (Props.requireNotDrafted && pawn.Drafted) return false;
            return true;
        }

        // ═══════════════════════════════════════════════════════════
        // 配置验证和初始化
        // ═══════════════════════════════════════════════════════════

        private void ValidateConfiguration()
        {
            if (Props.triggerType == QING_DynamicTriggerType.None)
            {
                LogUtil.Warning($"[QING DynamicTrigger] triggerType为None，组件将不会触发任何效果 ({GetDebugLabel()})");
            }

            if (Props.effectDurationTicks < 0)
            {
                LogUtil.Warning($"[QING DynamicTrigger] effectDurationTicks不能为负数，已重置为0 ({GetDebugLabel()})");
                Props.effectDurationTicks = 0;
            }
        }

        private void PerformInitialCheck()
        {
            Pawn pawn = parent?.pawn;
            if (pawn == null || pawn.Dead || pawn.Destroyed)
            {
                isActive = false;
                return;
            }

            // 初始条件检测：设置初始的effectEndTime
            try
            {
                if (!CheckFilterConditions(pawn)) return;

                bool conditionMet = EvaluateCondition(pawn);
                if (conditionMet)
                {
                    int currentTick = Find.TickManager.TicksGame;
                    effectEndTime = currentTick + Props.effectDurationTicks;
                    lastTriggerTick = currentTick;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING DynamicTrigger] 初始检测异常 ({GetDebugLabel()}): {ex}");
            }
        }

        private string GetDebugLabel()
        {
            return parent?.def?.defName ?? "Unknown";
        }
    }
}

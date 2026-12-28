using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 简化医疗组件 - 提供自动治疗伤口和重新生长身体部位的功能
    /// 
    /// 使用说明:
    /// 1. 创建HediffDef时，在comps列表中添加该组件
    /// 2. 配置必要的参数，如治疗间隔、治疗量等
    /// 3. 可以根据需要启用或禁用伤口治疗和身体部位再生功能
    /// 
    /// 核心功能:
    /// - 自动治疗伤口：按配置的间隔时间减少伤口严重程度
    /// - 自动处理伤口护理：提高伤口愈合速度
    /// - 重新生长身体部位：缓慢恢复缺失的身体部位
    /// - 健康状态检查：定期检查角色健康状态，优化性能
    /// 
    /// 性能优化:
    /// - 只在角色不健康时执行治疗逻辑
    /// - 使用计时器控制检查和治疗频率
    /// - 按严重程度排序伤口，优先治疗严重伤口
    /// </summary>
    public class HediffComp_QING_SimpleHealing : HediffComp
    {
        [ThreadStatic] private static HashSet<Hediff_Injury> tendingInjuries;

        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_QING_SimpleHealing Props =>
            (HediffCompProperties_QING_SimpleHealing)this.props;

        /// <summary>
        /// 健康检查计时器
        /// </summary>
        private int _healthCheckTimer;

        /// <summary>
        /// 角色是否健康
        /// </summary>
        private bool _isPawnHealthy = false;

        /// <summary>
        /// 治疗伤口计时器
        /// </summary>
        private int _healWoundsTimer;

        /// <summary>
        /// 重新生长身体部位计时器
        /// </summary>
        private int _regrowPartsTimer;

        /// <summary>
        /// 每刻更新 - 执行治疗逻辑
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 健康检查计时器
            _healthCheckTimer++;
            if (_healthCheckTimer >= Props.healthCheckInterval)
            {
                _healthCheckTimer = 0;
                bool wasHealthy = _isPawnHealthy;
                _isPawnHealthy = IsPawnFullyHealthy();

                // 如果从不健康变为健康，可以在这里添加逻辑
                if (!wasHealthy && _isPawnHealthy)
                {
                    // 可选：显示治愈完成的消息
                }
            }

            // 如果角色不健康，执行治疗逻辑
            if (!_isPawnHealthy)
            {
                // 治疗伤口
                if (Props.healWounds)
                {
                    _healWoundsTimer++;
                    if (_healWoundsTimer >= Props.healWoundsInterval)
                    {
                        _healWoundsTimer = 0;
                        TryHealWounds();
                    }
                }

                // 重新生长身体部位
                if (Props.regrowParts)
                {
                    _regrowPartsTimer++;
                    if (_regrowPartsTimer >= Props.regrowPartsInterval)
                    {
                        _regrowPartsTimer = 0;
                        TryRegrowParts();
                    }
                }
            }
        }

        /// <summary>
        /// 受伤后立即护理新伤口（参考Polarisbloc TendPostDamage的事件驱动模式）
        /// 
        /// 设计意图：
        /// - 当Pawn受到伤害时，此方法会被原版自动调用
        /// - 相比轮询检测（每60-250tick检查一次），事件驱动响应更快
        /// - 可以在受伤瞬间就对新伤口进行护理，减少感染风险
        /// 
        /// 工作流程：
        /// 1. 检查是否启用了tendOnDamage配置
        /// 2. 验证Pawn有效性（非死亡、已生成）
        /// 3. 遍历所有Hediff，查找刚产生的新伤口（ageTicks < 5）
        /// 4. 对新伤口进行护理操作
        /// 
        /// 性能说明：
        /// - 只遍历一次hediffSet.hediffs列表
        /// - 使用ageTicks过滤确保只处理新伤口
        /// - 与现有的轮询治疗系统互补，不冲突
        /// 
        /// 参考实现：
        /// Polarisbloc.HediffComp_TendPostDamage.Notify_PawnPostApplyDamage()
        /// </summary>
        public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);

            if (!Props.tendOnDamage || Pawn == null || Pawn.Dead || !Pawn.Spawned) return;

            try
            {
                // Tended 及其补丁可能增删伤口。只处理本次通知开始时已有的伤口。
                Pawn pawn = Pawn;
                var hediffs = pawn.health?.hediffSet?.hediffs;
                if (hediffs == null) return;

                List<Hediff_Injury> pending = null;
                foreach (var hediff in hediffs)
                    if (hediff is Hediff_Injury injury && injury.ageTicks < 5)
                        (pending ??= []).Add(injury);

                if (pending == null) return;
                foreach (var injury in pending)
                {
                    if (pawn.Dead || !pawn.Spawned) break;
                    if (injury.ageTicks >= 5 || pawn.health?.hediffSet?.hediffs?.Contains(injury) != true)
                        continue;

                    // 嵌套伤害可护理新伤，但不能再次进入正在处理的同一伤口。
                    var active = tendingInjuries ??= [];
                    if (!active.Add(injury)) continue;
                    try
                    {
                        if (injury.TendableNow(false))
                            injury.Tended(Props.tendOnDamageQuality, Props.tendOnDamageQuality, 0);
                    }
                    finally
                    {
                        active.Remove(injury);
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_SimpleHealing] 受伤护理时出错: {ex}");
            }
        }

        /// <summary>
        /// 检查角色是否完全健康
        /// </summary>
        private bool IsPawnFullyHealthy()
        {
            foreach (Hediff hediff in Pawn.health.hediffSet.hediffs)
            {
                // 只检查严重程度超过阈值的hediff
                if (hediff.Severity >= Props.minSeverityThreshold)
                {
                    // 检查是否有需要治疗的伤口
                    if (hediff is Hediff_Injury && Props.healWounds && !Props.woundBlacklist.Contains(hediff.def))
                    {
                        return false;
                    }

                    // 检查是否有需要再生的身体部位
                    if (hediff is Hediff_MissingPart && Props.regrowParts)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// 尝试治疗伤口
        /// </summary>
        private void TryHealWounds()
        {
            // 获取可治疗的伤口列表（按严重程度降序排序）
            var healableWounds = GetHealableWounds().ToList();

            foreach (Hediff wound in healableWounds)
            {
                if (wound.Severity > 0f)
                {
                    // 计算治疗量 - 使用对数函数，伤口越严重治疗效果越强，但上限为50%
                    float healAmount = CalculateHealAmount(wound.Severity, Props.healWoundsAmount);
                    wound.Severity = Mathf.Max(wound.Severity - healAmount, 0f);

                    // 如果伤口已治愈，移除它
                    if (wound.Severity <= 0f)
                    {
                        Pawn.health.RemoveHediff(wound);
                    }
                }

                // 处理伤口护理
                if (Props.tendWounds && wound.TendableNow(false))
                {
                    wound.Tended(Props.tendQuality, Props.tendQuality, 0);
                }

                // 如果设置为按顺序治疗，只治疗一个伤口
                if (Props.healWoundsSequential)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// 计算治疗量
        /// </summary>
        private float CalculateHealAmount(float severity, float baseAmount)
        {
            // 使用对数函数计算治疗量，伤口越严重治疗效果越强
            // 计算公式：min(severity * log(max(severity, 1.3), 1.3) * baseAmount, 0.5, baseAmount)
            float logFactor = Mathf.Log(Mathf.Max(severity, 1.3f), 1.3f);
            float calculatedAmount = severity * logFactor * baseAmount;
            return Mathf.Max(Mathf.Min(calculatedAmount, 0.5f), baseAmount);
        }

        /// <summary>
        /// 获取可治疗的伤口列表
        /// </summary>
        private IEnumerable<Hediff> GetHealableWounds()
        {
            return from h in Pawn.health.hediffSet.hediffs
                   where h is Hediff_Injury && h.Severity > 0f
                   where !Props.woundBlacklist.Contains(h.def)
                   orderby h.Severity descending
                   select h;
        }

        /// <summary>
        /// 尝试重新生长缺失的身体部位
        /// </summary>
        private void TryRegrowParts()
        {
            // 获取缺失的身体部位列表
            var missingParts = GetMissingParts().ToList();

            if (missingParts.Count > 0)
            {
                // 只重新生长一个身体部位（优先内部器官，然后是高健康值的部位）
                Hediff_MissingPart missingPart = missingParts[0];

                // 移除缺失部位的hediff
                Pawn.health.RemoveHediff(missingPart);

                // 直接恢复身体部位，不添加再生hediff
                Pawn.health.hediffSet.hediffs.Remove(missingPart);
                Pawn.health.hediffSet.DirtyCache();
            }
        }

        /// <summary>
        /// 获取缺失的身体部位列表
        /// </summary>
        private IEnumerable<Hediff_MissingPart> GetMissingParts()
        {
            return from p in Pawn.health.hediffSet.hediffs.OfType<Hediff_MissingPart>()
                   orderby p.Part.depth == BodyPartDepth.Inside descending, p.Part.def.GetMaxHealth(Pawn) descending
                   select p;
        }

        /// <summary>
        /// 保存/加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref _healthCheckTimer, "_healthCheckTimer", 0);
            Scribe_Values.Look(ref _isPawnHealthy, "_isPawnHealthy", false);
            Scribe_Values.Look(ref _healWoundsTimer, "_healWoundsTimer", 0);
            Scribe_Values.Look(ref _regrowPartsTimer, "_regrowPartsTimer", 0);
        }

        #region 合并支持

        /// <summary>
        /// 同类型Hediff合并时调用
        /// 
        /// 设计意图：
        /// 当同类型的医疗Hediff被重复添加时，
        /// 保持当前状态不变（避免重置健康检查和治疗计时器）
        /// 这样可以确保治疗进度不会丢失
        /// </summary>
        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);
            // 医疗组件保持当前状态，不重置计时器
        }

        #endregion

        #region 标签显示

        /// <summary>
        /// 在健康面板标签旁显示额外信息
        /// 显示当前治疗状态：
        /// - 健康：显示 "✅"
        /// - 治疗中：显示 "🩺" + 正在治疗的伤口数
        /// - 再生中：显示 "🔄" + 正在再生的部位数
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                // 不显示任何标签，避免括号和数字显示
                return null;
            }
        }

        #endregion

        /// <summary>
        /// 获取提示文本 - 显示医疗组件的完整配置信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                var tipParts = new List<string>();

                // 显示伤口治疗信息
                if (Props.healWounds)
                {
                    tipParts.Add("QING_SimpleHealing.HealWoundsTip".Translate(
                        Props.healWoundsInterval.ToStringTicksToPeriod(),
                        (Props.healWoundsAmount * 100f).ToString("F0")));
                    
                    // 显示是否按顺序治疗
                    if (Props.healWoundsSequential)
                    {
                        tipParts.Add("QING_SimpleHealing.SequentialHealing".Translate());
                    }
                }

                // 显示伤口护理信息
                if (Props.tendWounds)
                {
                    tipParts.Add("QING_SimpleHealing.TendWoundsTip".Translate(
                        (Props.tendQuality * 100f).ToString("F0")));
                }

                // 显示受伤时立即护理信息
                if (Props.tendOnDamage)
                {
                    tipParts.Add("QING_SimpleHealing.TendOnDamageTip".Translate(
                        (Props.tendOnDamageQuality * 100f).ToString("F0")));
                }

                // 显示身体部位再生信息
                if (Props.regrowParts)
                {
                    tipParts.Add("QING_SimpleHealing.RegrowPartsTip".Translate(
                        Props.regrowPartsInterval.ToStringTicksToPeriod()));
                }

                // 显示最小严重程度阈值
                if (Props.minSeverityThreshold > 0f)
                {
                    tipParts.Add("QING_SimpleHealing.MinSeverityThreshold".Translate(
                        (Props.minSeverityThreshold * 100f).ToString("F0")));
                }

                return string.Join("\n", tipParts);
            }
        }
    }
}
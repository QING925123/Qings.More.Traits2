using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 临时持续时间组件：让Hediff具有时间限制并自动过期
    /// 
    /// 核心特性：
    /// 1. CompShouldRemove 实现自动过期检测（参考Polarisbloc DestroyPartWhenRemoved）
    /// 2. 多种消失模式支持（即时移除/严重度衰减/阶梯式/暂停后移除）
    /// 3. 倒计时显示和调试信息（参考Polarisbloc DrawPsyfocus的标签显示）
    /// 4. 序列化安全（存档兼容，所有字段都有默认值）
    /// 5. 暂停/继续机制（可选，未征召时暂停）
    /// 6. 内置CompPostMerged支持（改进项4的实现）
    /// 
    /// 使用示例（XML）：
    /// &lt;li Class="QING_Traits.HediffCompProperties_TemporaryDuration"&gt;
    ///   &lt;durationTicks&gt;25000&lt;/durationTicks&gt;  <!-- 约7游戏小时 -->
    ///   &lt;disappearMode&gt;DecaySeverity&lt;/disappearMode&gt;
    ///   &lt;severityDecayRate&gt;0.0005&lt;/severityDecayRate&gt;
    ///   &lt;showCountdownLabel&gt;true&lt;/showCountdownLabel&gt;
    /// &lt;/li&gt;
    /// 
    /// 性能说明：
    /// - 每tick只做简单的整数递减和比较
    /// - 衰减模式每60tick（1秒）才计算一次严重度调整
    /// - UI显示使用缓存格式化字符串
    /// - 适合大量Pawn同时使用的场景
    /// </summary>
    public class HediffComp_TemporaryDuration : HediffComp
    {
        private HediffCompProperties_TemporaryDuration Props => 
            (HediffCompProperties_TemporaryDuration)props;

        #region 内部状态

        /// <summary>剩余时间（tick），到期时为0或负数</summary>
        private int ticksRemaining;

        /// <summary>是否处于暂停状态</summary>
        private bool isPaused = false;

        /// <summary>是否已触发过到期效果（防止重复触发）</summary>
        private bool expireEffectsTriggered = false;

        #endregion

        #region 初始化

        /// <summary>
        /// 组件首次创建时调用
        /// 初始化剩余时间为配置的总时长
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            ticksRemaining = Props.durationTicks;

            // 严重度同步进度：创建时立即设置正确的初始严重度
            if (Props.syncSeverityToProgress && Pawn != null)
            {
                var hediff = Pawn.health.hediffSet.GetFirstHediffOfDef(Def);
                if (hediff != null)
                    hediff.Severity = 1f;
            }
        }

        #endregion

        #region 核心逻辑：自动过期检测

        /// <summary>
        /// 重写此属性以实现自动过期移除
        /// 
        /// 这是 Polarisbloc DestroyPartWhenRemoved 的核心实现方式！
        /// 当此属性返回true时，原版Hediff系统会：
        /// 1. 调用 CompPostPostRemoved() 执行清理逻辑
        /// 2. 从 Pawn.health.hediffSet.hediffs 中移除该Hediff
        /// 
        /// 判断条件：
        /// - 基础条件：先检查原版的移除条件（如严重度为0等）
        /// - 时间条件：durationTicks > 0 且 ticksRemaining <= 0
        /// - 配置条件：removeOnExpire 必须为true
        /// 
        /// 注意事项：
        /// - 此属性每tick都会被检查，应保持高效
        /// - 不要在此方法中执行复杂逻辑
        /// - 如果需要在移除时执行额外操作，请重写 CompPostPostRemoved
        /// </summary>
        public override bool CompShouldRemove
        {
            get
            {
                // 基础条件检查（原版逻辑）
                if (base.CompShouldRemove)
                    return true;

                // 时间未设置则不移除（永久效果）
                if (Props.durationTicks <= 0)
                    return false;

                // 已过期且配置为移除
                return Props.removeOnExpire && ticksRemaining <= 0;
            }
        }

        #endregion

        #region Tick处理系统

        /// <summary>
        /// 每刻更新 - 根据模式更新状态
        /// 
        /// 工作流程：
        /// 1. 基础验证（Pawn有效性）
        /// 2. 暂停检查（如果配置了pauseWhenUndrafted）
        /// 3. 根据消失模式执行对应的更新逻辑
        /// 4. 到期时触发效果（仅触发一次）
        /// 
        /// 各模式详细说明：
        /// 
        /// InstantRemove（即时移除）：
        /// - 简单倒计时，到期后由CompShouldRemove处理移除
        /// - 最少性能开销，只做减法运算
        /// 
        /// DecaySeverity（逐渐衰减）：
        /// - 每秒（60tick）减少一次严重度
        /// - 严重度归零后自然消失
        /// - 适合需要渐进式视觉效果的场景
        /// 
        /// StagedDecay（阶梯衰减）：
        /// - 分4个阶段，每个阶段加速25%
        /// - 制造紧迫感，越到最后消失越快
        /// - 适合需要玩家注意的效果
        /// 
        /// PauseThenRemove（暂停后移除）：
        /// - 前80%时间正常
        /// - 后20%时间开始降低严重度
        /// - 最后移除，给玩家缓冲期
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (Pawn == null || Pawn.Dead) return;

            // 检查暂停条件
            if (Props.pauseWhenUndrafted && !Pawn.Drafted)
                return;

            // 已经到期就不需要再更新了
            if (ticksRemaining <= 0) return;

            // 【严重度同步进度功能 - 提前执行，确保优先级最高】
            // 当启用syncSeverityToProgress时，严重度完全由时间进度和曲线类型控制
            // 必须在各模式衰减逻辑之前执行，避免被severityAdjustment覆盖
            bool severitySynced = false;
            if (Props.syncSeverityToProgress && ticksRemaining > 0)
            {
                float progress = 1f - (float)ticksRemaining / Props.durationTicks;
                float targetSeverity = CalculateSyncSeverity(progress);
                var hediff = Pawn.health.hediffSet.GetFirstHediffOfDef(Def);
                if (hediff != null)
                {
                    hediff.Severity = targetSeverity;
                    severitySynced = true;
                }
            }

            // 根据模式更新状态
            // 注意：当severitySynced=true时，跳过所有修改严重度的逻辑
            switch (Props.disappearMode)
            {
                case DisappearMode.InstantRemove:
                    ticksRemaining--;
                    break;

                case DisappearMode.DecaySeverity:
                    ticksRemaining--;
                    if (!severitySynced && ticksRemaining > 0 && ticksRemaining % 60 == 0)
                        severityAdjustment -= Props.severityDecayRate;
                    break;

                case DisappearMode.StagedDecay:
                    ticksRemaining++;
                    if (!severitySynced)
                        HandleStagedDecay(ref severityAdjustment);
                    break;

                case DisappearMode.PauseThenRemove:
                    ticksRemaining--;
                    if (!severitySynced)
                        HandlePauseThenRemove(ref severityAdjustment);
                    break;
            }

            // 到期触发效果（仅一次）
            if (ticksRemaining <= 0 && !expireEffectsTriggered)
            {
                expireEffectsTriggered = true;
                TriggerExpireEffects();
            }
        }

        /// <summary>
        /// 阶梯式衰减处理
        /// 
        /// 算法说明：
        /// 将总时间分为4个阶段，每阶段衰减速度不同：
        /// - 阶段1（100%-75%）：1x 基础衰减速率
        /// - 阶段2（75%-50%）：2x 基础衰减速率
        /// - 阶段3（50%-25%）：3x 基础衰减速率
        /// - 阶段4（25%-0%）：4x 基础衰减速率
        /// 
        /// 这种设计制造"越来越快"的感觉，
        /// 让玩家在最后时刻感受到紧迫感
        /// </summary>
        private void HandleStagedDecay(ref float severityAdjustment)
        {
            float progress = 1f - (float)ticksRemaining / Props.durationTicks;
            int stage = Mathf.FloorToInt(progress * 4);
            float decayMultiplier = Mathf.Clamp(stage + 1, 1, 4);

            if (ticksRemaining % 60 == 0)
                severityAdjustment -= Props.severityDecayRate * decayMultiplier;
        }

        /// <summary>
        /// 暂停后移除处理
        /// 
        /// 行为说明：
        /// - 前80%时间：正常运作，不修改严重度
        /// - 后20%时间：开始线性降低严重度（每秒降低当前严重度的1%）
        /// - 到期后：由CompShouldRemove负责移除
        /// 
        /// 适用场景：
        /// - 给玩家一个"预警期"
        /// - 效果不会突然消失，而是慢慢减弱
        /// - 适合需要平滑过渡的场景
        /// </summary>
        private void HandlePauseThenRemove(ref float severityAdjustment)
        {
            float progress = 1f - (float)ticksRemaining / Props.durationTicks;

            if (progress >= 0.8f)
            {
                if (ticksRemaining % 60 == 0)
                {
                    var currentHediff = base.Pawn?.health?.hediffSet?.GetFirstHediffOfDef(base.Def);
                    if (currentHediff != null)
                        severityAdjustment -= currentHediff.Severity * 0.01f;
                }
            }
        }

        /// <summary>
        /// 根据曲线类型计算同步目标严重度
        /// 
        /// 入口方法：根据 Props.syncCurveType 分发到对应的曲线计算
        /// 所有曲线的输入输出范围：progress [0.0, 1.0] → severity [1.0, 0.0]
        /// </summary>
        private float CalculateSyncSeverity(float progress)
        {
            return Props.syncCurveType switch
            {
                SeveritySyncCurve.EarlyStrong => CalcCurve_EarlyStrong(progress),
                SeveritySyncCurve.LateStrong => CalcCurve_LateStrong(progress),
                SeveritySyncCurve.Step => CalcCurve_Step(progress),
                _ => CalcCurve_Linear(progress),
            };
        }

        /// <summary>
        /// 线性曲线: severity = 1 - progress
        /// 匀速下降，每10%时间减少0.1严重度
        /// 特点：简单直观，stage切换点与时间百分比完全一一对应
        /// </summary>
        private float CalcCurve_Linear(float progress)
        {
            return Mathf.Clamp01(1f - progress);
        }

        /// <summary>
        /// 前强后弱曲线: severity = (1 - progress)²
        /// 使用二次函数，前期衰减慢（保持高严重度），后期加速骤降
        /// 
        /// 数值特征：
        /// - 进度0%   → 严重度 1.00 （满效果）
        /// - 进度25%  → 严重度 0.56 （仍过半）
        /// - 进度50%  → 严重度 0.25 （已明显减弱）
        /// - 进度75%  → 严重度 0.06 （接近消失）
        /// - 进度100% → 严重度 0.00 （完全消失）
        /// 
        /// 适用场景：护盾充能、持久Buff、前期需要长时间满效果的场景
        /// </summary>
        private float CalcCurve_EarlyStrong(float progress)
        {
            float remaining = 1f - progress;
            return Mathf.Clamp01(remaining * remaining);
        }

        /// <summary>
        /// 前弱后强曲线: severity = 1 - progress²
        /// 使用反向二次函数，前期快速下降，后期趋缓
        /// 
        /// 数值特征：
        /// - 进度0%   → 严重度 1.00 （满效果）
        /// - 进度25%  → 严重度 0.94 （几乎没变）
        /// - 进度50%  → 严重度 0.75 （开始明显减弱）
        /// - 进度75%  → 严重度 0.44 （大幅减弱）
        /// - 进度100% → 严重度 0.00 （完全消失）
        /// 
        /// 注意：与EarlyStrong不同，这个曲线在前期就快速掉落
        /// 适用场景：药效衰退、中毒扩散、前期就需要明显变化的效果
        /// </summary>
        private float CalcCurve_LateStrong(float progress)
        {
            return Mathf.Clamp01(1f - progress * progress);
        }

        /// <summary>
        /// 阶梯式曲线: 分4段恒定值
        /// 每25%时间切换一次严重度等级，产生明确的"关卡感"
        /// 
        /// 分段规则：
        /// - 进度 0%~25%  (含)  → 严重度 1.00  第一阶段：满效果
        /// - 进度 25%~50% (含)  → 严重度 0.75  第二阶段：轻微减弱
        /// - 进度 50%~75% (含)  → 严重度 0.50  第三阶段：半效果
        /// - 进度 75%~100%(含)  → 严重度 0.25  第四阶段：大幅减弱
        /// - 进度 = 100%         → 严重度 0.00  结束：移除
        /// 
        /// 设计意图：
        /// 与StagedDecay模式不同，Step是恒定段而非连续衰减
        /// 每个阶段内严重度不变，只在边界处跳变
        /// 适合需要明确"阶段转换"感觉的效果
        /// </summary>
        private float CalcCurve_Step(float progress)
        {
            if (progress >= 1f) return 0f;
            if (progress >= 0.75f) return 0.25f;
            if (progress >= 0.5f) return 0.5f;
            if (progress >= 0.25f) return 0.75f;
            return 1f;
        }

        #endregion

        #region 到期效果触发

        /// <summary>
        /// 触发到期后的自定义效果
        /// 
        /// 设计意图：
        /// 支持在临时效果结束时施加新的Hediff，
        /// 实现"Buff结束后Debuff"等连锁反应机制
        /// 
        /// 示例场景：
        /// - 战斗狂暴结束后虚弱
        /// - 药物增强结束后成瘾
        /// - 护盾充能完成后获得护盾Hediff
        /// 
        /// 安全措施：
        /// - try-catch包裹所有操作
        /// - 通过expireEffectsTriggered标志防止重复触发
        /// - 对新添加的Hediff也设置TemporaryDuration组件（如果配置了持续时间）
        /// </summary>
        private void TriggerExpireEffects()
        {
            if (Pawn == null || Props.effectsOnExpire == null || Props.effectsOnExpire.Count == 0) return;

            try
            {
                foreach (var config in Props.effectsOnExpire)
                {
                    if (config.hediffDef == null) continue;

                    Hediff newHediff = HediffMaker.MakeHediff(config.hediffDef, Pawn);
                    newHediff.Severity = config.severityToAdd;

                    if (config.durationTicks > 0 && newHediff is HediffWithComps compHediff)
                    {
                        var tempComp = compHediff.TryGetComp<HediffComp_TemporaryDuration>();
                        tempComp?.SetRemainingTime(config.durationTicks);
                    }

                    Pawn.health.AddHediff(newHediff);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_TemporaryDuration] 触发到期效果时出错: {ex}");
            }
        }

        #endregion

        #region 公共接口

        /// <summary>
        /// 设置剩余时间（外部调用）
        /// 
        /// 使用场景：
        /// - 伤害触发器刷新持续时间（StackMode.Refresh）
        /// - 外部事件延长/缩短效果时间
        /// - 调试和测试用途
        /// 
        /// 参数限制：
        /// - 不能超过Props.durationTicks（取最小值）
        /// - 最小值为0（立即到期）
        /// </summary>
        public void SetRemainingTime(int ticks)
        {
            ticksRemaining = Mathf.Clamp(ticks, 0, Props.durationTicks);
        }

        /// <summary>
        /// 获取剩余时间（用于显示和逻辑判断）
        /// </summary>
        public int GetRemainingTicks() => ticksRemaining;

        /// <summary>
        /// 获取进度百分比（0.0-1.0）
        /// 0.0 = 刚开始，1.0 = 即将到期
        /// </summary>
        public float GetProgress() => 
            Props.durationTicks > 0 ? 1f - (float)ticksRemaining / Props.durationTicks : 0f;

        /// <summary>
        /// 暂停计时（不消耗时间）
        /// </summary>
        public void Pause() => isPaused = true;

        /// <summary>
        /// 继续计时（恢复正常倒计时）
        /// </summary>
        public void Resume() => isPaused = false;

        /// <summary>
        /// 是否已到期
        /// </summary>
        public bool IsExpired() => ticksRemaining <= 0;

        /// <summary>
        /// 是否处于暂停状态
        /// </summary>
        public bool IsPaused() => isPaused;

        #endregion

        #region 显示信息

        /// <summary>
        /// 在健康面板标签旁显示额外信息
        /// 
        /// 显示内容：
        /// - 超过1小时：显示 "X.Xh" （如 "2.5h"）
        /// - 超过1分钟：显示 "X.Xm" （如 "30.0m"）
        /// - 其他情况：显示 "XXs" （如 "45s"）
        /// 
        /// 设计参考：
        /// Polarisbloc.DrawPsyfocus.CompLabelInBracketsExtra
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (!Props.showCountdownLabel || ticksRemaining <= 0)
                    return null;

                float remainingSeconds = ticksRemaining / 60f;

                if (remainingSeconds >= 3600)
                    return $"{remainingSeconds / 3600:F1}h";
                else if (remainingSeconds >= 60)
                    return $"{remainingSeconds / 60:F1}m";
                else
                    return $"{remainingSeconds:F0}s";
            }
        }

        /// <summary>
        /// 鼠标悬停时的提示文本
        /// 显示详细的临时效果信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                if (Props == null) return "";

                StringBuilder sb = new();

                sb.AppendLine("QING_TempDuration_Title".Translate());

                float progress = GetProgress();
                string modeName = $"QING_TempMode_{Props.disappearMode}".Translate();
                string statusText = isPaused ? "QING_TempStatus_Paused".Translate() : "QING_TempStatus_Active".Translate();

                sb.AppendLine("QING_TempDuration_Info".Translate(
                    FormatTime(ticksRemaining),
                    progress.ToString("P0"),
                    modeName,
                    statusText
                ));

                if (Props.effectsOnExpire != null && Props.effectsOnExpire.Count > 0)
                {
                    sb.AppendLine("QING_TempDuration_EffectsOnExpire".Translate(Props.effectsOnExpire.Count));
                }

                return sb.ToString().TrimEndNewlines();
            }
        }

        /// <summary>
        /// 开发调试信息（按F9开启调试视图时显示）
        /// </summary>
        public override string CompDebugString()
        {
            StringBuilder sb = new();

            sb.AppendLine($"[QING TempDuration] {base.Def.defName}");
            sb.AppendLine($"  剩余: {ticksRemaining} ticks ({FormatTime(ticksRemaining)})");
            sb.AppendLine($"  进度: {GetProgress():P2}");
            sb.AppendLine($"  模式: {Props.disappearMode}");
            if (Props.syncSeverityToProgress)
            {
                var hediff = Pawn?.health?.hediffSet?.GetFirstHediffOfDef(Def);
                sb.AppendLine($"  同步曲线: {Props.syncCurveType} (严重度: {hediff?.Severity:F3})");
            }
            sb.AppendLine($"  暂停: {isPaused}");
            sb.AppendLine($"  到期效果已触发: {expireEffectsTriggered}");

            return sb.ToString();
        }

        /// <summary>
        /// 格式化时间显示
        /// 将tick数转换为人类可读的时间字符串
        /// </summary>
        private static string FormatTime(int ticks)
        {
            float seconds = ticks / 60f;

            if (seconds >= 3600)
                return $"{seconds / 3600:F1}小时";
            else if (seconds >= 60)
                return $"{seconds / 60:F1}分钟";
            else
                return $"{seconds:F0}秒";
        }

        #endregion

        #region 合并处理（改进项4的核心实现）

        /// <summary>
        /// 同类型Hediff合并时调用
        /// 
        /// 设计意图：
        /// 当同类型的Hediff被添加到同一个Pawn时，
        /// 原版会选择保留其中一个并移除另一个。
        /// 此方法在合并后被调用，用于同步合并后的状态。
        /// 
        /// 默认行为：
        /// 取两个Hediff中剩余时间的最大值
        /// 这样可以避免"重复施加反而时间变短"的问题
        /// 
        /// 参考实现：
        /// Polarisbloc.HediffComp_Disappears.CompPostMerged
        /// </summary>
        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);

            if (other == null) return;

            var otherComp = other.TryGetComp<HediffComp_TemporaryDuration>();
            if (otherComp != null && otherComp.ticksRemaining > ticksRemaining)
            {
                ticksRemaining = otherComp.ticksRemaining;
            }
        }

        #endregion

        #region 序列化

        /// <summary>
        /// 序列化/反序列化数据
        /// 
        /// 存档字段说明：
        /// - QING_TempDur_remaining: 剩余时间（默认为durationTicks，确保旧存档兼容）
        /// - QING_TempDur_paused: 暂停状态（默认false）
        /// - QING_TempDur_expireTriggered: 到期效果触发标记（默认false）
        /// 
        /// 存档安全：
        /// - 所有字段都有合理的默认值
        /// - 即使字段缺失也能正常运行
        /// - 新增字段不影响旧存档加载
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref ticksRemaining, "QING_TempDur_remaining", Props.durationTicks);
            Scribe_Values.Look(ref isPaused, "QING_TempDur_paused", false);
            Scribe_Values.Look(ref expireEffectsTriggered, "QING_TempDur_expireTriggered", false);
        }

        #endregion
    }
}

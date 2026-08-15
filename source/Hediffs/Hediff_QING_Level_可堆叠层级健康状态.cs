using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 需要监听层级变化的 HediffComp 接口
    /// 实现该接口的组件会在层数变化（增加/减少）时收到回调，可用于：
    ///   - 层级衰减计时器（到时 -1 层并重置，升层时重置计时）
    ///   - 层级触发效果（达到指定层级时桥接通用奖励系统触发一次奖励）
    /// </summary>
    public interface IHediffCompLevelChanged
    {
        /// <summary>层级变化回调</summary>
        /// <param name="oldLevel">变化前层数</param>
        /// <param name="newLevel">变化后层数</param>
        void OnLevelChanged(int oldLevel, int newLevel);
    }

    /// <summary>
    /// 通用可堆叠层级健康状态（无身体部位版）
    ///
    /// 【设计意图】
    /// 原版 Hediff_Level（机械师植入体等级）要求 Hediff 必须挂在身体部位上：
    ///   - PostAdd 时 Part 为 null 会打一条 Error 日志
    ///   - ExposeData 读档时 Part 为 null 会把这个 Hediff 直接从身上移除
    /// 本类保留原版 Hediff_Level 的核心机制（整数 level 记录层数 + Severity 同步），
    /// 去掉部位要求，并扩展「层级变化回调」，供所有无部位可堆叠状态使用。
    ///
    /// 【功能】
    ///  - 整数层数记录，健康标签显示「名称xN」（如「战斗印记x3」）
    ///  - stages 的 minSeverity 按 1/2/3... 逐层生效，每层 statOffsets 独立配置
    ///  - 层数变化会通知实现了 IHediffCompLevelChanged 的组件：
    ///      · HediffComp_QING_LevelTimer   —— 配置消失计时器，到时 -1 层并重置
    ///      · HediffComp_QING_LevelTrigger —— 达到指定层级时桥接通用奖励系统触发效果
    ///
    /// 【使用方式】
    ///  - XML 中 hediffClass 填 QING_Traits.Hediff_QING_Level
    ///  - maxSeverity = 最大层数（建议同时设置 minSeverity=0）
    ///  - 任何系统想实现"添加同特性叠层"时，统一调用 AddOrIncrease(pawn, def)
    /// </summary>
    public class Hediff_QING_Level : HediffWithComps
    {
        /// <summary>
        /// 当前层数（整数）。层数降为 0 时自动移除。
        /// </summary>
        public int level = 1;

        /// <summary>
        /// 标签显示：def.label 后紧跟层数（如「战斗印记x3」），
        /// 并附加组件提供的括号信息（如层级衰减剩余时间）。
        /// </summary>
        public override string Label
        {
            get
            {
                string baseLabel = def.label + "x" + level;
                string extra = CompLabelInBracketsAll;
                return extra.NullOrEmpty() ? baseLabel : baseLabel + " (" + extra + ")";
            }
        }

        /// <summary>
        /// 层数降为 0 时自动移除本状态
        /// </summary>
        public override bool ShouldRemove => level <= 0;

        /// <summary>
        /// 每 tick 将 Severity 同步为 level，
        /// 确保 stages 的 minSeverity 判断与 statOffsets 能按层数正确生效。
        /// </summary>
        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            Severity = level;
        }

        /// <summary>
        /// 层数增减（自动限制在 minSeverity ~ maxSeverity 之间）。
        /// 层级变化后会立即同步 Severity，并通知所有实现了 IHediffCompLevelChanged 的组件。
        /// </summary>
        /// <param name="levelOffset">层数变化量（正数叠加，负数削减）</param>
        public void ChangeLevel(int levelOffset)
        {
            if (levelOffset == 0) return;

            int oldLevel = level;
            // 下限至少为 0（0 会触发 ShouldRemove 自动移除）
            float min = Math.Max(def.minSeverity, 0f);
            // 上限：XML 未配置 maxSeverity 时不设上限
            float max = def.maxSeverity > 0f ? def.maxSeverity : float.MaxValue;
            level = (int)Mathf.Clamp(level + levelOffset, min, max);
            if (level == oldLevel) return;

            // 立即同步 Severity，让层级效果马上生效（不必等下一个 TickInterval）
            Severity = level;
            // 通知组件：层级已变化
            NotifyCompLevelChanged(oldLevel, level);
        }

        /// <summary>
        /// 直接设定层数
        /// </summary>
        public void SetLevelTo(int targetLevel)
        {
            if (targetLevel != level)
            {
                ChangeLevel(targetLevel - level);
            }
        }

        /// <summary>
        /// 保存/读取层数
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref level, "level", 1);
        }

        /// <summary>
        /// 【统一叠层入口】
        /// 给指定 Pawn 添加该状态：
        ///   - 若身上还没有 → 添加并设为 amount 层
        ///   - 若已有 → 层数 + amount
        /// 任何系统（物品、能力、战斗效果…）都可以调用它来实现"添加同特性则+1层"。
        /// </summary>
        /// <param name="pawn">目标小人</param>
        /// <param name="def">可堆叠状态定义（hediffClass 必须为本类或其子类）</param>
        /// <param name="amount">每次叠加的层数（默认 1）</param>
        /// <returns>生效后的状态实例；参数非法或失败时返回 null</returns>
        public static Hediff_QING_Level AddOrIncrease(Pawn pawn, HediffDef def, int amount = 1)
        {
            // 防御性空值检查
            if (pawn == null || pawn.health == null || def == null)
            {
                return null;
            }

            // 已有 → 直接叠层
            Hediff_QING_Level existing = pawn.health.hediffSet?.GetFirstHediffOfDef(def) as Hediff_QING_Level;
            if (existing != null)
            {
                existing.ChangeLevel(amount);
                return existing;
            }

            // 没有 → 新建并设为 amount 层
            Hediff_QING_Level hediff = HediffMaker.MakeHediff(def, pawn) as Hediff_QING_Level;
            if (hediff == null)
            {
                return null;
            }
            hediff.SetLevelTo(Math.Max(amount, 1));
            hediff.Severity = hediff.level;
            pawn.health.AddHediff(hediff);
            return hediff;
        }

        /// <summary>
        /// 收集所有组件的括号附加信息（如层级衰减剩余时间），以逗号拼接。
        /// </summary>
        private string CompLabelInBracketsAll
        {
            get
            {
                if (comps == null) return null;
                StringBuilder sb = null;
                foreach (HediffComp comp in comps)
                {
                    string extra = comp.CompLabelInBracketsExtra;
                    if (!extra.NullOrEmpty())
                    {
                        if (sb == null) sb = new StringBuilder();
                        else sb.Append(", ");
                        sb.Append(extra);
                    }
                }
                return sb?.ToString();
            }
        }

        /// <summary>
        /// 通知所有实现了 IHediffCompLevelChanged 的组件：层级已变化。
        /// </summary>
        private void NotifyCompLevelChanged(int oldLevel, int newLevel)
        {
            if (comps == null) return;
            foreach (HediffComp comp in comps)
            {
                if (comp is IHediffCompLevelChanged listener)
                {
                    listener.OnLevelChanged(oldLevel, newLevel);
                }
            }
        }
    }
}

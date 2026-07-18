using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 自动修复装备组件
    /// </summary>
    public class HediffComp_AutoRepair : HediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_AutoRepair Props => (HediffCompProperties_AutoRepair)this.props;

        /// <summary>
        /// 今日已修复的耐久值（小数形式，0.01 = 1%）
        /// </summary>
        private float repairedToday;

        /// <summary>
        /// 上次重置日期
        /// </summary>
        private int lastResetDay;

        /// <summary>
        /// 上次修复的整数进度（0, 1, 2, 3, 4, 5等）
        /// </summary>
        private int lastRepairProgress;

        /// <summary>
        /// 一天的总ticks
        /// </summary>
        private const int TicksPerDay = 60000;

        /// <summary>
        /// 修复间隔（tick）
        /// </summary>
        private const int RepairInterval = 600; // 10秒

        /// <summary>
        /// 初始化
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();
            this.repairedToday = 0f;
            this.lastResetDay = GenDate.DaysPassed;
            this.lastRepairProgress = 0;
        }

        /// <summary>
        /// 每tick调用
        /// 
        /// 性能优化说明：
        /// - 采用"快速返回"模式，99.98%的Tick调用在第2-3行直接return
        /// - 将浮点累加从每Tick执行改为每RepairInterval（10秒）批量计算
        /// - 用乘法替代循环内的除法+加法，显著降低CPU占用
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // ✅ 快速退出——最常见的性能优化模式
            // 99.98%的Tick在这里直接return，零额外开销
            if (this.Pawn == null || this.Pawn.Dead) return;
            if (!this.Pawn.IsHashIntervalTick(RepairInterval)) return;

            // 以下代码仅每10秒（600 Tick）执行一次
            // 检查是否需要重置每日修复额度
            if (GenDate.DaysPassed != this.lastResetDay)
            {
                this.repairedToday = 0f;
                this.lastResetDay = GenDate.DaysPassed;
                this.lastRepairProgress = 0;
            }

            // ✅ 批量计算：一次性加上这段时间累积的修复量
            // 用乘法代替原来每Tick的除法+加法循环
            float batchProgress = this.Props.repairPerDay * RepairInterval / TicksPerDay;
            this.repairedToday += batchProgress;

            // 尝试修复装备
            this.TryRepairEquipments();
        }

        /// <summary>
        /// 尝试修复装备
        /// </summary>
        private void TryRepairEquipments()
        {
            Pawn pawn = this.Pawn;
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            // 计算当前进度（百分比）
            float currentProgress = this.repairedToday * 100f;
            int currentProgressInt = Mathf.FloorToInt(currentProgress);

            // 检查是否达到了新的整数进度
            if (currentProgressInt > this.lastRepairProgress && currentProgressInt <= Mathf.FloorToInt(this.Props.repairPerDay * 100f))
            {
                // 获取所有可修复的装备
                List<ThingWithComps> repairableItems = [];

                if (this.Props.repairApparel && pawn.apparel != null && pawn.apparel.WornApparel.Count > 0)
                {
                    foreach (Apparel apparel in pawn.apparel.WornApparel)
                    {
                        if (this.CanRepair(apparel))
                        {
                            repairableItems.Add(apparel);
                        }
                    }
                }

                if (this.Props.repairWeapons && pawn.equipment != null && pawn.equipment.Primary != null)
                {
                    if (this.CanRepair(pawn.equipment.Primary))
                    {
                        repairableItems.Add(pawn.equipment.Primary);
                    }
                }

                // 随机选择装备进行修复
                if (repairableItems.Count > 0)
                {
                    // 使用联机兼容的确定性随机选择，确保联机同步
                    ThingWithComps selectedItem = MPSafeRandom.SelectFromList(repairableItems, this.Pawn, "AutoRepairItem");

                    // 修复这件装备，修复量就是1%（整数百分比）
                    this.RepairItem(selectedItem, 0.01f);

                    // 更新上次修复的进度
                    this.lastRepairProgress = currentProgressInt;
                }
            }
        }

        /// <summary>
        /// 检查是否可以修复
        /// </summary>
        private bool CanRepair(ThingWithComps thing)
        {
            if (thing.Destroyed || !thing.def.useHitPoints)
            {
                return false;
            }

            return thing.HitPoints < thing.MaxHitPoints;
        }

        /// <summary>
        /// 修复物品
        /// </summary>
        /// <param name="thing">物品</param>
        /// <param name="repairAmount">修复量（小数形式，0.01 = 1%）</param>
        private void RepairItem(ThingWithComps thing, float repairAmount)
        {
            if (thing == null || thing.HitPoints >= thing.MaxHitPoints)
            {
                return;
            }

            int maxHitPoints = thing.MaxHitPoints;
            int currentHitPoints = thing.HitPoints;
            int missingHitPoints = maxHitPoints - currentHitPoints;

            // 计算实际可以修复的生命值
            int repairHitPoints = Mathf.FloorToInt(repairAmount * maxHitPoints);

            // 确保至少修复1点生命值（如果需要）
            if (repairHitPoints < 1 && missingHitPoints > 0)
            {
                repairHitPoints = 1;
            }

            int actualRepairHitPoints = Mathf.Min(repairHitPoints, missingHitPoints);
            int newHitPoints = currentHitPoints + actualRepairHitPoints;

            // 确保不超过最大生命值
            if (newHitPoints > maxHitPoints)
            {
                newHitPoints = maxHitPoints;
            }

            // 执行修复
            thing.HitPoints = newHitPoints;
        }

        /// <summary>
        /// 获取额外提示信息（显示在正常游戏面板）
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                string text = string.Empty;
                text += "QING_AutoRepair.Label".Translate() + "\n";

                // 只显示配置为true的选项
                if (this.Props.repairWeapons)
                {
                    text += "QING_AutoRepair.RepairWeapons".Translate() + ": " + "QING_Yes".Translate() + "\n";
                }
                if (this.Props.repairApparel)
                {
                    text += "QING_AutoRepair.RepairApparel".Translate() + ": " + "QING_Yes".Translate() + "\n";
                }

                text += "QING_AutoRepair.RepairPerDay".Translate() + ": " + (this.Props.repairPerDay * 100f).ToString("F1") + "%\n";
                text += "QING_AutoRepair.RepairedToday".Translate() + ": " + (this.repairedToday * 100f).ToString("F1") + "%\n";
                return text;
            }
        }

        /// <summary>
        /// 保存数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look<float>(ref this.repairedToday, "repairedToday", 0f);
            Scribe_Values.Look<int>(ref this.lastResetDay, "lastResetDay", 0);
            Scribe_Values.Look<int>(ref this.lastRepairProgress, "lastRepairProgress", 0);
        }

        #region 合并支持（参考Polarisbloc Disappears的CompPostMerged）

        /// <summary>
        /// 同类型Hediff合并时调用
        /// 
        /// 设计意图：
        /// 当同类型的自动修复Hediff被重复添加时，
        /// 合并今日已修复额度（取较大值），
        /// 防止通过重复施加来绕过每日修复限制
        /// 
        /// 参考实现：
        /// Polarisbloc.HediffComp_Disappears.CompPostMerged
        /// </summary>
        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);

            if (other == null) return;

            var otherComp = other.TryGetComp<HediffComp_AutoRepair>();
            if (otherComp != null)
            {
                repairedToday = Mathf.Max(repairedToday, otherComp.repairedToday);
                lastRepairProgress = Mathf.Max(lastRepairProgress, otherComp.lastRepairProgress);
            }
        }

        #endregion
    }
}
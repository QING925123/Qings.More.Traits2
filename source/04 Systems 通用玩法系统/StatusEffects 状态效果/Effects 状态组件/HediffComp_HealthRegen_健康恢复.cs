using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 健康恢复组件属性
    /// </summary>
    public class HediffCompProperties_HealthRegen : HediffCompProperties
    {
        /// <summary>
        /// 恢复速率：每100帧恢复的基础值
        /// </summary>
        public float regenRate = 0.01f;

        /// <summary>
        /// 检查间隔（帧数）
        /// </summary>
        public int checkInterval = 100;

        /// <summary>
        /// 恢复值配置列表
        /// </summary>
        public List<RegenValueConfig> regenValues = [];

        /// <summary>
        /// 构造函数
        /// </summary>
        public HediffCompProperties_HealthRegen()
        {
            compClass = typeof(HediffComp_HealthRegen);
        }
    }

    /// <summary>
    /// 恢复值配置
    /// </summary>
    public class RegenValueConfig
    {
        /// <summary>
        /// 值类型：Food, Rest, Comfort, Mood, Joy, Beauty
        /// </summary>
        public string valueType = "Food";

        /// <summary>
        /// 恢复量
        /// </summary>
        public float regenAmount = 0.01f;

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool enabled = true;
    }

    /// <summary>
    /// 健康恢复组件 - 提供自动恢复各种生命需求的功能
    /// </summary>
    public class HediffComp_HealthRegen : HediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_HealthRegen Props =>
            (HediffCompProperties_HealthRegen)this.props;

        /// <summary>
        /// 恢复计时器
        /// </summary>
        private int _regenTimer;

        /// <summary>
        /// 每刻更新 - 执行恢复逻辑
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 使用IsHashIntervalTick进行间隔检查，性能更优
            if (Pawn.IsHashIntervalTick(Props.checkInterval))
            {
                PerformRegen();
            }
        }

        /// <summary>
        /// 执行恢复逻辑
        /// </summary>
        private void PerformRegen()
        {
            if (Pawn == null || Pawn.Dead || Pawn.Map == null)
            {
                return;
            }

            // 遍历所有恢复值配置
            foreach (var config in Props.regenValues)
            {
                if (!config.enabled)
                {
                    continue;
                }

                // 根据值类型执行恢复
                switch (config.valueType)
                {
                    case "Food":
                        RegenFood(config.regenAmount);
                        break;
                    case "Rest":
                        RegenRest(config.regenAmount);
                        break;
                    case "Comfort":
                        RegenComfort(config.regenAmount);
                        break;
                    case "Mood":
                        RegenMood(config.regenAmount);
                        break;
                    case "Joy":
                        RegenJoy(config.regenAmount);
                        break;
                    case "Beauty":
                        RegenBeauty(config.regenAmount);
                        break;
                    case "Outdoors":
                        RegenOutdoors(config.regenAmount);
                        break;
                    case "Indoors":
                        RegenIndoors(config.regenAmount);
                        break;
                    case "MechEnergy":
                        RegenMechEnergy(config.regenAmount);
                        break;
                }
            }
        }

        /// <summary>
        /// 恢复食物
        /// </summary>
        private void RegenFood(float amount)
        {
            if (Pawn.needs != null && Pawn.needs.food != null)
            {
                // 计算实际恢复量：regenAmount × regenRate × checkInterval / 60
                float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                float newLevel = Pawn.needs.food.CurLevel + regenAmount;
                // 上限检查，不会超过需求的最大值
                Pawn.needs.food.CurLevel = Mathf.Min(newLevel, Pawn.needs.food.MaxLevel);
            }
        }

        /// <summary>
        /// 恢复休息
        /// </summary>
        private void RegenRest(float amount)
        {
            if (Pawn.needs != null && Pawn.needs.rest != null)
            {
                // 计算实际恢复量
                float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                float newLevel = Pawn.needs.rest.CurLevel + regenAmount;
                // 上限检查
                Pawn.needs.rest.CurLevel = Mathf.Min(newLevel, Pawn.needs.rest.MaxLevel);
            }
        }

        /// <summary>
        /// 恢复舒适度
        /// </summary>
        private void RegenComfort(float amount)
        {
            if (Pawn.needs != null && Pawn.needs.TryGetNeed<Need_Comfort>() != null)
            {
                // 计算实际恢复量
                float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                var comfortNeed = Pawn.needs.TryGetNeed<Need_Comfort>();
                float newLevel = comfortNeed.CurLevel + regenAmount;
                // 上限检查
                comfortNeed.CurLevel = Mathf.Min(newLevel, comfortNeed.MaxLevel);
            }
        }

        /// <summary>
        /// 恢复心情
        /// </summary>
        private void RegenMood(float amount)
        {
            if (Pawn.needs != null && Pawn.needs.mood != null)
            {
                // 计算实际恢复量，心情值范围是0-100
                float regenAmount = amount * Props.regenRate * 100f * Props.checkInterval / 60f;
                float newLevel = Pawn.needs.mood.CurLevel + regenAmount;
                // 上限检查
                Pawn.needs.mood.CurLevel = Mathf.Min(newLevel, Pawn.needs.mood.MaxLevel);
            }
        }

        /// <summary>
        /// 恢复娱乐
        /// </summary>
        private void RegenJoy(float amount)
        {
            if (Pawn.needs != null && Pawn.needs.TryGetNeed<Need_Joy>() != null)
            {
                // 计算实际恢复量
                float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                var joyNeed = Pawn.needs.TryGetNeed<Need_Joy>();
                float newLevel = joyNeed.CurLevel + regenAmount;
                // 上限检查
                joyNeed.CurLevel = Mathf.Min(newLevel, joyNeed.MaxLevel);
            }
        }

        /// <summary>
        /// 恢复美感（环境美感）
        /// </summary>
        private void RegenBeauty(float amount)
        {
            if (Pawn.needs != null)
            {
                Need_Beauty need = Pawn.needs.TryGetNeed<Need_Beauty>();
                if (need != null)
                {
                    float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                    float newLevel = Mathf.Min(need.CurLevel + regenAmount, need.MaxLevel);
                    if (newLevel > need.CurLevel)
                    {
                        need.CurLevel = newLevel;
                    }
                }
            }
        }

        /// <summary>
        /// 恢复户外需求
        /// </summary>
        private void RegenOutdoors(float amount)
        {
            if (Pawn.needs != null)
            {
                Need_Outdoors need = Pawn.needs.TryGetNeed<Need_Outdoors>();
                if (need != null)
                {
                    float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                    float newLevel = Mathf.Min(need.CurLevel + regenAmount, need.MaxLevel);
                    if (newLevel > need.CurLevel)
                    {
                        need.CurLevel = newLevel;
                    }
                }
            }
        }

        /// <summary>
        /// 恢复室内需求
        /// </summary>
        private void RegenIndoors(float amount)
        {
            if (Pawn.needs != null)
            {
                Need_Indoors need = Pawn.needs.TryGetNeed<Need_Indoors>();
                if (need != null)
                {
                    float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                    float newLevel = Mathf.Min(need.CurLevel + regenAmount, need.MaxLevel);
                    if (newLevel > need.CurLevel)
                    {
                        need.CurLevel = newLevel;
                    }
                }
            }
        }

        /// <summary>
        /// 恢复机械能量
        /// </summary>
        private void RegenMechEnergy(float amount)
        {
            if (Pawn.needs != null)
            {
                Need_MechEnergy need = Pawn.needs.TryGetNeed<Need_MechEnergy>();
                if (need != null)
                {
                    float regenAmount = amount * Props.regenRate * Props.checkInterval / 60f;
                    float newLevel = Mathf.Min(need.CurLevel + regenAmount, need.MaxLevel);
                    if (newLevel > need.CurLevel)
                    {
                        need.CurLevel = newLevel;
                    }
                }
            }
        }

        /// <summary>
        /// 保存/加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref _regenTimer, "_regenTimer", 0);
        }

        #region 合并支持

        /// <summary>
        /// 同类型Hediff合并时调用
        /// 
        /// 设计意图：
        /// 当同类型的恢复Hediff被重复添加时，
        /// 保持当前状态不变（避免重置计时器）
        /// 如果未来需要特殊逻辑可在此扩展
        /// </summary>
        public override void CompPostMerged(Hediff other)
        {
            base.CompPostMerged(other);
            // 健康恢复组件通常不需要特殊合并行为
            // 保留此方法以备将来扩展
        }

        #endregion

        /// <summary>
        /// 获取提示文本
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                string tip = "";

                // 显示恢复信息
                tip += "QING_HealthRegen_RecoveryTip".Translate() + "\n";
                
                foreach (var config in Props.regenValues)
                {
                    if (config.enabled)
                    {
                        string valueTypeName = GetValueTypeName(config.valueType);
                        tip += $"• {valueTypeName}: +{config.regenAmount * Props.regenRate * 3600} / {"QING_HealthRegen_Hour".Translate()}\n";
                    }
                }

                return tip;
            }
        }

        /// <summary>
        /// 获取值类型的名称（使用翻译键）
        /// </summary>
        private string GetValueTypeName(string valueType)
        {
            return valueType switch
            {
                "Food" => (string)"QING_HealthRegen_ValueType_Food".Translate(),
                "Rest" => (string)"QING_HealthRegen_ValueType_Rest".Translate(),
                "Comfort" => (string)"QING_HealthRegen_ValueType_Comfort".Translate(),
                "Mood" => (string)"QING_HealthRegen_ValueType_Mood".Translate(),
                "Joy" => (string)"QING_HealthRegen_ValueType_Joy".Translate(),
                "Beauty" => (string)"QING_HealthRegen_ValueType_Beauty".Translate(),
                "Outdoors" => (string)"QING_HealthRegen_ValueType_Outdoors".Translate(),
                "Indoors" => (string)"QING_HealthRegen_ValueType_Indoors".Translate(),
                "MechEnergy" => (string)"QING_HealthRegen_ValueType_MechEnergy".Translate(),
                _ => valueType,
            };
        }
    }
}
using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    // 资源恢复组件的属性类
    public class HediffCompProperties_QING_ResourceRegen : HediffCompProperties
    {
        // 构造函数
        public HediffCompProperties_QING_ResourceRegen()
        {
            this.compClass = typeof(HediffComp_QING_ResourceRegen);
        }

        // 资源类型（food, rest, joy, comfort, outdoors, indoors, beauty, mechenergy）
        public string resourceType = "food";
        
        // 每秒恢复量（注意：1秒 = 60 tick）
        public float regenPerSecond = 0.01f;
        
        // 检查间隔（tick）
        public int checkInterval = 120;
    }

    // 资源恢复组件
    public class HediffComp_QING_ResourceRegen : HediffComp
    {
        // 获取属性
        public HediffCompProperties_QING_ResourceRegen Props
        {
            get
            {
                return (HediffCompProperties_QING_ResourceRegen)this.props;
            }
        }

        // 组件每tick更新
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);
            
            // 按照设定的间隔检查
            if (base.Pawn.IsHashIntervalTick(Props.checkInterval) && IsPawnValid())
            {
                // 根据资源类型恢复
                switch (Props.resourceType.ToLower())
                {
                    case "food":
                        RegenNeed<Need_Food>();
                        break;
                    case "rest":
                        RegenNeed<Need_Rest>();
                        break;
                    case "joy":
                        RegenNeed<Need_Joy>();
                        break;
                    case "comfort":
                        RegenNeed<Need_Comfort>();
                        break;
                    case "outdoors":
                        RegenNeed<Need_Outdoors>();
                        break;
                    case "indoors":
                        RegenNeed<Need_Indoors>();
                        break;
                    case "beauty":
                        RegenNeed<Need_Beauty>();
                        break;
                    case "mechenergy":
                        RegenMechEnergy();
                        break;
                }
            }
        }

        // 恢复通用需求
        private void RegenNeed<T>() where T : Need
        {
            T need = base.Pawn.needs.TryGetNeed<T>();
            if (need != null)
            {
                float regenAmount = Props.regenPerSecond * Props.checkInterval / 60f;
                float newLevel = Mathf.Min(need.CurLevel + regenAmount, need.MaxLevel);
                if (newLevel > need.CurLevel)
                {
                    need.CurLevel = newLevel;
                }
            }
        }

        // 恢复机械能量（特殊处理）
        private void RegenMechEnergy()
        {
            Need_MechEnergy need = base.Pawn.needs.TryGetNeed<Need_MechEnergy>();
            if (need != null)
            {
                float regenAmount = Props.regenPerSecond * Props.checkInterval / 60f;
                float newLevel = Mathf.Min(need.CurLevel + regenAmount, need.MaxLevel);
                if (newLevel > need.CurLevel)
                {
                    need.CurLevel = newLevel;
                }
            }
        }

        // 检查pawn是否有效
        private bool IsPawnValid()
        {
            return !base.Pawn.Dead && base.Pawn.Spawned;
        }

        // 重写CompTipStringExtra方法，在健康状态面板显示信息
        public override string CompTipStringExtra
        {
            get
            {
                string result = base.CompTipStringExtra;
                
                // 获取资源类型的本地化名称
                string resourceName = GetResourceTypeName(Props.resourceType);
                
                // 计算每秒恢复百分比
                float regenPercentPerSecond = Props.regenPerSecond * 100f;
                
                // 添加恢复信息
                result += "\n" + "QING_ResourceRegen_Tip".Translate(
                    resourceName, 
                    regenPercentPerSecond.ToString("F2"),
                    Props.checkInterval.ToString()
                );
                
                return result;
            }
        }

        // 获取资源类型的本地化名称
        private string GetResourceTypeName(string resourceType)
        {
            switch (resourceType.ToLower())
            {
                case "food":
                    return "QING_ResourceType_Food".Translate();
                case "rest":
                    return "QING_ResourceType_Rest".Translate();
                case "joy":
                    return "QING_ResourceType_Joy".Translate();
                case "comfort":
                    return "QING_ResourceType_Comfort".Translate();
                case "outdoors":
                    return "QING_ResourceType_Outdoors".Translate();
                case "indoors":
                    return "QING_ResourceType_Indoors".Translate();
                case "beauty":
                    return "QING_ResourceType_Beauty".Translate();
                case "mechenergy":
                    return "QING_ResourceType_MechEnergy".Translate();
                default:
                    return resourceType;
            }
        }
    }
}

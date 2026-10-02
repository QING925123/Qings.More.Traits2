using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 持有者因子统计部件
    /// 用于将角色身上的属性因子应用到武器或其他装备上
    /// 
    /// 功能说明：
    /// 1. 从角色特性中读取属性因子（如射程倍率、穿甲倍率等）
    /// 2. 将这些因子应用到角色使用的武器或装备上
    /// 3. 在属性面板中显示因子来源（哪个特性提供了加成）
    /// 
    /// 使用方式：
    /// 在XML的StatDef中配置statFactors，然后通过此StatPart自动应用
    /// </summary>
    public class StatPart_FactorFromHolder : StatPart
    {
        /// <summary>
        /// 要应用的属性定义
        /// 在XML中通过statDef字段配置
        /// </summary>
        public StatDef statDef;

        /// <summary>
        /// 转换属性值
        /// 将持有者（角色）的属性因子应用到目标属性上
        /// </summary>
        /// <param name="req">属性请求，包含要计算属性的对象</param>
        /// <param name="val">当前属性值，会被修改</param>
        public override void TransformValue(StatRequest req, ref float val)
        {
            // 自引用保险：万一某个 StatDef 误把本 StatPart 挂到了 statDef 自己身上，
            // pawn.GetStatValue(statDef) 会再次回到这里形成无限递归（栈溢出崩溃）。
            // 原版的 StatPart 基类提供 parentStat 字段记录"当前挂在哪个 StatDef 上"，
            // 这里据此直接短路，配置错误时最多是因子不生效，而不是崩游戏。
            if (parentStat != null && parentStat == statDef)
                return;

            Pawn pawn = GetPawnFromRequest(req);
            if (pawn == null) return;

            // 将角色的属性因子值乘到当前属性上
            val *= pawn.GetStatValue(statDef, true, -1);
        }

        /// <summary>
        /// 生成属性面板中的解释文本
        /// 显示哪个特性提供了这个属性加成
        /// </summary>
        /// <param name="req">属性请求</param>
        /// <returns>解释文本，如果没有加成则返回null</returns>
        public override string ExplanationPart(StatRequest req)
        {
            Pawn pawn = GetPawnFromRequest(req);
            if (pawn == null) return null;

            float factor = pawn.GetStatValue(statDef, true, -1);
            // 如果因子为1（无变化），不显示
            if (factor == 1f) return null;

            // 遍历角色的所有特性，查找提供此属性加成的特性
            foreach (var trait in pawn.story.traits.allTraits)
            {
                foreach (var degreeData in trait.def.degreeDatas)
                {
                    if (degreeData.statFactors != null)
                    {
                        foreach (var statModifier in degreeData.statFactors)
                        {
                            if (statModifier.stat == statDef && statModifier.value != 1f)
                            {
                                // 显示特性名称和加成值
                                // 使用"x"前缀表示乘算
                                return $"{trait.LabelCap}：x{statModifier.value.ToStringPercent()}";
                            }
                        }
                    }
                }
            }

            // 如果没有找到具体特性，使用默认显示
            return "QING_StatsReport_FactorFromHolder".Translate(factor.ToStringPercent());
        }

        /// <summary>
        /// 从属性请求中获取角色
        /// 支持多种情况：直接是角色、通过装备获取持有者
        /// </summary>
        /// <param name="req">属性请求</param>
        /// <returns>角色对象，如果无法获取则返回null</returns>
        private Pawn GetPawnFromRequest(StatRequest req)
        {
            // 情况1：直接是角色
            if (req.Pawn != null)
                return req.Pawn;

            // 情况2：请求的对象是角色
            if (req.Thing is Pawn pawnFromThing)
                return pawnFromThing;

            // 情况3：通过装备追踪持有者
            if (req.Thing is ThingWithComps thingWithComps)
            {
                CompEquippable compEquippable = thingWithComps.TryGetComp<CompEquippable>();
                if (compEquippable?.parent?.ParentHolder is Pawn_EquipmentTracker equipmentTracker)
                {
                    return equipmentTracker.pawn;
                }
            }

            return null;
        }
    }
}

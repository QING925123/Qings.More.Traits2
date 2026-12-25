using System.Text;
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
        /// 兜底说明键（可选，XML 字段名 explanationKey）
        ///
        /// 用途：当因子来自「特性档位数据之外」的途径——Hediff 动态计算、
        /// ModExtension、或代码里直接 SetStatValue——遍历特性档位找不到提供者时，
        /// 用这个键生成面板文本，让玩家仍能看懂这条加成是什么。
        /// 占位符 {0} = 从持有者身上读到的实际因子百分比（如 120%）。
        ///
        /// 不配置则退回默认的 QING_StatsReport_FactorFromHolder。
        /// </summary>
        public string explanationKey;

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
        ///
        /// 优先级：
        ///   ① 遍历角色【当前档位】的特性数据，列出所有提供者（多来源用 "; " 串联）；
        ///   ② 查不到来源时用 XML 配的 explanationKey（占位符 = 实际因子）；
        ///   ③ 都没有则退回默认文案。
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

            // 只在【当前档位】里找：CurrentData 是该特性实际生效的档位数据。
            // 原实现遍历 def.degreeDatas 全部档位，会把未生效档位的数值也扫进来，
            // 导致「当前是 1 档却显示 3 档数值」这类错标，且结果顺序取决于 XML 书写顺序。
            StringBuilder sb = null;
            foreach (Trait trait in pawn.story.traits.allTraits)
            {
                if (trait == null || trait.Suppressed) continue;
                TraitDegreeData data = trait.CurrentData;
                if (data?.statFactors == null) continue;

                for (int i = 0; i < data.statFactors.Count; i++)
                {
                    StatModifier modifier = data.statFactors[i];
                    if (modifier.stat != statDef || modifier.value == 1f) continue;

                    sb ??= new StringBuilder();
                    if (sb.Length > 0) sb.Append("; ");
                    // 1.7 的 Def.LabelCap 是 TaggedString，显式 ToString() 保留富文本标签
                    sb.Append(trait.LabelCap.ToString())
                      .Append(": x")
                      .Append(modifier.value.ToStringPercent());
                }
            }

            if (sb != null) return sb.ToString();

            // 兜底：加成来自 Hediff / ModExtension / 代码写入，特性档位里查不到来源
            if (!string.IsNullOrEmpty(explanationKey))
                return explanationKey.Translate(factor.ToStringPercent()).ToString();

            return "QING_StatsReport_FactorFromHolder".Translate(factor.ToStringPercent()).ToString();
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

            // 情况3：穿戴类装备（护盾腰带、跳跃背包等）挂在角色的服装追踪器上
            // 护盾与跳跃属性都读取装备自身数值，必须从这里找到穿戴者才能取到特性因子
            if (req.Thing?.ParentHolder is Pawn_ApparelTracker apparelTracker)
                return apparelTracker.pawn;

            // 情况4：通过装备追踪持有者（手持武器）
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

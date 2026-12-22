using System.Text;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 持有者偏移统计部件
    /// 用于将角色身上的属性偏移值应用到武器或其他装备上
    ///
    /// 与 <see cref="StatPart_FactorFromHolder"/> 的区别：
    /// 因子做乘法，本部件做加法；两者可以同时挂在一个 StatDef 上，
    /// 计算顺序由 XML 中的 parts 顺序决定。
    ///
    /// 使用方式：
    /// 在 XML 的 StatDef/parts 中配置：
    ///   &lt;li Class="QING_Traits.StatPart_OffsetFromHolder"&gt;
    ///     &lt;statDef&gt;QING_XXXOffset&lt;/statDef&gt;
    ///   &lt;/li&gt;
    /// </summary>
    public class StatPart_OffsetFromHolder : StatPart
    {
        /// <summary>
        /// 要读取的属性定义
        /// 在 XML 中通过 statDef 字段配置
        /// </summary>
        public StatDef statDef;

        /// <summary>
        /// 兜底说明键（可选，XML 字段名 explanationKey）
        ///
        /// 用途：当偏移来自「特性档位数据之外」的途径——Hediff 动态计算、
        /// ModExtension、或代码里直接 SetStatValue——遍历特性档位找不到提供者时，
        /// 用这个键生成面板文本，让玩家仍能看懂这条加成是什么。
        /// 占位符 {0} = 从持有者身上读到的实际偏移值（如 +2）。
        ///
        /// 不配置则退回默认的 QING_StatsReport_OffsetFromHolder。
        /// </summary>
        public string explanationKey;

        /// <summary>
        /// 转换属性值
        /// 将持有者（角色）的属性偏移值加到目标属性上
        /// </summary>
        /// <param name="req">属性请求，包含要计算属性的对象</param>
        /// <param name="val">当前属性值，会被修改</param>
        public override void TransformValue(StatRequest req, ref float val)
        {
            // 自引用保险：误把本 StatPart 挂到 statDef 自己身上时会无限递归，
            // 这里直接短路，配置错误最多是偏移不生效，而不是栈溢出崩游戏。
            if (parentStat != null && parentStat == statDef)
                return;

            Pawn pawn = GetPawnFromRequest(req);
            if (pawn == null) return;

            // 将角色的属性偏移值加到当前属性上
            val += pawn.GetStatValue(statDef, true, -1);
        }

        /// <summary>
        /// 生成属性面板中的解释文本
        /// 显示哪个特性提供了这个偏移加成
        ///
        /// 优先级：
        ///   ① 遍历角色【当前档位】的特性数据，列出所有提供者（多来源用 "; " 串联）；
        ///   ② 查不到来源时用 XML 配的 explanationKey（占位符 = 实际偏移）；
        ///   ③ 都没有则退回默认文案。
        /// </summary>
        /// <param name="req">属性请求</param>
        /// <returns>解释文本，没有偏移时返回 null</returns>
        public override string ExplanationPart(StatRequest req)
        {
            Pawn pawn = GetPawnFromRequest(req);
            if (pawn == null) return null;

            float offset = pawn.GetStatValue(statDef, true, -1);
            // 偏移为 0（无变化）时不显示
            if (offset == 0f) return null;

            // 只在【当前档位】里找：CurrentData 是该特性实际生效的档位数据。
            // 原实现遍历 def.degreeDatas 全部档位，会把未生效档位的数值也扫进来，
            // 导致「当前是 1 档却显示 3 档数值」这类错标，且结果顺序取决于 XML 书写顺序。
            StringBuilder sb = null;
            foreach (Trait trait in pawn.story.traits.allTraits)
            {
                if (trait == null || trait.Suppressed) continue;
                TraitDegreeData data = trait.CurrentData;
                if (data?.statOffsets == null) continue;

                for (int i = 0; i < data.statOffsets.Count; i++)
                {
                    StatModifier modifier = data.statOffsets[i];
                    // 只显示当前目标属性对应的条目
                    if (modifier.stat != statDef || modifier.value == 0f) continue;

                    sb ??= new StringBuilder();
                    if (sb.Length > 0) sb.Append("; ");
                    // 1.7 的 Def.LabelCap 是 TaggedString，显式 ToString() 保留富文本标签
                    // "0.##" 加正负号，与面板其他偏移条目的书写习惯一致
                    sb.Append(trait.LabelCap.ToString())
                      .Append(": ")
                      .Append(modifier.value.ToString("+0.##;-0.##"));
                }
            }

            if (sb != null) return sb.ToString();

            // 兜底：偏移来自 Hediff / ModExtension / 代码写入，特性档位里查不到来源
            if (!string.IsNullOrEmpty(explanationKey))
                return explanationKey.Translate(offset.ToString("+0.##;-0.##")).ToString();

            return "QING_StatsReport_OffsetFromHolder".Translate(offset.ToString("+0.##;-0.##")).ToString();
        }

        /// <summary>
        /// 从属性请求中获取角色
        /// 支持：直接是角色、手持装备、穿戴装备
        /// </summary>
        /// <param name="req">属性请求</param>
        /// <returns>角色对象，无法获取时返回 null</returns>
        private Pawn GetPawnFromRequest(StatRequest req)
        {
            // 情况1：直接是角色
            if (req.Pawn != null)
                return req.Pawn;

            // 情况2：请求的对象是角色
            if (req.Thing is Pawn pawnFromThing)
                return pawnFromThing;

            // 情况3：穿戴类装备（护盾腰带、跳跃背包等）
            if (req.Thing?.ParentHolder is Pawn_ApparelTracker apparelTracker)
                return apparelTracker.pawn;

            // 情况4：手持装备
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

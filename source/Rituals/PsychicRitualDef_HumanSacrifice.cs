using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace QING_Traits
{
    /// <summary>
    /// 献祭仪典 - 心灵仪式定义类
    ///
    /// 继承自 Anomaly DLC 的 PsychicRitualDef_InvocationCircle
    /// 通过 CreateToils() 添加自定义的献祭效果 Toil
    ///
    /// XML配置项：
    /// - targetRole: 被献祭者的角色定义
    /// - requiredOffering: 需要消耗的活铁数量
    /// - cooldownHours: 冷却时间
    /// </summary>
    public class PsychicRitualDef_HumanSacrifice : PsychicRitualDef_InvocationCircle
    {
        // 注意：targetRole 由基类 PsychicRitualDef_InvocationCircle 提供
        // 无需重新声明，XML中的 <targetRole> 会自动映射到基类字段

        public override List<PsychicRitualToil> CreateToils(PsychicRitual psychicRitual, PsychicRitualGraph graph)
        {
            // 调用基类创建默认Toils（吟唱、等待等）
            List<PsychicRitualToil> list = base.CreateToils(psychicRitual, graph);

            // 添加自定义的献祭效果Toil
            list.Add(new PsychicRitualToil_HumanSacrifice(InvokerRole, targetRole));

            return list;
        }

        public override TaggedString OutcomeDescription(FloatRange qualityRange, string qualityNumber, PsychicRitualRoleAssignments assignments)
        {
            // 返回结果描述（质量相关）
            return outcomeDescription.Formatted(qualityNumber);
        }
    }
}

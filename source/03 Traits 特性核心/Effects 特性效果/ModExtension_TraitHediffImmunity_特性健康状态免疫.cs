using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 特性健康状态免疫扩展：允许在 XML 中配置特性对特定健康状态的免疫
    /// 通过 <modExtensions> 方式配置，与其他特性扩展保持统一风格
    /// </summary>
    public class TraitHediffImmunityExtension : DefModExtension
    {
        /// <summary>
        /// 免疫的健康状态定义列表
        /// 在XML中配置，当角色获得此特性时免疫这些健康状态
        /// </summary>
        public List<HediffDef> immuneHediffs = [];

        /// <summary>
        /// 免疫时是否显示通知
        /// true = 显示通知（默认）
        /// false = 不显示通知
        /// </summary>
        public bool showImmunityNotification = true;

        /// <summary>
        /// 自定义免疫通知消息（翻译key）
        /// 为空则使用默认消息
        /// 支持占位符：{PAWN} - 角色名称
        /// </summary>
        public string customImmunityMessage;

        /// <summary>
        /// 自定义免疫通知消息（直接文本）
        /// 优先级高于 customImmunityMessage
        /// 支持占位符：{PAWN} - 角色名称
        /// </summary>
        public string customImmunityMessageText;

        /// <summary>
        /// 检查是否免疫指定的健康状态
        /// </summary>
        /// <param name="hediffDef">要检查的健康状态定义</param>
        /// <returns>是否免疫</returns>
        public bool IsImmuneTo(HediffDef hediffDef)
        {
            return hediffDef != null && immuneHediffs.Contains(hediffDef);
        }
    }
}

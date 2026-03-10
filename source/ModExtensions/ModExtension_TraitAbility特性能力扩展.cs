using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 特性技能扩展：允许在 XML 中配置特性绑定的技能
    /// 简化版：仅提供一个技能列表，对特性所有等级生效
    /// </summary>
    public class TraitAbilityExtension : DefModExtension
    {
        /// <summary>
        /// 特性绑定的技能列表
        /// 在XML中配置，当角色获得此特性时自动获得这些技能
        /// </summary>
        public List<AbilityDef> abilities = [];

        /// <summary>
        /// 获得技能时的自定义提示消息
        /// 如果为空则使用默认消息
        /// </summary>
        public string customAddedMessage;
    }
}

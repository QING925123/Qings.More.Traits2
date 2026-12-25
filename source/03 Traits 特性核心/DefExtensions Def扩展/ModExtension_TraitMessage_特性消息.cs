using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性消息扩展 - 用于XML配置
    /// 允许在特性定义中配置当角色获得该特性时显示的自定义消息
    /// </summary>
    public class TraitMessageExtension : DefModExtension
    {
        /// <summary>
        /// 消息文本
        /// 支持翻译key，显示时会自动翻译
        /// </summary>
        public string messageText;

        /// <summary>
        /// 消息键值（用于唯一标识）
        /// 如果未指定，则使用特性的defName作为键值
        /// </summary>
        public string messageKey;

        /// <summary>
        /// 是否只显示一次
        /// 如果为true，则每个角色只会显示一次此消息
        /// 如果为false，则每次加载游戏都会显示
        /// </summary>
        public bool showOnce = true;
    }
}

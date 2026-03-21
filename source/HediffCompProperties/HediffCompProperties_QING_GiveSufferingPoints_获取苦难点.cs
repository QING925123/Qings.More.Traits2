using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 苦难点获取组件的属性定义
    /// 用于配置周期性获取苦难点的参数
    /// </summary>
    public class HediffCompProperties_QING_GiveSufferingPoints : HediffCompProperties
    {
        public HediffCompProperties_QING_GiveSufferingPoints()
        {
            this.compClass = typeof(HediffComp_QING_GiveSufferingPoints);
        }

        /// <summary>
        /// 获取间隔（以Tick为单位，60 Tick = 1秒）
        /// 默认为60000 Tick（1天）
        /// </summary>
        public int intervalTicks = 60000;

        /// <summary>
        /// 每次获取的苦难点数量
        /// </summary>
        public int sufferingPoints = 20;

        /// <summary>
        /// 获取时是否显示消息提示
        /// </summary>
        public bool showMessage = true;

        /// <summary>
        /// 自定义消息文本（翻译key）
        /// 如果为空，使用默认消息
        /// </summary>
        public string messageKey;

        /// <summary>
        /// 消息类型
        /// </summary>
        public MessageTypeDef messageType = MessageTypeDefOf.PositiveEvent;
    }
}

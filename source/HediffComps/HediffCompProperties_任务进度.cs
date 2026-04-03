using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 任务进度组件属性
    /// </summary>
    public class HediffCompProperties_QuestProgress : HediffCompProperties
    {
        /// <summary>
        /// 总任务数量
        /// </summary>
        public int totalQuests = 9;

        /// <summary>
        /// 检查间隔（游戏刻）
        /// </summary>
        public int checkIntervalTicks = 5000;

        /// <summary>
        /// 是否显示等级提升消息
        /// </summary>
        public bool showMessage = true;

        /// <summary>
        /// 等级配置列表
        /// </summary>
        public List<QuestStageConfig> stages = new List<QuestStageConfig>();

        public HediffCompProperties_QuestProgress()
        {
            compClass = typeof(HediffComp_QuestProgress);
        }
    }

    /// <summary>
    /// 任务进度等级配置
    /// </summary>
    public class QuestStageConfig
    {
        /// <summary>
        /// 该等级需要的最小任务数量
        /// 0 = 自动计算（根据totalQuests和stages.Count）
        /// </summary>
        public int minQuests = 0;

        /// <summary>
        /// 该等级的严重度
        /// </summary>
        public float severity = 0.33f;

        /// <summary>
        /// 等级描述（自然语言）
        /// </summary>
        public string description = "";

        /// <summary>
        /// 等级描述翻译键
        /// </summary>
        public string descriptionKey = "";

        /// <summary>
        /// 等级提升消息（自然语言）
        /// </summary>
        public string message = "";

        /// <summary>
        /// 等级提升消息翻译键
        /// </summary>
        public string messageKey = "";

        /// <summary>
        /// 消息类型
        /// </summary>
        public MessageTypeDef messageType = null;
    }
}

using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 单条层级触发配置
    /// 当可堆叠层级状态（Hediff_QING_Level）的层数达到/超过 level 时触发一次：
    ///   - 奖励走通用奖励系统（QING_TraitRewardExecutor），支持 Hediff/Mood/SpawnItem/
    ///     Inspiration/Honor 等全部 TraitRewardType
    ///   - 可附带一条触发消息（messageKey，中英文翻译 key）
    /// </summary>
    public class LevelTriggerConfig
    {
        /// <summary>达到该层数（>=）时触发</summary>
        public int level = 1;

        /// <summary>该层级是否只触发一次（默认 true；false = 每次重新达到都触发）</summary>
        public bool triggerOnce = true;

        /// <summary>触发时执行的通用奖励列表（桥接 QING_TraitRewardExecutor）</summary>
        public List<TraitRewardConfig> rewards;

        /// <summary>可选：触发消息翻译 key（{0}=小人名）</summary>
        [MustTranslate]
        public string messageKey;

        /// <summary>消息类型（默认 NeutralEvent）</summary>
        public MessageTypeDef messageType;
    }

    /// <summary>
    /// 层级触发效果 —— 配置
    ///
    /// 【功能】
    /// 为可堆叠层级状态配置"达到指定层级触发一次效果"，效果桥接通用奖励系统：
    ///   - 奖励：List&lt;TraitRewardConfig&gt;，全部走 QING_TraitRewardExecutor.ExecuteRewardListSimple
    ///   - 消息：可选，触发时发送提示（翻译 key 驱动）
    ///   - 触发时机：层数上升跨越配置层级时判定一次；triggerOnce 控制是否重复
    ///
    /// 【使用方式】
    /// <li Class="QING_Traits.HediffCompProperties_QING_LevelTrigger">
    ///     <triggers>
    ///         <li>
    ///             <level>3</level>
    ///             <triggerOnce>true</triggerOnce>
    ///             <messageKey>QING_StackMark_Level3</messageKey>
    ///             <rewards>
    ///                 <li>
    ///                     <rewardType>Mood</rewardType>
    ///                     <target>Self</target>
    ///                     <moodDurationDays>1</moodDurationDays>
    ///                     <moodMultiplier>0.15</moodMultiplier>
    ///                 </li>
    ///             </rewards>
    ///         </li>
    ///     </triggers>
    /// </li>
    /// </summary>
    public class HediffCompProperties_QING_LevelTrigger : HediffCompProperties
    {
        /// <summary>层级触发配置列表</summary>
        public List<LevelTriggerConfig> triggers;

        public HediffCompProperties_QING_LevelTrigger()
        {
            compClass = typeof(HediffComp_QING_LevelTrigger);
        }
    }
}

using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 羁绊模式枚举
    /// </summary>
    public enum TraitBondMode
    {
        /// <summary>
        /// 多特性模式：检查多个不同特性的持有者
        /// </summary>
        MultiTrait,
        /// <summary>
        /// 单特性模式：计算单个特性的持有者数量
        /// </summary>
        SingleTrait
    }

    /// <summary>
    /// 羁绊组件属性
    /// 用于配置基于特性列表的羁绊健康状态
    /// </summary>
    public class HediffCompProperties_QING_TraitBond : HediffCompProperties
    {
        /// <summary>
        /// 羁绊模式：MultiTrait（多特性）或 SingleTrait（单特性）
        /// </summary>
        public TraitBondMode mode = TraitBondMode.MultiTrait;

        /// <summary>
        /// 需要检查的特性列表（多特性模式使用）
        /// 每个特性在列表中出现一次，就代表需要收集一个该特性的持有者
        /// </summary>
        public List<string> bondTraits = [];

        /// <summary>
        /// 单特性模式：需要检查的单个特性DefName
        /// </summary>
        public string singleTraitDefName = "";

        /// <summary>
        /// 检查间隔的游戏刻数（5000刻 ≈ 8.33游戏小时）
        /// </summary>
        public int checkIntervalTicks = 5000;

        /// <summary>
        /// 羁绊等级配置列表
        /// 定义不同严重度阶段的配置
        /// </summary>
        public List<BondStageConfig> stages = [];

        /// <summary>
        /// 是否显示消息通知
        /// </summary>
        public bool showMessage = true;

        /// <summary>
        /// 已激活特性的高亮颜色
        /// </summary>
        public string highlightColor = "0,255,0";

        public HediffCompProperties_QING_TraitBond()
        {
            compClass = typeof(HediffComp_QING_TraitBond);
        }
    }

    /// <summary>
    /// 羁绊等级配置
    /// 定义每个严重度阶段的配置
    /// </summary>
    public class BondStageConfig : HediffStage
    {
        /// <summary>
        /// 达到此等级需要的最小特性数量
        /// </summary>
        public int minTraitCount;

        /// <summary>
        /// 达到此等级时的严重度（0-1）
        /// </summary>
        public float severity;

        /// <summary>本档完整的特殊效果。原版属性和能力直接使用 HediffStage 字段。</summary>
        public List<BondEffect> effects = [];

        /// <summary>
        /// 达到此等级时显示的消息（翻译key，如果设置了message则优先使用message）
        /// </summary>
        public string messageKey;

        /// <summary>
        /// 达到此等级时显示的消息（自然语言，优先级高于messageKey）
        /// </summary>
        public string message;

        /// <summary>
        /// 消息类型（PositiveEvent, NeutralEvent, NegativeEvent等）
        /// 注意：不能在字段默认值中使用DefOf，需要在ResolveReferences中解析
        /// </summary>
        public MessageTypeDef messageType;

        /// <summary>
        /// 此等级的描述文本（翻译key，如果设置了description则优先使用description）
        /// </summary>
        public string descriptionKey;

        /// <summary>
        /// 此等级的描述文本（自然语言，优先级高于descriptionKey）
        /// </summary>
        public string description;
    }
}

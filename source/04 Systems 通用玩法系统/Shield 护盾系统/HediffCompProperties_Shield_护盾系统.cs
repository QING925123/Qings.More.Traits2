using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;
using HarmonyLib;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 护盾组件属性：定义护盾的各项参数
    /// </summary>
    public class HediffCompProperties_Shield : HediffCompProperties
    {
        // 基础属性
        /// <summary>护盾最大护盾值</summary>
        public float energyMax = 100f;
        /// <summary>每秒恢复的护盾值</summary>
        public float energyGainPerSecond = 0.6f;
        /// <summary>充能受击冷却（秒）：受到伤害后开始充能的延迟时间</summary>
        public float secondsToBeginRecharge = 1f;
        /// <summary>伤害吸收因子：每点护盾值可吸收的伤害量</summary>
        public float damageAbsorbFactor = 4f;
        /// <summary>破损冷却（秒）：护盾破损后开始充能的延迟时间</summary>
        public float brokenCooldownSeconds = 3f;

        // 视觉效果
        /// <summary>护盾贴图路径</summary>
        public string shieldGraphicPath = "Things/Mote/ShieldBubble";
        /// <summary>仅明确选用晶格外观的护盾进入自定义渲染，原贴图始终作为回退。</summary>
        public bool useCrystalShader;
        /// <summary>UI颜色：盾条背景颜色</summary>
        public Color uiBackgroundColor = new(0.2f, 0.4f, 0.8f, 0.8f);
        /// <summary>UI颜色：盾条填充颜色</summary>
        public Color uiFillColor = new(0.5f, 0.8f, 1.0f, 1.0f);
        /// <summary>是否只在征兆时显示护盾泡泡</summary>
        public bool showOnlyWhenDrafted = true;
        /// <summary>UI间距：护盾条与其他UI元素的间距（像素）</summary>
        public float uiSpacing = 5f;
        /// <summary>UI宽度：护盾条的最大宽度（像素）</summary>
        public float uiWidth = 140f;
        /// <summary>UI高度：护盾条的高度（像素）</summary>
        public float uiHeight = 40f;

        // 消耗系统
        /// <summary>是否启用消耗系统</summary>
        public bool enableConsumption = false;
        /// <summary>消耗类型：使用枚举替代字符串，提供类型安全</summary>
        public ShieldResourceType consumptionType = ShieldResourceType.Food;
        /// <summary>
        /// 被击中时的消耗值（百分比）
        ///
        /// 生效条件：enableConsumption = true 且本值 &gt; 0。
        /// 触发时机：每次护盾成功吸收伤害时（含护盾被击破的那一次），
        ///           由 HediffComp_Shield.ConsumeHitResource() 扣除。
        /// 注意：资源不足时**不会**阻止护盾吸收伤害，只是扣不动而已
        ///       （与恢复期的「资源不足则不充能」是两套独立规则）。
        /// </summary>
        public float hitConsumptionAmount = 1f;
        /// <summary>资源消耗速度（每秒）：控制护盾恢复时的资源消耗速率</summary>
        public float resourceConsumptionSpeed = 1f;

        // 性能优化
        /// <summary>护盾刷新间隔（帧数）：控制护盾状态更新的频率，默认15帧（0.25秒）</summary>
        public int tickInterval = 15;

        // 音效
        /// <summary>护盾破裂音效</summary>
        public SoundDef breakSound;
        /// <summary>吸收伤害音效</summary>
        public SoundDef absorbSound;

        // ==================== 破裂奖励系统（向前兼容，不配置则无效果） ====================

        /// <summary>
        /// 护盾破裂时触发的奖励列表（可选，留空或未配置则不触发任何破裂效果）
        /// 完全复用 QING_TraitRewardExecutor 通用奖励系统，支持 Custom/Hediff/Mood/SpawnItem 等所有类型
        /// 推荐使用 Custom 类型配合 customEffectId：
        ///   - QING_ExtinguishExplosion: 灭火泡沫爆炸（扑灭火焰 + 生成泡沫污渍）
        ///   - QING_SmokeExplosion: 致盲烟雾爆炸（干扰敌人瞄准）
        ///   - QING_EmpExplosion: EMP爆炸（瘫痪机械族与护盾）
        /// </summary>
        public List<TraitRewardConfig> onBreakRewards;

        /// <summary>是否已配置破裂奖励（用于UI显示判断，避免空列表的误显示）</summary>
        public bool HasBreakRewards => onBreakRewards != null && onBreakRewards.Count > 0;

        // Gizmo交互（参考Polarisbloc ShieldBelt_II）
        /// <summary>是否显示Gizmo按钮（默认true）</summary>
        public bool showGizmo = true;
        /// <summary>是否允许手动重置护盾冷却（默认false）</summary>
        public bool allowManualReset = false;
        /// <summary>手动重置的额外冷却惩罚时间（秒，默认5秒）</summary>
        public int manualResetCooldownPenalty = 300;
        /// <summary>是否允许切换护盾开关（默认false）</summary>
        public bool allowToggle = false;
        /// <summary>自定义Gizmo图标路径（可选，为空则使用默认图标）</summary>
        public string gizmoIconPath;
        /// <summary>自定义手动重置按钮图标路径（可选，为空则使用默认图标）</summary>
        public string resetGizmoIconPath;

        /// <summary>
        /// 构造函数：设置compClass为HediffComp_Shield
        /// </summary>
        public HediffCompProperties_Shield()
        {
            this.compClass = typeof(HediffComp_Shield);
        }

        /// <summary>获取受到伤害后开始充能的延迟时间（刻）</summary>
        public int TicksToBeginRecharge => Mathf.RoundToInt(secondsToBeginRecharge * 60f);

        /// <summary>获取破损后冷却时长（刻）</summary>
        public int BrokenCooldownTicks => Mathf.RoundToInt(brokenCooldownSeconds * 60f);

        /// <summary>获取每秒恢复的护盾值（转换为每刻）</summary>
        public float EnergyGainPerTick => energyGainPerSecond / 60f;
    }
}
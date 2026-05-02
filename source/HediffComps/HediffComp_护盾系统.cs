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
    /// 护盾组件：实现护盾的核心逻辑
    /// </summary>
    public class HediffComp_Shield : HediffComp
    {
        private HediffCompProperties_Shield Props => (HediffCompProperties_Shield)props;

        #region Gizmo交互（改进项2）

        /// <summary>
        /// 获取护盾的Gizmo按钮列表
        /// 
        /// 设计意图：
        /// - 提供玩家对护盾的直接控制能力
        /// - 参考 Polarisbloc 的 ShieldBelt_II 护盾交互设计
        /// - 支持两种操作模式：开关切换 + 强制重置
        /// 
        /// 显示条件：
        /// - 必须配置了 showGizmo = true
        /// - 当前Pawn必须被玩家选中（单选）
        /// 
        /// 按钮类型：
        /// 1. 开关按钮（allowToggle=true时显示）- 切换护盾启用/禁用
        /// 2. 强制重置按钮（仅在护盾冷却中且 allowManualReset=true时显示）
        /// 
        /// 性能优化：
        /// - 使用yield return惰性枚举
        /// - 只在选中状态下创建Gizmo对象
        /// - 图标缓存避免重复加载
        /// </summary>
        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (Props == null || !Props.showGizmo) yield break;

            if (Find.Selector.SingleSelectedThing != this.Pawn) yield break;

            // 获取护盾Hediff实例
            if (parent is not Hediff_Shield shieldHediff) yield break;

            // 1. 开关按钮（如果允许切换）
            if (Props.allowToggle)
            {
                Command_Toggle toggleCmd = new()
                {
                    defaultLabel = "QING_Shield_Toggle".Translate(),
                    defaultDesc = "QING_Shield_ToggleDesc".Translate(),
                    isActive = () => shieldHediff.ShieldEnabled,
                    toggleAction = () =>
                    {
                        shieldHediff.shieldEnabled = !shieldHediff.shieldEnabled;
                        Messages.Message(
                            shieldHediff.ShieldEnabled ? "QING_Shield_EnabledMsg".Translate() : "QING_Shield_DisabledMsg".Translate(),
                            MessageTypeDefOf.NeutralEvent
                        );
                    },
                    icon = GetGizmoIcon()
                };
                yield return toggleCmd;
            }

            // 2. 强制重置按钮（仅护盾破损且在冷却中时显示）
            if (Props.allowManualReset && shieldHediff.IsShieldInCooldown && shieldHediff.ShieldEnabled)
            {
                int ticksRemaining = (shieldHediff.ShieldBrokenTick + Props.BrokenCooldownTicks) - GenTicks.TicksGame;
                float secondsRemaining = Mathf.Max(0, ticksRemaining) / 60f;

                Command_Action resetCmd = new()
                {
                    defaultLabel = "QING_Shield_ForceReset".Translate(),
                    defaultDesc = "QING_Shield_ForceResetDesc".Translate(
                        secondsRemaining.ToString("F1"),
                        (Props.manualResetCooldownPenalty / 60f).ToString("F1")
                    ),
                    action = () => shieldHediff.ForceShieldReset(),
                    icon = GetResetGizmoIcon()
                };
                yield return resetCmd;
            }
        }

        /// <summary>
        /// 获取Gizmo图标（带缓存机制）
        /// </summary>
        private Texture2D GetGizmoIcon()
        {
            if (!string.IsNullOrEmpty(Props.gizmoIconPath))
            {
                return ContentFinder<Texture2D>.Get(Props.gizmoIconPath);
            }
            
            return ContentFinder<Texture2D>.Get("UI/Shields/ShieldOn");
        }

        /// <summary>
        /// 获取重置按钮Gizmo图标（带缓存机制）
        /// </summary>
        private Texture2D GetResetGizmoIcon()
        {
            if (!string.IsNullOrEmpty(Props.resetGizmoIconPath))
            {
                return ContentFinder<Texture2D>.Get(Props.resetGizmoIconPath);
            }
            
            return ContentFinder<Texture2D>.Get("UI/Commands/TemporarilyViolateQuest");
        }

        #endregion

        #region 标签显示（改进项5的一部分）

        /// <summary>
        /// 在健康面板标签旁显示额外信息
        /// 
        /// 显示内容：
        /// - 🛡 + 百分比：护盾正常且启用
        /// - 💤 + 百分比 + (剩余时间)：护盾处于冷却状态
        /// - ⏸ + 百分比：护盾被手动禁用
        /// 
        /// 设计参考：
        /// Polarisbloc.DrawPsyfocus.CompLabelInBracketsExtra
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (Props == null || parent is not Hediff_Shield shieldHediff) return null;

                float percent = shieldHediff.EnergyPercentage;

                if (shieldHediff.IsShieldInCooldown)
                {
                    int ticksRemaining = (shieldHediff.ShieldBrokenTick + Props.BrokenCooldownTicks) - GenTicks.TicksGame;
                    float secondsRemaining = ticksRemaining / 60f;
                    if (secondsRemaining >= 60f)
                        return $"💤{percent:P0} ({secondsRemaining / 60f:F1}m)";
                    else
                        return $"💤{percent:P0} ({secondsRemaining:F0}s)";
                }
                else if (!shieldHediff.ShieldEnabled)
                    return $"⏸{percent:P0}";
                else
                    return $"🛡{percent:P0}";
            }
        }

        #endregion
    }

    /// <summary>
    /// 护盾Hediff基类：提供护盾的基础功能
    /// </summary>
    public class Hediff_Shield : HediffWithComps
    {
        /// <summary>获取护盾属性</summary>
        public HediffCompProperties_Shield Props
        {
            get
            {
                HediffComp_Shield shieldComp = this.TryGetComp<HediffComp_Shield>();
                return shieldComp?.props as HediffCompProperties_Shield;
            }
        }

        /// <summary>当前护盾值</summary>
        private float currentEnergy = 100f;
        /// <summary>上次受到伤害的刻</summary>
        public int lastDamageTick;
        /// <summary>护盾破裂时间</summary>
        public int shieldBrokenTick;
        /// <summary>是否已初始化</summary>
        private bool initializedFromSave;
        /// <summary>tick计数器：用于控制护盾刷新频率</summary>
        private int tickCounter;
        /// <summary>护盾是否启用（Gizmo开关控制）</summary>
        public bool shieldEnabled = true;

        /// <summary>护盾是否启用（公共属性供Gizmo访问）</summary>
        public bool ShieldEnabled => shieldEnabled;
        
        /// <summary>护盾破裂时间（公共属性供Gizmo访问）</summary>
        public int ShieldBrokenTick => shieldBrokenTick;

        /// <summary>
        /// 强制重置护盾（带额外冷却惩罚）- 公共方法供Gizmo调用
        /// 
        /// 工作原理：
        /// 1. 立即结束当前冷却期（将shieldBrokenTick前移）
        /// 2. 应用额外冷却惩罚时间（防止滥用）
        /// 3. 重置护盾能量为初始值的30%（惩罚性恢复）
        /// 4. 播放音效和视觉反馈
        /// 
        /// 平衡性设计：
        /// - 手动重置不是免费的，需要付出额外冷却时间的代价
        /// - 重置后只恢复30%能量，不能立即满血复活
        /// - 这样既提供了灵活性，又防止了无限循环利用
        /// 
        /// 参考实现：
        /// Polarisbloc.ShieldBelt_II.ForceReset()
        /// </summary>
        public void ForceShieldReset()
        {
            if (!IsShieldInCooldown || Props == null) return;

            try
            {
                // 计算新的冷却结束时间（当前时间 + 额外惩罚）
                int currentTick = GenTicks.TicksGame;
                int newCooldownEndTick = currentTick + Props.manualResetCooldownPenalty;

                // 如果新的冷却结束时间比原来的更晚，才更新（防止负向调整）
                if (newCooldownEndTick > shieldBrokenTick + Props.BrokenCooldownTicks)
                {
                    shieldBrokenTick = currentTick - Props.BrokenCooldownTicks + Props.manualResetCooldownPenalty;
                }
                else
                {
                    // 直接结束冷却
                    shieldBrokenTick = currentTick - Props.BrokenCooldownTicks - 1;
                }

                // 重置能量为30%（惩罚性恢复）
                currentEnergy = Props.energyMax * 0.3f;

                // 播放音效提示
                Props.breakSound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map, false));

                // 发送消息通知
                Messages.Message(
                    "QING_Shield_ResetMsg".Translate(pawn.LabelShort),
                    new LookTargets(pawn),
                    MessageTypeDefOf.NeutralEvent
                );
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Shield] 强制重置护盾时出错: {ex}");
            }
        }

        /// <summary>护盾是否激活</summary>
        public bool IsShieldActive => currentEnergy > 0f;
        /// <summary>护盾是否处于冷却状态</summary>
        public bool IsShieldInCooldown => shieldBrokenTick > 0 && GenTicks.TicksGame < shieldBrokenTick + (Props?.BrokenCooldownTicks ?? 180);
        /// <summary>护盾值百分比</summary>
        public float EnergyPercentage => Props != null ? Mathf.Min(1f, currentEnergy / Props.energyMax) : 0f;

        /// <summary>当前护盾值</summary>
        public float Energy => currentEnergy;
        /// <summary>最大护盾值</summary>
        public float EnergyMax => Props?.energyMax ?? 100f;
        /// <summary>有效伤害吸收因子</summary>
        public float EffectiveDamageAbsorbFactor => Props?.damageAbsorbFactor ?? 4f;
        /// <summary>有效护盾恢复速率（每刻）</summary>
        public float EffectiveEnergyGainPerTick => Props?.EnergyGainPerTick ?? 0.01f;

        public override void PostMake()
        {
            base.PostMake();
            // 确保护盾值正确初始化
            if (Props != null)
            {
                currentEnergy = Props.energyMax;
            }
            else
            {
                currentEnergy = 100f;
            }
            // 初始化lastDamageTick为当前时间，避免护盾立即开始恢复
            lastDamageTick = GenTicks.TicksGame;
            // 初始化shieldBrokenTick为负值，确保护盾在初始化时不会进入冷却状态
            shieldBrokenTick = -1;
            initializedFromSave = true;
        }

        /// <summary>
        /// 每帧更新护盾状态
        /// 使用tick间隔控制刷新频率，降低性能占用
        /// </summary>
        public override void PostTick()
        {
            base.PostTick();

            if (Props == null)
            {
                return;
            }

            int currentTick = GenTicks.TicksGame;

            // 处理冷却状态：冷却期间不恢复护盾
            if (IsShieldInCooldown)
            {
                return;
            }

            // 增加tick计数器
            tickCounter++;

            // 检查是否达到刷新间隔
            if (tickCounter < Props.tickInterval)
            {
                return;
            }

            // 重置tick计数器
            tickCounter = 0;

            // 处理护盾值恢复：冷却结束后，延迟时间过后开始恢复
            if (currentTick >= lastDamageTick + Props.TicksToBeginRecharge)
            {
                // 检查护盾是否已满
                if (currentEnergy >= EnergyMax)
                {
                    return;
                }

                // 如果启用了消耗系统
                if (Props.enableConsumption)
                {
                    // 根据消耗类型获取当前资源值
                    float currentResourceValue = GetCurrentResourceValue();

                    // 如果资源值不足，不恢复护盾
                    if (currentResourceValue <= 0f)
                    {
                        return;
                    }

                    // 计算本次消耗的资源值（基于资源消耗速度和tick间隔）
                    float consumptionAmount = Props.resourceConsumptionSpeed / 60f * Props.tickInterval;
                    bool canConsume = ConsumeResource(consumptionAmount);

                    if (canConsume)
                    {
                        // 对于资源消耗护盾，恢复量等于资源消耗量（1%资源值 = 1点护盾）
                        float energyToGain = consumptionAmount;
                        float newEnergy = Mathf.Min(EnergyMax, currentEnergy + energyToGain);
                        currentEnergy = newEnergy;
                    }
                }
                else
                {
                    // 未启用消耗系统时，正常恢复护盾值（乘以tick间隔保持总恢复量）
                    float energyToGain = EffectiveEnergyGainPerTick * Props.tickInterval;
                    float newEnergy = Mathf.Min(EnergyMax, currentEnergy + energyToGain);
                    currentEnergy = newEnergy;
                }
            }
        }

        /// <summary>
        /// 获取当前资源值（百分比）
        /// 使用策略模式替代硬编码的switch语句
        /// </summary>
        private float GetCurrentResourceValue()
        {
            if (!Props.enableConsumption)
                return 0f;

            var strategy = ShieldResourceStrategyFactory.GetStrategy(Props.consumptionType);
            return strategy?.GetCurrentResourceValue(pawn) ?? 0f;
        }

        /// <summary>
        /// 消耗资源值
        /// 使用策略模式替代硬编码的switch语句
        /// </summary>
        /// <param name="amount">消耗量（1点护盾 = 1%资源值）</param>
        /// <returns>是否成功消耗</returns>
        private bool ConsumeResource(float amount)
        {
            if (!Props.enableConsumption)
                return false;

            var strategy = ShieldResourceStrategyFactory.GetStrategy(Props.consumptionType);
            return strategy != null && strategy.ConsumeResource(pawn, amount);
        }

        /// <summary>
        /// 尝试吸收伤害
        /// </summary>
        /// <param name="damageInfo">伤害信息</param>
        /// <param name="damageAmount">伤害量</param>
        /// <returns>是否成功吸收伤害</returns>
        public bool TryAbsorbDamage(DamageInfo _, ref float damageAmount)
        {
            if (Props == null || !IsShieldActive || IsShieldInCooldown)
            {
                return false;
            }

            // 计算需要吸收的伤害量
            float damageToAbsorb = damageAmount;
            float energyNeeded = damageToAbsorb / Props.damageAbsorbFactor;

            if (currentEnergy >= energyNeeded)
            {
                // 护盾值足够，完全吸收伤害
                currentEnergy -= energyNeeded;
                damageAmount = 0f;

                // 记录最后受到伤害的时间
                lastDamageTick = GenTicks.TicksGame;

                // 播放吸收伤害音效
                Props.absorbSound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));

                // 显示受击视觉效果
                ShowAbsorbEffect();

                return true;
            }
            else
            {
                // 护盾值不足，部分吸收伤害
                float absorbedDamage = currentEnergy * Props.damageAbsorbFactor;
                damageAmount -= absorbedDamage;
                currentEnergy = 0f;

                // 记录最后受到伤害的时间
                lastDamageTick = GenTicks.TicksGame;

                // 记录护盾破裂时间
                shieldBrokenTick = GenTicks.TicksGame;

                // 播放护盾破裂音效
                Props.breakSound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));

                // 显示破裂视觉效果
                ShowBreakEffect();

                return true;
            }
        }

        /// <summary>
        /// 显示吸收伤害的视觉效果
        /// </summary>
        /// <param name="damageInfo">伤害信息</param>
        private void ShowAbsorbEffect()
        {
            // 使用FleckMaker创建闪电发光效果
            FleckMaker.ThrowLightningGlow(pawn.DrawPos, pawn.Map, 0.5f);
        }

        /// <summary>
        /// 显示护盾破裂的视觉效果
        /// </summary>
        private void ShowBreakEffect()
        {
            // 使用FleckMaker创建爆炸闪光效果
            FleckMaker.ThrowExplosionCell(pawn.Position, pawn.Map, FleckDefOf.ExplosionFlash, Color.cyan);
        }

        /// <summary>
        /// 保存护盾状态
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref currentEnergy, "currentEnergy", 0f);
            Scribe_Values.Look(ref lastDamageTick, "lastDamageTick", 0);
            Scribe_Values.Look(ref shieldBrokenTick, "shieldBrokenTick", 0);
            Scribe_Values.Look(ref initializedFromSave, "initializedFromSave", false);
            Scribe_Values.Look(ref tickCounter, "tickCounter", 0);
            Scribe_Values.Look(ref shieldEnabled, "shieldEnabled", true);
        }
    }

    /// <summary>
    /// 伤害拦截补丁：拦截伤害并尝试用护盾吸收
    /// </summary>
    [HarmonyPatch(typeof(Pawn), "PreApplyDamage")]
    public static class ShieldDamagePatch
    {
        static ShieldDamagePatch()
        {
            // 补丁注册由Qing_TraitsPatch统一处理
        }

        /// <summary>
        /// PreApplyDamage方法的前缀补丁：在应用伤害前尝试用护盾吸收
        /// </summary>
        [HarmonyPrefix]
        public static bool PreApplyDamagePrefix(Pawn __instance, ref DamageInfo dinfo, ref bool absorbed)
        {
            if (__instance == null)
            {
                return true;
            }

            // 查找所有护盾类型的Hediff
            List<Hediff_Shield> shieldHediffs = [];
            foreach (Hediff hediff in __instance.health.hediffSet.hediffs)
            {
                if (hediff is Hediff_Shield shieldHediff)
                {
                    shieldHediffs.Add(shieldHediff);
                }
            }

            // 如果没有护盾，直接返回
            if (shieldHediffs.Count == 0)
            {
                return true;
            }

            // 按护盾值从高到低排序
            shieldHediffs.Sort((a, b) => b.Energy.CompareTo(a.Energy));

            // 尝试用护盾吸收伤害
            float remainingDamage = dinfo.Amount;

            foreach (Hediff_Shield shield in shieldHediffs)
            {
                if (remainingDamage <= 0)
                {
                    break;
                }

                float damageToProcess = remainingDamage;
                if (shield.TryAbsorbDamage(dinfo, ref damageToProcess))
                {
                    remainingDamage -= (dinfo.Amount - damageToProcess);
                }
            }

            // 更新伤害值
            if (remainingDamage < dinfo.Amount)
            {
                dinfo.SetAmount(remainingDamage);
                absorbed = remainingDamage <= 0;
            }

            return true;
        }
    }
}

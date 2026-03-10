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

                    // 计算本次消耗的资源值（基于资源消耗速度）
                    float consumptionAmount = Props.resourceConsumptionSpeed / 60f; // 转换为每刻消耗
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
                    // 未启用消耗系统时，正常恢复护盾值
                    float energyToGain = EffectiveEnergyGainPerTick;
                    float newEnergy = Mathf.Min(EnergyMax, currentEnergy + energyToGain);
                    currentEnergy = newEnergy;
                }
            }
        }

        /// <summary>
        /// 获取当前资源值（百分比）
        /// </summary>
        private float GetCurrentResourceValue()
        {
            Pawn pawn = this.pawn;
            if (pawn == null)
            {
                return 0f;
            }

            switch (Props.consumptionType.ToLower())
            {
                case "food":
                    var food = pawn.needs?.food;
                    return food != null ? food.CurLevelPercentage * 100f : 0f;

                case "rest":
                    var rest = pawn.needs?.rest;
                    return rest != null ? rest.CurLevelPercentage * 100f : 0f;

                case "comfort":
                    var comfort = pawn.needs?.comfort;
                    return comfort != null ? comfort.CurLevelPercentage * 100f : 0f;

                case "outdoors":
                    // 室外环境：如果在室外则返回100，否则返回0
                    return pawn.Map != null && !pawn.PositionHeld.Roofed(pawn.Map) ? 100f : 0f;

                case "indoors":
                    // 室内环境：如果在室内则返回100，否则返回0
                    return pawn.Map != null && pawn.PositionHeld.Roofed(pawn.Map) ? 100f : 0f;

                case "joy":
                    var joy = pawn.needs?.joy;
                    return joy != null ? joy.CurLevelPercentage * 100f : 0f;

                case "beauty":
                    // 美观度：获取当前位置的美观度
                    if (pawn.Map != null && pawn.Spawned)
                    {
                        return BeautyUtility.AverageBeautyPerceptible(pawn.Position, pawn.Map) * 10f;
                    }
                    return 0f;

                default:
                    return 0f;
            }
        }

        /// <summary>
        /// 消耗资源值
        /// </summary>
        /// <param name="amount">消耗量（1点护盾 = 1%资源值）</param>
        /// <returns>是否成功消耗</returns>
        private bool ConsumeResource(float amount)
        {
            Pawn pawn = this.pawn;
            if (pawn == null)
            {
                return false;
            }

            switch (Props.consumptionType.ToLower())
            {
                case "food":
                    var food = pawn.needs?.food;
                    if (food != null)
                    {
                        float consumptionPercentage = amount / 100f * food.MaxLevel;
                        if (food.CurLevel >= consumptionPercentage)
                        {
                            food.CurLevel -= consumptionPercentage;
                            return true;
                        }
                    }
                    return false;

                case "rest":
                    var rest = pawn.needs?.rest;
                    if (rest != null)
                    {
                        float consumptionPercentage = amount / 100f * rest.MaxLevel;
                        if (rest.CurLevel >= consumptionPercentage)
                        {
                            rest.CurLevel -= consumptionPercentage;
                            return true;
                        }
                    }
                    return false;

                case "comfort":
                    var comfort = pawn.needs?.comfort;
                    if (comfort != null)
                    {
                        float consumptionPercentage = amount / 100f * comfort.MaxLevel;
                        if (comfort.CurLevel >= consumptionPercentage)
                        {
                            comfort.CurLevel -= consumptionPercentage;
                            return true;
                        }
                    }
                    return false;

                case "joy":
                    var joy = pawn.needs?.joy;
                    if (joy != null)
                    {
                        float consumptionPercentage = amount / 100f * joy.MaxLevel;
                        if (joy.CurLevel >= consumptionPercentage)
                        {
                            joy.CurLevel -= consumptionPercentage;
                            return true;
                        }
                    }
                    return false;

                case "beauty":
                    // 美观度不消耗，只是作为充能条件
                    return true;

                case "outdoors":
                case "indoors":
                    // 环境类型不消耗，只是作为充能条件
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>
        /// 尝试吸收伤害
        /// </summary>
        /// <param name="damageInfo">伤害信息</param>
        /// <param name="damageAmount">伤害量</param>
        /// <returns>是否成功吸收伤害</returns>
        public bool TryAbsorbDamage(DamageInfo damageInfo, ref float damageAmount)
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
                ShowAbsorbEffect(damageInfo);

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
        private void ShowAbsorbEffect(DamageInfo damageInfo)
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

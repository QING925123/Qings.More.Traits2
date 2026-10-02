using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 反射子弹组件：挂载在HediffWithComps上的核心反弹逻辑
    ///
    ///
    /// 工作原理：
    /// 1. 通过Harmony补丁在射弹飞行路径上检测是否经过带此comp的Pawn
    /// 2. 按配置的reflectionChance进行概率判定
    /// 3. 判定成功后：克隆原弹 → 以持盾者为发射者朝攻击者发射 → 销毁原弹
    ///
    /// 与参考mod的关键区别：
    /// - 无护盾气泡渲染（不需要DrawShieldBubble）
    /// - 无几何线段-圆交点检测（简化为概率判定）
    /// - 反射几率可XML配置
    /// - 支持反射伤害倍率调整
    /// </summary>
    public class HediffComp_ProjectileReflection : HediffComp
    {
        // ========== 防重复处理标记 ==========
        // 记录正在/已被反弹处理的射弹，防止FlightPatch和ImpactPatch双重拦截同一颗弹
        private static readonly HashSet<int> reflectingProjectiles = new HashSet<int>();

        // ========== 属性访问 ==========

        /// <summary>获取类型安全的属性对象</summary>
        private HediffCompProperties_ProjectileReflection Props =>
            (HediffCompProperties_ProjectileReflection)props;

        /// <summary>快捷访问所属Pawn</summary>
        private Pawn Owner => parent.pawn;

        // ========== 静态工具方法 ==========

        /// <summary>
        /// 尝试从指定Pawn身上获取反射子弹组件实例
        /// 供Harmony补丁调用，遍历Pawn的所有hediff查找本comp
        /// </summary>
        /// <param name="pawn">要检查的目标Pawn</param>
        /// <param name="comp">输出找到的反射子弹组件实例</param>
        /// <returns>是否找到有效的反射子弹组件</returns>
        public static bool TryGetReflectionComp(Pawn pawn, out HediffComp_ProjectileReflection comp)
        {
            comp = null;

            // 空值防御：pawn不存在或health系统不可用时直接返回false
            if (pawn == null || pawn.health?.hediffSet == null)
            {
                return false;
            }

            // 遍历Pawn身上的所有Hediff，查找带有反射子弹comp的实例
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                HediffComp_ProjectileReflection reflectionComp =
                    hediffs[i].TryGetComp<HediffComp_ProjectileReflection>();

                if (reflectionComp != null)
                {
                    comp = reflectionComp;
                    return true;
                }
            }

            return false;
        }

        // ========== 核心反弹逻辑 ==========

        /// <summary>
        /// 尝试反弹指定射弹
        /// 这是核心方法，由Harmony补丁在拦截到射弹时调用
        ///
        /// 设计参考幻想乡物流服务(CEOOCPlan)的ReflectShieldUtility.TryReflectProjectile()：
        /// - 此方法只负责生成克隆弹并发射
        /// - 原弹的销毁由调用方（补丁）负责，不在本方法内执行
        /// </summary>
        /// <param name="projectile">被拦截的原始射弹</param>
        /// <returns>是否成功反弹了射弹</returns>
        public bool TryReflectProjectile(Projectile projectile)
        {
            // 空值防御：射弹无效时无法反弹
            if (projectile == null || projectile.Map == null || !projectile.Spawned)
            {
                return false;
            }

            // 防重复处理：同一颗弹只能被反弹一次
            // FlightPatch和ImpactPatch可能同时拦截同一颗弹，必须用唯一ID去重
            int projectileId = projectile.thingIDNumber;
            if (reflectingProjectiles.Contains(projectileId))
            {
                return false; // 已经在处理中或已处理过，跳过
            }
            reflectingProjectiles.Add(projectileId);

            // 获取发射者信息
            Thing launcher = projectile.Launcher;

            // 确定反弹目标：优先反弹回攻击者本人
            Thing targetThing;
            IntVec3 targetCell;

            bool hasValidTarget = TryGetReflectionTarget(projectile, launcher, out targetThing, out targetCell);
            if (!hasValidTarget)
            {
                reflectingProjectiles.Remove(projectileId); // 目标无效，移除标记允许后续重试
                return false;
            }

            // 执行实际的反弹操作：克隆射弹并朝新目标发射
            DoReflectProjectile(projectile, targetThing, targetCell);

            // 注意：不在此处销毁原弹！销毁由调用方（Harmony补丁）在返回true后执行
            // 这样符合参考mod的设计：TryReflectProjectile只管生，不管死

            return true;
        }

        // ========== 内部方法 ==========

        /// <summary>
        /// 确定反弹的目标位置
        /// 优先级：攻击者本人 > 沿入射反方向散射
        /// </summary>
        /// <param name="projectile">原始射弹</param>
        /// <param name="launcher">射弹发射者（攻击者）</param>
        /// <param name="targetThing">输出的目标实体</param>
        /// <param name="targetCell">输出的目标格子坐标</param>
        /// <returns>是否能确定有效目标</returns>
        private bool TryGetReflectionTarget(
            Projectile projectile,
            Thing launcher,
            out Thing targetThing,
            out IntVec3 targetCell)
        {
            targetThing = null;
            targetCell = IntVec3.Invalid;

            // 情况1：攻击者存在且有效 → 以攻击者为反弹目标（精准反击！）
            if (launcher != null && !launcher.Destroyed &&
                launcher.Map == Owner.Map && launcher != Owner)
            {
                IntVec3 launcherPos = launcher.PositionHeld;
                if (launcherPos.IsValid && launcherPos.InBounds(Owner.Map))
                {
                    targetThing = launcher;
                    targetCell = launcherPos;
                    return true;
                }
            }

            // 情况2：攻击者无效/不存在 → 沿入射反方向 + 随机散射
            // 计算反向方向向量（入射方向的相反方向）
            Vector3 reverseDir = -(projectile.ExactRotation * Vector3.forward);

            // 加入随机散射偏移，使反弹不完全精确
            reverseDir += Gen.RandomHorizontalVector(1f) * Props.reflectionScatterFactor;

            // 防止方向向量为零
            if (reverseDir.sqrMagnitude < 0.001f)
            {
                reverseDir = Vector3.back;
            }

            // 计算反弹落点：当前位置 + 方向 × 距离
            Vector3 fallPos = projectile.ExactPosition +
                              reverseDir.normalized * Props.reflectionFallbackDistance;

            // 加入额外的随机散布
            fallPos += Gen.RandomHorizontalVector(Props.reflectionFallbackMissRadius);

            // 将世界坐标转为地图格子坐标，并限制在地图范围内
            targetCell = fallPos.ToIntVec3().ClampInsideMap(Owner.Map);

            return targetCell.IsValid && targetCell.InBounds(Owner.Map);
        }

        /// <summary>
        /// 执行实际的反弹操作：克隆射弹并以持盾者为发射者重新发射
        /// 
        /// 实现细节参考幻想乡物流服务的ReflectShieldUtility.TryReflectProjectile()：
        /// - 使用GenSpawn在同一位置生成同类型的射弹
        /// - 复制伤害属性（damageDefOverride, stoppingPower, extraDamages）
        /// - 使用AccessTools.FieldRef反射获取私有字段(equipment等)
        /// - 以Owner为新的发射者Launch出去
        /// </summary>
        /// <param name="projectile">原始射弹（将被销毁）</param>
        /// <param name="targetThing">反弹目标实体（可为null）</param>
        /// <param name="targetCell">反弹目标格子</param>
        private void DoReflectProjectile(
            Projectile projectile,
            Thing targetThing,
            IntVec3 targetCell)
        {
            // 记录原始射弹的精确位置（用于生成克隆弹的位置）
            Vector3 spawnPos = projectile.ExactPosition;

            // 在同一位置生成同类型的克隆射弹
            Projectile reflectedProjectile = (Projectile)GenSpawn.Spawn(
                projectile.def,
                spawnPos.ToIntVec3(),
                Owner.Map,
                WipeMode.Vanish
            );

            // 复制基础伤害相关属性
            reflectedProjectile.damageDefOverride = projectile.damageDefOverride;
            reflectedProjectile.stoppingPower = projectile.stoppingPower;

            // 克隆额外伤害列表（需要深拷贝以避免引用问题）
            if (projectile.extraDamages != null && projectile.extraDamages.Count > 0)
            {
                reflectedProjectile.extraDamages =
                    new List<ExtraDamage>(projectile.extraDamages);
            }
            else
            {
                reflectedProjectile.extraDamages = new List<ExtraDamage>();
            }

            // 应用反射伤害倍率
            if (Props.reflectionDamageMultiplier != 1.0f && reflectedProjectile.damageDefOverride != null)
            {
                // 通过修改DamageAmount来应用倍率（注意：DamageAmount是只读属性，
                // 这里我们通过额外伤害来补偿倍率差异）
                float originalAmount = projectile.DamageAmount;
                float bonusAmount = originalAmount * (Props.reflectionDamageMultiplier - 1.0f);
                if (bonusAmount > 0.001f)
                {
                    reflectedProjectile.extraDamages.Add(new ExtraDamage
                    {
                        def = reflectedProjectile.damageDefOverride,
                        amount = bonusAmount
                    });
                }
            }

            // 使用Traverse反射获取Projectile的私有字段
            // 这些字段在原版中是internal/private的，需要通过反射访问
            // 参考：幻想乡物流服务 ReflectShieldUtility 中的相同做法
            Thing equipment = Traverse.Create(projectile).Field("equipment").GetValue<Thing>();
            ThingDef equipmentDef = Traverse.Create(projectile).Field("equipmentDef").GetValue<ThingDef>();
            QualityCategory equipmentQuality = Traverse.Create(projectile).Field("equipmentQuality").GetValue<QualityCategory>();

            // 构建目标信息：优先使用实体目标，否则使用格子目标
            LocalTargetInfo targetInfo = (targetThing != null)
                ? new LocalTargetInfo(targetThing)
                : new LocalTargetInfo(targetCell);

            // 以当前Pawn（持有反射hediff的Pawn）为发射者，将克隆弹发射出去
            reflectedProjectile.Launch(
                Owner,              // 新的发射者 = 持有反射能力的Pawn
                spawnPos,           // 发射起点 = 原弹的位置
                targetInfo,         // 目标 = 攻击者或散射方向
                targetInfo,         // 用于瞄准的目标
                ProjectileHitFlags.All,  // 命中标志
                false,              // 不通知目标
                equipment,          // 来源装备
                null                // 无额外目标信息
            );

            // 将装备相关字段复制到克隆弹上
            // 使用Traverse设置内部字段（比FieldRef更可靠地支持setter操作）
            Traverse.Create(reflectedProjectile).Field("equipmentDef").SetValue(equipmentDef);
            Traverse.Create(reflectedProjectile).Field("equipmentQuality").SetValue(equipmentQuality);
        }

        // ========== 健康状态面板显示 ==========

        /// <summary>
        /// 面板额外提示文本：显示反射子弹的全部配置参数
        /// 覆盖基类属性，在Pawn健康状态面板的hediff描述下方追加配置信息
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                string extraInfo = "";

                // 1. 反射几率（百分比格式）
                float chancePercent = Props.reflectionChance * 100f;
                extraInfo += "- " + "QING_ProjectileReflection_Chance".Translate(chancePercent.ToString("F0")) + "\n";

                // 2. 散射因子（控制反弹方向偏移程度，0=精准反弹朝攻击者，越大越随机）
                float scatter = Props.reflectionScatterFactor;
                extraInfo += "- " + "QING_ProjectileReflection_ScatterFactor".Translate(scatter.ToString("F2")) + "\n";

                // 3. 伤害倍率（百分比格式）
                float damageMultPercent = Props.reflectionDamageMultiplier * 100f;
                string damageKey = Props.reflectionDamageMultiplier >= 1.0f
                    ? "QING_ProjectileReflection_DamageBoost"
                    : "QING_ProjectileReflection_DamageReduce";
                extraInfo += "- " + damageKey.Translate(damageMultPercent.ToString("F0")) + "\n";

                // 4. 兜底反弹距离（找不到攻击者时，克隆弹飞出的距离）
                float fallbackDist = Props.reflectionFallbackDistance;
                extraInfo += "- " + "QING_ProjectileReflection_FallbackDist".Translate(fallbackDist.ToString("F0")) + "\n";

                // 5. 兜底散射半径（找不到攻击者时，落点的随机偏差范围）
                float fallbackMissRadius = Props.reflectionFallbackMissRadius;
                extraInfo += "- " + "QING_ProjectileReflection_FallbackMissRadius".Translate(fallbackMissRadius.ToString("F2"));

                return extraInfo;
            }
        }

        // ========== 反弹逻辑结束 ==========
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using QING_Traits.Utilities;
using QING_Traits.CacheSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>选择击退位置并处理位移、眩晕与点燃。</summary>
    public partial class CompTraitAttackEffect
    {
        /// <summary>
        /// 击退效果：将目标推开一定距离并附加眩晕
        ///
        /// 实现参考 VEF 的 DamageWorker_PushBackAttackMelee
        /// 核心逻辑：
        /// 1. 收集目标周围指定距离的所有格子
        /// 2. 过滤掉不可行走、无视线、朝向不对的格子
        /// 3. 随机选一个合法格子传送目标
        /// 4. 中断目标的寻路和任务
        /// 5. 可选附加眩晕
        /// </summary>
        /// <param name="target">被击退的目标</param>
        /// <param name="instigator">攻击者</param>
        /// <param name="config">效果配置</param>
        /// <returns>是否成功击退</returns>
        private bool TryKnockback(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            // ========== 基础防御性检查 ==========
            if (target == null || target.Dead || target.Downed)
            {
                return false;
            }

            if (instigator == null || instigator.Dead)
            {
                return false;
            }

            if (target.Map == null || !target.Spawned)
            {
                return false;
            }

            // 击退距离必须大于0
            if (config.knockbackDistance <= 0)
            {
                return false;
            }

            // ========== 收集并筛选可击退的格子 ==========
            float knockDist = config.knockbackDistance;

            // 如果当前距离小于击退距离，用当前距离（避免推得比攻击距离还远导致方向错乱）
            float currentDist = instigator.Position.DistanceTo(target.Position);
            if (currentDist < knockDist)
            {
            }

            // 构建合法格子列表
            List<IntVec3> validCells = [];

            // 遍历目标周围的格子（半径 = 击退距离 + 1，容错）
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(target.Position, knockDist + 1f, true))
            {
                // 必须在目标一定距离外（避免退到原地或太近）
                float distToTarget = cell.DistanceTo(target.Position);
                if (distToTarget < knockDist - 0.5f)
                {
                    continue;
                }

                // 必须可行走
                if (!cell.Walkable(target.Map))
                {
                    continue;
                }

                // 必须有视线（避免穿墙击退）
                if (!GenSight.LineOfSight(target.Position, cell, target.Map))
                {
                    continue;
                }

                // 如果配置为"远离攻击者方向"，做方向检查
                if (config.knockbackAwayFromAttacker)
                {
                    float distFromAttackerToTarget = instigator.Position.DistanceTo(target.Position);
                    float distFromAttackerToCell = instigator.Position.DistanceTo(cell);

                    // 候选格子到攻击者的距离必须 >= 目标到攻击者的距离
                    // 即：被推得离攻击者更远
                    if (distFromAttackerToCell < distFromAttackerToTarget - 0.1f)
                    {
                        continue;
                    }
                }

                // 通过所有检查，加入合法列表
                validCells.Add(cell);
            }

            // 没有合法格子，无法击退
            if (validCells.Count == 0)
            {
                return false;
            }

            // ========== 执行击退 ==========
            // 随机选一个格子（使用确定性随机，联机兼容）
            IntVec3 destination = MPSafeRandom.SelectFromList(validCells, target, "KnockbackCellPick");

            // 记录旧位置用于特效
            _ = target.Position;

            // 直接设置位置（真正的位移）
            target.Position = destination;

            // 中断寻路
            target.pather?.StopDead();

            // 中断所有任务
            target.jobs?.StopAll(false, true);

            // 附加眩晕
            if (config.knockbackStunTicks > 0 && target.stances?.stunner != null)
            {
                target.stances.stunner.StunFor(config.knockbackStunTicks, instigator, false, true);
            }

            // ========== 视觉特效 ==========
            if (config.knockbackShowFleck && target.Spawned)
            {
                // 气浪特效
                FleckMaker.ThrowAirPuffUp(target.DrawPos, target.Map);
            }

            return true;
        }

        /// <summary>
        /// 点火效果：让目标着火（原版火焰机制）
        ///
        /// 调用原版 FireUtility.TryAttachFire：
        /// - 给目标挂上一个 Fire 附着物（ThingDefOf.Fire），火焰大小由 fireSize 控制
        /// - 原版 API 内部已自动处理：
        ///   1. CanEverAttachFire 检查（不可燃目标自动跳过）
        ///   2. 已着火检查（目标已着火时不会重复叠加）
        ///   3. 对 Pawn 会中断其当前任务并计入"着火次数"记录
        /// - 参考实用特性模组"炎噬"（PP_FlameTouch）的实现方式
        /// </summary>
        /// <param name="target">被点火的目标</param>
        /// <param name="instigator">攻击者（点火者）</param>
        /// <param name="config">效果配置</param>
        /// <returns>是否成功触发点火</returns>
        private bool TryIgniteFire(Pawn target, Pawn instigator, HediffEffectConfig config)
        {
            // ========== 基础防御性检查 ==========
            if (target == null || target.Dead)
            {
                return false;
            }

            // 目标必须已生成且在地图上（否则无法附着 Fire）
            if (!target.Spawned || target.Map == null)
            {
                return false;
            }

            // ========== 执行点火 ==========
            // 原版 API 内部已检查可燃性和是否已着火，这里直接调用
            FireUtility.TryAttachFire(target, config.fireSize, instigator);
            return true;
        }
    }
}

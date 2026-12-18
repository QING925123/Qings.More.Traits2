using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    public partial class TraitHediffRuntimeInstance : IExposable
    {
        #region 目标验证

        /// <summary>
        /// 验证目标是否有效
        /// </summary>
        private bool IsValidTarget(Pawn target, HediffApplicationConfig config, bool isForced = false)
        {
            // 修复说明：强制模式下跳过Spawned检查
            // 原因：角色编辑器操作或某些初始化场景下，Pawn可能尚未Spawned
            // 但仍需要立即赋予健康状态（如带有everCurableByItem=false的永久状态）
            if (target.Dead) return false;
            if (!isForced && !target.Spawned) return false;
            
            // 强制模式下跳过地图检查（用于游戏初始化阶段）
            if (!isForced && target.Map != pawn.Map) return false;

            // 1. 生命阶段过滤
            var stages = config.DevelopmentalStages;
            if (stages != null && !stages.Contains(target.DevelopmentalStage)) return false;

            // 2. 机械族过滤
            if (config.onlyAffectMechanoids && !target.RaceProps.IsMechanoid) return false;

            // 2.1 机械体归属过滤：仅影响"本特性持有者控制的机械体"
            //     归属判定使用原版 Overseer 关系（等价于 pawn.mechanitor.OverseenPawns 的全体下属机械体）
            //     非机械族、或监工不是本人（无主机械体、其他机械师的机械体）一律不生效
            if (config.onlyOwnedMechanoids)
            {
                // 生物科技未激活时不存在机械师体系，直接不生效
                if (!ModsConfig.BiotechActive) return false;
                if (!target.RaceProps.IsMechanoid) return false;
                if (target.GetOverseer() != pawn) return false;

                // 归属判定已经足够严格，直接放行；
                // 同时避免后续"仅给囚犯/奴隶"等分支把非本人控制的机械体误判为有效目标
                return true;
            }

            // 3. 奴隶/囚犯特殊处理
            bool isPrisoner = target.IsPrisonerOfColony;
            bool isSlave = target.IsSlaveOfColony;

            // "仅给"条件优先
            if (config.onlyGiveToPrisoners && !isPrisoner) return false;
            if (config.onlyGiveToSlaves && !isSlave) return false;

            // "不给"条件
            if (config.dontGiveToPrisoners && isPrisoner) return false;
            if (config.dontGiveToSlaves && isSlave) return false;

            // 4. 如果是"仅给囚犯/奴隶"模式，跳过动物和派系过滤
            if (config.onlyGiveToPrisoners || config.onlyGiveToSlaves)
            {
                if (target == pawn) return config.affectSelf;
                return true;  // 直接通过，因为已经通过了onlyGiveTo检查
            }

            // 5. 动物过滤（只在非"仅给"模式下生效）
            if (!config.affectAnimals && target.RaceProps.Animal) return false;

            // 自身检查
            if (target == pawn) return config.affectSelf;

            // 全局影响
            if (config.affectEveryone) return true;

            // 6. 派系过滤
            if (config.affectAllies && (target.Faction == pawn.Faction || (pawn.Faction != null && !target.HostileTo(pawn.Faction)))) return true;
            if (config.affectEnemies && pawn.Faction != null && target.HostileTo(pawn.Faction)) return true;

            return false;
        }

        /// <summary>
        /// 获取目标身体部位
        /// </summary>
        private BodyPartRecord GetTargetBodyPart(Pawn target, HediffApplicationConfig config)
        {
            if (config.targetBodyPart != null)
            {
                return target.RaceProps.body.AllParts.FirstOrDefault(x => x.def == config.targetBodyPart);
            }
            else if (config.randomBodyPart)
            {
                // 使用联机兼容的确定性随机选择，确保联机同步
                return MPSafeRandom.SelectFromList(target.RaceProps.body.AllParts, target, "RuntimeInstance_BodyPart");
            }
            return null;
        }

        /// <summary>
        /// 检查所有配置的健康状态是否已正确赋予
        /// 用于待刷新队列判断是否可以移除该Pawn的待处理记录
        /// </summary>
        public bool AreAllHediffsApplied()
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return true;
            if (pawn.health?.hediffSet == null) return false;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                if (!config.affectSelf) continue; // 只检查自身效果
                if (config.IsRadiusEffect || config.activateOnKill) continue; // 跳过特殊模式

                // 如果配置了applyOnce且已记录，视为已赋予
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef)) continue;

                // 检查是否存在该健康状态
                if (!pawn.SafeHasHediff(config.hediffDef))
                {
                    return false; // 缺少至少一个状态
                }
            }

            return true;
        }

        /// <summary>
        /// 校验条件性健康状态（专用于存档加载后的清理）
        /// 只处理 NeedsContinuousCheck=true 的配置，确保条件不满足时移除对应状态
        ///
        /// 使用场景：存档加载时调用，修复Tick(true)强制模式导致的残留问题
        /// 返回值：本次校验中移除的健康状态数量
        /// </summary>
        public int ValidateConditionalHediffs()
        {
            if (pawn == null || pawn.Dead || extension?.hediffApplications == null) return 0;
            if (pawn.Map == null) return 0; // 没有地图时无法检查殖民地条件

            int removedCount = 0;

            foreach (var config in extension.hediffApplications)
            {
                if (config?.hediffDef == null) continue;
                if (!config.NeedsContinuousCheck) continue; // 只处理需要持续检查的配置
                if (config.applyOnce && appliedOnceHediffs.Contains(config.hediffDef)) continue; // 跳过已一次性赋予的

                bool isSelfManaged = IsSelfManagedHediff(config.hediffDef);

                // 常规自身效果：检查条件是否仍然满足
                if (config.affectSelf && !isSelfManaged && !config.IsRadiusEffect && !config.activateOnKill)
                {
                    // 检查角色身上是否存在该健康状态
                    bool hasHediff = pawn.health?.hediffSet?.HasHediff(config.hediffDef) ?? false;

                    if (hasHediff)
                    {
                        // 存在该状态，重新验证条件
                        if (!CheckConditions(config))
                        {
                            // 条件不满足，移除健康状态
                            // 使用宽松模式：不检查来源标记，因为旧存档中的状态可能没有来源信息
                            RemoveHediffFromPawnLoose(pawn, config.hediffDef);
                            removedCount++;
                        }
                    }
                }

                // 范围效果：清理超出范围或失效的目标
                if (config.IsRadiusEffect && !isSelfManaged)
                {
                    // 校验只读取已有目标；未命中时无需为该配置创建集合。
                    if (affectedPawns == null || !affectedPawns.TryGetValue(config.hediffDef, out var set) ||
                        set == null || set.Count == 0) continue;
                    List<Pawn>? toRemove = null;
                    foreach (var target in set)
                    {
                        // 安全检查：目标必须有效且拥有该健康状态
                        if (target == null || !target.SafeHasHediff(config.hediffDef))
                            continue;

                        // 检查目标是否仍在有效范围内
                        bool isValid = target.Map == pawn.Map && !target.Dead;

                        if (config.effectRadius > 0 && isValid && pawn.Position.IsValid)
                        {
                            isValid = target.Position.DistanceTo(pawn.Position) <= config.effectRadius;
                        }

                        if (!isValid)
                        {
                            (toRemove ??= []).Add(target);
                        }
                    }

                    if (toRemove == null) continue;
                    // 批量移除失效目标（在遍历完成后执行）
                    foreach (var invalidTarget in toRemove)
                    {
                        RemoveHediffFromPawnLoose(invalidTarget, config.hediffDef);
                        set.Remove(invalidTarget);
                        removedCount++;
                    }
                }
            }

            return removedCount;
        }

        #endregion
    }
}

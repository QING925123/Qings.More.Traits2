using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    internal static partial class QING_TraitRewardExecutor
    {
        // ─────────────────────────────────────────────────────────────
        // 由 TraitRewardExecutor_通用奖励执行器.cs（原 3701 行）按区段拆出。
        // 本文件：死亡衍生奖励——尸体复苏（CorpseRise）与分裂（Divide）两条完整链路。
        // 拆分方式为 partial 同一类型：private 成员跨文件仍可互访，
        // 因此本次拆分未改动任何可见性、控制流与业务逻辑。
        // ─────────────────────────────────────────────────────────────


        // ==================== 尸体/死亡类奖励执行器（CorpseRise / Divide） ====================
        // ==================================================================================
        // 一、尸体复苏 CorpseRise —— 死亡后站起来
        // ----------------------------------------------------------------------------------
        // 【设计要点】
        //  1. 触发时刻：HediffComp_DeathEffectManager.Notify_PawnDied。此时 pawn.Spawned == false，
        //     但 pawn.PositionHeld / MapHeld 仍有效，且 pawn.Corpse 已经落图。
        //  2. 「尸体是唯一资源」零冲突机制：复活由 ResurrectionUtility.TryResurrect 完成，
        //     它内部会先执行 corpse.InnerPawn = null; corpse.Destroy()，
        //     因此任何后来者只要检查 corpse?.InnerPawn == null 就会自然跳过 ——
        //     与 Alpha Genes 的 raise shambler 等第三方同类效果天然不叠加（原版 GasUtility 同款写法）。
        //  3. 无 DLC 安全：Anomaly 未激活时 Shambler / Mutant 模式静默跳过，绝不写红字；
        //     所有 Def 引用一律用 defName 字符串 + GetNamedSilentFail 运行期解析。
        // ==================================================================================

        /// <summary>
        /// 执行「尸体复苏」奖励（通用奖励 CorpseRise 入口）
        /// </summary>
        /// <param name="reward">奖励配置</param>
        /// <param name="traitHolder">死亡的角色（本奖励固定作用于死者本人）</param>
        public static void ExecuteCorpseRiseReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (reward == null || !reward.IsValid || traitHolder == null) return;

            // 地图与位置：优先取尸体（世界远行队等情况没有地图，直接跳过）
            Map map = traitHolder.Corpse?.MapHeld ?? traitHolder.MapHeld ?? traitHolder.Map;
            if (map == null) return;

            CorpseRiseParams parms = CorpseRiseParams.FromConfig(reward);
            if (parms == null) return;

            // 延时复苏：交给统一 Tick 调度器驱动的队列，尸体先静置一段时间再站起来
            if (reward.corpseRiseDelayTicks > 0)
            {
                GameComponent_QINGCorpseRiseManager.Enqueue(traitHolder, parms, reward.corpseRiseDelayTicks);
                return;
            }

            DoCorpseRise(traitHolder, parms);
        }

        /// <summary>
        /// 真正执行复苏（延时队列到点后也会调用这里，保证逻辑只有一份）
        /// </summary>
        /// <param name="pawn">待复苏的角色</param>
        /// <param name="parms">复苏参数快照</param>
        /// <returns>true 表示已处理（复苏成功或本来就无需处理）；false 表示被守卫拦下</returns>
        internal static bool DoCorpseRise(Pawn pawn, CorpseRiseParams parms) =>
            DoCorpseRiseCore(pawn, parms, null);

        // 仅队列紧接着检查死者及尸体后使用，不跨刻持有或缓存尸体。
        internal static bool DoCorpseRiseCore(Pawn pawn, CorpseRiseParams parms, Corpse checkedCorpse, bool requireOriginalCorpse = false)
        {
            using var sample = PerfMonitor.Measure(PerfModule.RiseExecute);
            if (pawn == null || parms == null) return false;

            // 【守卫 0】角色已经活着（例如被别的效果救活）→ 视为处理完毕
            if (checkedCorpse == null && !pawn.Dead) return true;

            // 【守卫 1】第三方冲突黑名单：身上有指定 Hediff 时主动退让
            if (parms.skipIfHediff != null && parms.skipIfHediff.Count > 0 && pawn.health?.hediffSet != null)
            {
                // 黑名单查询可能经过其他模组，查询后继续确认实时尸体。
                if (!requireOriginalCorpse) checkedCorpse = null;
                for (int i = 0; i < parms.skipIfHediff.Count; i++)
                {
                    string hediffName = parms.skipIfHediff[i];
                    if (string.IsNullOrEmpty(hediffName)) continue;
                    HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(hediffName);
                    if (hediffDef != null && pawn.health.hediffSet.HasHediff(hediffDef))
                    {
                        if (Qing_Mod.Settings?.ShowDebugLog == true)
                            LogUtil.Message($"[CorpseRise] {pawn.LabelShort} 命中冲突黑名单 {hediffName}，跳过复苏");
                        return false;
                    }
                }
            }

            // 【守卫 2】尸体是唯一资源：已被别人消耗 / 未落图 → 静默跳过（零冲突的核心）
            Corpse corpse = checkedCorpse;
            if (corpse == null)
            {
                corpse = pawn.Corpse;
                if (corpse == null || corpse.Destroyed || corpse.InnerPawn == null) return false;
            }
            if (corpse.MapHeld == null) return false;

            // 【守卫 3】模式环境可用性（缺 DLC 时静默跳过，不报错）
            if (!IsCorpseRiseModeAvailable(parms, out MutantDef mutantDef)) return false;

            bool success = false;
            using (PerfMonitor.Measure(PerfModule.RiseNative))
            switch (parms.mode)
            {
                case CorpseRiseMode.Resurrect:
                    {
                        using var revival = PerfMonitor.MeasurePhases(PerfModule.RiseResurrect, pawn);
                        success = ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams
                        {
                            noLord = true,
                            removeDiedThoughts = false,
                            invisibleStun = true
                        });
                        break;
                    }
                case CorpseRiseMode.Mutant:
                    {
                        // 保留变异前复活的原版参数默认值。
                        using (PerfMonitor.MeasurePhases(PerfModule.RiseResurrect, pawn))
                            success = ResurrectionUtility.TryResurrect(pawn, new ResurrectionParams
                            {
                                noLord = true,
                                removeDiedThoughts = false
                            });

                        // 变异体会自行处理装备与腐烂度（原版 SetFreshPawnAsMutant 行为）
                        if (success)
                        {
                            using var conversion = PerfMonitor.Measure(PerfModule.RiseMutant);
                            MutantUtility.SetFreshPawnAsMutant(pawn, mutantDef);
                        }
                        break;
                    }
                default:
                    {
                        // 复苏为蹒跚者：走原版 MutantUtility，自带升起动画、音效与特效
                        // 原版 GasUtility 同款防重：已经是蹒跚者/变异体时不动手
                        bool eligible;
                        using (PerfMonitor.Measure(PerfModule.RiseEligibility))
                            eligible = ModsConfig.AnomalyActive
                                && !pawn.health.hediffSet.HasHediff(HediffDefOf.Shambler)
                                && MutantUtility.CanResurrectAsShambler(corpse, parms.ignoreIndoors);
                        if (eligible)
                        {
                            Faction shamblerFaction;
                            using (PerfMonitor.Measure(PerfModule.RiseFaction))
                                shamblerFaction = ResolveCorpseRiseFaction(parms, pawn);
                            using var shambler = PerfMonitor.MeasurePhases(PerfModule.RiseShambler, pawn);
                            // 资格与阵营查询可能经过外部补丁，真正调用前再核对原尸体。
                            if (requireOriginalCorpse && (!pawn.Dead || pawn.Corpse != corpse
                                || corpse.Destroyed || corpse.InnerPawn != pawn || corpse.MapHeld == null))
                                return false;
                            MutantUtility.ResurrectAsShambler(pawn, parms.lifespanTicks, shamblerFaction);
                            success = !requireOriginalCorpse
                                || (!pawn.Dead && pawn.health.hediffSet.HasHediff(HediffDefOf.Shambler));
                        }
                        break;
                    }
            }

            using var afterRise = PerfMonitor.Measure(PerfModule.RiseAfter);
            if (!success) return false;
            QingDeathFxAPI.Play(parms.deathFx, pawn.Map, pawn.Position);
            PerfMonitor.Add(PerfCounter.RiseSuccess);

            // 附加奖励：额外基因（需 Biotech）
            if (!string.IsNullOrEmpty(parms.extraGeneName) && ModsConfig.BiotechActive && pawn.genes != null)
            {
                using var geneSample = PerfMonitor.Measure(PerfModule.RiseGene);
                GeneDef geneDef = DefDatabase<GeneDef>.GetNamedSilentFail(parms.extraGeneName);
                if (geneDef != null) pawn.genes.AddGene(geneDef, true);
            }

            // 阵营归属：Shambler 模式已在 ResurrectAsShambler 内部处理，这里只兜底其余模式
            if (parms.mode != CorpseRiseMode.Shambler)
            {
                using var factionSample = PerfMonitor.Measure(PerfModule.RiseFaction);
                Faction faction = ResolveCorpseRiseFaction(parms, pawn);
                if (faction != null && pawn.Faction != faction) pawn.SetFaction(faction);
            }

            // 复活特效：奖励配置了 EffecterDef 才播放（命不该绝配置了 QING_Effecter_CorpseRise）
            if (!string.IsNullOrEmpty(parms.effecterDefName))
            {
                PlayCorpseRiseEffect(pawn, parms.effecterDefName);
            }

            return true;
        }

        /// <summary>复活特效的维持时长（tick）</summary>
        private const int CorpseRiseEffectTicks = 180;

        /// <summary>
        /// 在复活后的角色位置播放一次可见特效。EffecterDef 缺失时静默跳过，不阻断复活流程。
        /// </summary>
        private static void PlayCorpseRiseEffect(Pawn pawn, string effecterDefName)
        {
            if (pawn == null || string.IsNullOrEmpty(effecterDefName)) return;

            Map map = pawn.MapHeld ?? pawn.Map;
            if (map == null) return;

            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamedSilentFail(effecterDefName);
            if (effecterDef == null)
            {
                if (Qing_Mod.Settings?.ShowDebugLog == true)
                    LogUtil.Message($"[CorpseRise] 复活特效定义缺失: {effecterDefName}");
                return;
            }

            Effecter effecter = effecterDef.Spawn();
            TargetInfo target = new TargetInfo(pawn.PositionHeld, map);
            effecter.Trigger(target, target);
            map.effecterMaintainer.AddEffecterToMaintain(effecter, pawn.PositionHeld, CorpseRiseEffectTicks);
        }

        /// <summary>
        /// 判断某种复苏模式在当前环境下是否可用（缺 DLC / 缺 Def 时返回 false，由调用方静默跳过）
        /// </summary>
        private static bool IsCorpseRiseModeAvailable(CorpseRiseParams parms, out MutantDef mutantDef)
        {
            mutantDef = null;
            // 强制要求 Anomaly 时统一拦截
            if (parms.requireAnomaly && !ModsConfig.AnomalyActive) return false;

            switch (parms.mode)
            {
                case CorpseRiseMode.Resurrect:
                    return true;                        // 核心功能，任何环境可用
                case CorpseRiseMode.Mutant:
                    if (!ModsConfig.AnomalyActive || string.IsNullOrEmpty(parms.mutantDefName)) return false;
                    mutantDef = DefDatabase<MutantDef>.GetNamedSilentFail(parms.mutantDefName);
                    return mutantDef != null;
                default:
                    return ModsConfig.AnomalyActive;    // Shambler 模式依赖 Anomaly
            }
        }

        /// <summary>
        /// 解析复苏后的阵营归属
        /// </summary>
        /// <param name="parms">复苏参数</param>
        /// <param name="pawn">死者</param>
        /// <returns>目标阵营；返回 null 表示「交给原版处理」</returns>
        private static Faction ResolveCorpseRiseFaction(CorpseRiseParams parms, Pawn pawn)
        {
            switch (parms.factionMode)
            {
                case CorpseRiseFaction.TraitHolder:
                    return pawn?.Faction;
                case CorpseRiseFaction.Player:
                    return Faction.OfPlayer;
                case CorpseRiseFaction.Hostile:
                    return FindRandomHostileFaction(pawn?.Faction ?? Faction.OfPlayer, pawn);
                case CorpseRiseFaction.FactionDef:
                    {
                        if (string.IsNullOrEmpty(parms.factionDefName)) return null;
                        FactionDef factionDef = DefDatabase<FactionDef>.GetNamedSilentFail(parms.factionDefName);
                        return factionDef == null ? null : Find.FactionManager.FirstFactionOfDef(factionDef);
                    }
                default:
                    return null;    // Default：蹒跚者走 MutantDef.defaultFaction，其余保持原阵营
            }
        }

        [ThreadStatic] private static List<Faction> spareHostileFactions;

        /// <summary>
        /// 随机挑一个与参照阵营敌对的派系（用于「分裂为敌对阵营的老鼠」这类配置）
        /// </summary>
        private static Faction FindRandomHostileFaction(Faction against, Pawn seedPawn)
        {
            Faction reference = against ?? Faction.OfPlayer;
            if (reference == null || Find.FactionManager == null) return null;

            // 借出即摘下，HostileTo 或随机选择重入时另取缓冲。保持候选顺序与随机调用完全一致。
            var candidates = spareHostileFactions ?? [];
            spareHostileFactions = null;
            try
            {
                foreach (Faction faction in Find.FactionManager.AllFactionsListForReading)
                {
                    if (faction == null || faction.IsPlayer || faction.defeated) continue;
                    if (faction.HostileTo(reference)) candidates.Add(faction);
                }

                // 联机兼容：替换 RandomElement，确保两端挑到同一个敌对派系
                return candidates.Count > 0
                    ? MPSafeRandom.SelectFromList(candidates, seedPawn, "RandomHostileFaction")
                    : null;
            }
            finally
            {
                candidates.Clear();
                spareHostileFactions = candidates;
            }
        }

        // ==================================================================================
        // 二、死亡分裂 Divide —— 死亡时炸出一群角色
        // ----------------------------------------------------------------------------------
        // 镜像原版 Verse/DeathActionWorker_Divide 的实现，但解除了「只能挂在 RaceProps.deathAction」
        // 的限制，改为可挂在特性 / 基因 / Hediff 上的通用奖励。
        // 分裂体阵营可配置：TraitHolder（与死者同阵营，原版行为）/ Entities（血肉兽阵营，
        // 与所有人敌对 = 不分敌我）/ Player / Hostile（随机敌对派系，例如海盗）/ FactionDef。
        // ==================================================================================

        /// <summary>
        /// 执行「死亡分裂」奖励（通用奖励 Divide 入口）
        /// </summary>
        public static void ExecuteDivideReward(TraitRewardConfig reward, Pawn deadPawn)
        {
            if (reward == null || !reward.IsValid || deadPawn == null) return;

            // 无 DLC 安全：要求 Anomaly 时直接跳过；未要求也会在飞扑/爆浆处自动降级
            if (reward.divideRequireAnomaly && !ModsConfig.AnomalyActive) return;

            // 尸体是唯一资源：已被复活等效果消耗则静默跳过
            Corpse corpse = deadPawn.Corpse;
            if (corpse == null || corpse.Destroyed || corpse.InnerPawn == null) return;

            Map map = corpse.MapHeld;
            if (map == null) return;
            IntVec3 position = corpse.PositionHeld;

            // 解析分裂体种类（缺失本体/DLC 的 defName 会被静默剔除）
            List<PawnKindDef> randomKinds = ResolvePawnKindList(reward.dividePawnKindOptions);
            List<PawnKindDef> forcedKinds = ResolvePawnKindList(reward.dividePawnKindAdditionalForced);
            if (randomKinds.Count == 0 && forcedKinds.Count == 0) return;

            Faction faction = ResolveDivideFaction(reward, deadPawn);
            List<Pawn> spawnedChildren = [];

            // ① 随机部分（原版 dividePawnCount + dividePawnKindOptions）
            if (randomKinds.Count > 0)
            {
                // 联机兼容：IntRange.RandomInRange 内部是 Rand.RangeInclusive，改为确定性随机
                int count = Mathf.Max(1, MPSafeRandom.RangeInclusive(
                    reward.dividePawnCount.min, reward.dividePawnCount.max, deadPawn, "DividePawnCount"));
                for (int i = 0; i < count; i++)
                {
                    // 联机兼容：替换 RandomElement，index 用循环变量 i，保证同一 tick 内每个分裂体抽到不同种类
                    Pawn child = GenerateDivideChild(
                        MPSafeRandom.SelectFromList(randomKinds, deadPawn, "DivideKindPick", i), faction, deadPawn);
                    if (child == null) continue;
                    if (SpawnDivideChild(child, deadPawn, position, map, reward))
                        spawnedChildren.Add(child);
                }
            }

            // ② 必定生成部分（原版 dividePawnKindAdditionalForced）
            for (int i = 0; i < forcedKinds.Count; i++)
            {
                Pawn child = GenerateDivideChild(forcedKinds[i], faction, deadPawn);
                if (child == null) continue;
                if (SpawnDivideChild(child, deadPawn, position, map, reward))
                    spawnedChildren.Add(child);
            }

            if (spawnedChildren.Count == 0) return;
            QingDeathFxAPI.Play(reward.deathFx, map, position);

            // ③ 视觉：血肉爆浆（无 Anomaly 时降级为普通血污，绝不报错）
            if (reward.divideMeatSplatter)
            {
                // 联机兼容：同上，血污数量也用确定性随机
                int filthCount = Mathf.Max(1, MPSafeRandom.RangeInclusive(
                    reward.divideFilthCount.min, reward.divideFilthCount.max, deadPawn, "DivideFilthCount"));
                if (ModsConfig.AnomalyActive)
                {
                    FleshbeastUtility.MeatSplatter(filthCount, position, map, FleshbeastUtility.ExplosionSizeFor(deadPawn));
                    FilthMaker.TryMakeFilth(position, map, ThingDefOf.Filth_TwistedFlesh);
                }
                else
                {
                    for (int i = 0; i < filthCount; i++)
                        FilthMaker.TryMakeFilth(position, map, ThingDefOf.Filth_Blood);
                }
            }

            // ④ 消耗尸体（与「尸体复苏」互斥的机制根据：谁先动手谁生效）
            if (reward.divideDestroyCorpse && !corpse.Destroyed)
            {
                HediffComp_DeathEffectManager.RememberDivisionSite(deadPawn, map, position);
                corpse.Destroy();
            }

            // ⑤ 敌对阵营且开启开关时，补建袭击 Lord
            //    【注意】死亡触发点已过 Pawn.Kill 的 Notify_PawnLost，GetLord() 恒为 null，
            //    原版 Divide 依赖的 prevLord 在此场景不可得，因此必须自己新建。
            if (reward.divideJoinAssaultLord && spawnedChildren.Count > 0
                && faction != null && !faction.IsPlayer && map.lordManager != null)
            {
                LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction), map, spawnedChildren);
            }
        }

        /// <summary>
        /// 解析分裂体阵营归属
        /// </summary>
        private static Faction ResolveDivideFaction(TraitRewardConfig reward, Pawn deadPawn)
        {
            switch (reward.divideFaction)
            {
                // 无阵营：返回 null。PawnGenerationRequest 的 faction 参数允许为 null，
                // 原版 WildAnimalSpawner 生成野生动物走的就是这条路径，不会报错。
                case DivideFaction.None:
                    return null;
                case DivideFaction.Entities:
                    // 血肉兽的传统归属：实体阵营，与所有人类派系敌对（即「不分敌我」）
                    return ModsConfig.AnomalyActive ? Faction.OfEntities : deadPawn?.Faction;
                case DivideFaction.Player:
                    return Faction.OfPlayer;
                case DivideFaction.Hostile:
                    return FindRandomHostileFaction(deadPawn?.Faction ?? Faction.OfPlayer, deadPawn) ?? deadPawn?.Faction;
                case DivideFaction.FactionDef:
                    {
                        if (string.IsNullOrEmpty(reward.divideFactionDefName)) return deadPawn?.Faction;
                        FactionDef factionDef = DefDatabase<FactionDef>.GetNamedSilentFail(reward.divideFactionDefName);
                        Faction faction = factionDef == null ? null : Find.FactionManager.FirstFactionOfDef(factionDef);
                        return faction ?? deadPawn?.Faction;
                    }
                default:
                    return deadPawn?.Faction;    // 与死者同阵营（原版行为）
            }
        }

        /// <summary>
        /// 把 defName 字符串列表解析成 PawnKindDef 列表（静默剔除解析失败的项）
        /// 【为何用字符串】XML 里直接写 Def 引用时，未安装对应 DLC/Mod 的玩家会在
        /// Def 加载阶段直接报红字；字符串 + GetNamedSilentFail 可以完全静默降级。
        /// </summary>
        private static List<PawnKindDef> ResolvePawnKindList(List<string> defNames)
        {
            List<PawnKindDef> result = [];
            if (defNames == null) return result;

            for (int i = 0; i < defNames.Count; i++)
            {
                string defName = defNames[i];
                if (string.IsNullOrEmpty(defName)) continue;

                PawnKindDef kindDef = DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
                if (kindDef != null) result.Add(kindDef);
            }

            return result;
        }

        /// <summary>
        /// 生成一个分裂体角色（与原版 Divide 相同的生成参数）
        /// </summary>
        private static Pawn GenerateDivideChild(PawnKindDef kindDef, Faction faction, Pawn parent)
        {
            if (kindDef == null) return null;

            try
            {
                PawnGenerationRequest request = new PawnGenerationRequest(
                    kindDef,
                    faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    allowDead: false,
                    allowDowned: false,
                    canGeneratePawnRelations: true,
                    mustBeCapableOfViolence: false,
                    fixedBiologicalAge: 0f);

                return PawnGenerator.GeneratePawn(request);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[Divide] 生成分裂体 {kindDef.defName} 失败: {ex}");
                return null;
            }
        }

        /// <summary>
        /// 把分裂体放到地图上（飞扑入场 / 记录母体来源 / 出生附加效果）
        /// 【顺序说明】Hediff 在地图落地前附加（Hediff 与位置无关，最安全）；
        /// 狂暴精神状态放在最后启动（此时 pawn 已进入地图，精神状态才能正常接管行为树）。
        /// </summary>
        private static bool SpawnDivideChild(Pawn child, Pawn parent, IntVec3 position, Map map, TraitRewardConfig reward)
        {
            if (child == null || map == null) return false;

            // ① 出生附加 Hediff（例如「狂暴症」Scaria）
            ApplyDivideChildHediffs(child, reward);

            try { GenSpawn.Spawn(child, position, map, WipeMode.VanishOrMoveAside); }
            catch (Exception ex) { LogUtil.Error($"[Divide] 分裂体落地失败: {ex}"); }
            if (!child.Spawned) return false;

            // 记录「从谁身上分裂出来」，供检视面板显示（Anomaly 专属组件，缺失时自动跳过）
            CompInspectStringEmergence emergence = child.TryGetComp<CompInspectStringEmergence>();
            if (emergence != null) emergence.sourcePawn = parent;

            // 飞扑入场：血肉兽式跳跃出场（无 Anomaly 时退化为原地生成）
            Thing flyer = null;
            if (reward != null && reward.divideSpawnAsFlyer && ModsConfig.AnomalyActive)
            {
                try { flyer = FleshbeastUtility.SpawnPawnAsFlyer(child, map, position); }
                catch (Exception ex) { LogUtil.Error($"[Divide] 飞扑入场失败: {ex}"); }
            }

            // ② 强制猎杀状态（必须在 Spawn 之后：精神状态的寻敌逻辑依赖已进入地图的 pawn）
            ApplyDivideChildManhunter(child, reward);

            // 飞扑会把子体收进已上图的飞行物，此刻子体自身不再 Spawned。
            return child.Spawned || flyer is PawnFlyer { Spawned: true } carrier && carrier.FlyingPawn == child;
        }

        /// <summary>
        /// 给分裂体附加配置里的 Hediff（defName 字符串解析，失败静默跳过，已有同款则跳过）
        /// </summary>
        private static void ApplyDivideChildHediffs(Pawn child, TraitRewardConfig reward)
        {
            if (child == null || child.health == null) return;

            List<string> defNames = reward?.divideAddHediffDefs;
            if (defNames == null || defNames.Count == 0) return;

            for (int i = 0; i < defNames.Count; i++)
            {
                string defName = defNames[i];
                if (string.IsNullOrEmpty(defName)) continue;

                // 缺 DLC / 缺 Mod 时返回 null，静默跳过（与 dividePawnKindOptions 一致的处理）
                HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(defName);
                if (hediffDef == null) continue;

                // 幂等：已经带上了就不再叠加（避免同一 tick 内多次附加导致堆叠异常）
                if (child.health.hediffSet != null && child.health.hediffSet.HasHediff(hediffDef, false)) continue;

                try
                {
                    child.health.AddHediff(hediffDef);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[Divide] 给分裂体附加 Hediff {defName} 失败: {ex}");
                }
            }
        }

        /// <summary>
        /// 让分裂体出生即进入猎杀状态（无敌意阵营时的「狂暴」实现）
        /// 【为何不用 Hediff_Scaria 自动触发】1.7 的 Verse.Hediff_Scaria.TickInterval 只在
        /// 「pawn.IsAnimal && pawn.Faction != null」时自动启动狂暴；无阵营动物会被这条判断漏掉，
        /// 所以这里显式启动。状态选择交回原版 PawnUtility.ManhunterStateFor：
        /// 身上有 Scaria → ManhunterPermanent（永久，直到 5 天后力竭而死）；否则 → Manhunter。
        /// </summary>
        private static void ApplyDivideChildManhunter(Pawn child, TraitRewardConfig reward)
        {
            if (reward == null || !reward.divideForceManhunter) return;
            if (child == null || child.Dead || child.mindState?.mentalStateHandler == null) return;

            // 人类走「狂暴」，动物走「猎杀」——动物用原版 ManhunterStateFor 判定：
            // 身上有 Scaria → ManhunterPermanent（永久），否则 → Manhunter。
            MentalStateDef stateDef = child.RaceProps.Animal
                ? PawnUtility.ManhunterStateFor(child)
                : MentalStateDefOf.BerserkPermanent;
            if (stateDef == null) return;

            try
            {
                child.mindState.mentalStateHandler.TryStartMentalState(
                    stateDef,
                    reason: null,
                    forced: true,
                    forceWake: true,
                    causedByMood: false,
                    otherPawn: null,
                    transitionSilently: true);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[Divide] 启动分裂体猎杀状态失败: {ex}");
            }
        }

        /// <summary>
        /// 取第一个能解析出的分裂体名称，用于状态标签显示
        /// </summary>
        private static string GetFirstResolvedPawnKindLabel(TraitRewardConfig reward)
        {
            if (reward == null) return "";

            string raw = FirstNonEmpty(reward.dividePawnKindOptions);
            PawnKindDef kindDef = string.IsNullOrEmpty(raw) ? null : DefDatabase<PawnKindDef>.GetNamedSilentFail(raw);
            if (kindDef != null) return kindDef.LabelCap.ToString();

            raw = FirstNonEmpty(reward.dividePawnKindAdditionalForced);
            kindDef = string.IsNullOrEmpty(raw) ? null : DefDatabase<PawnKindDef>.GetNamedSilentFail(raw);
            if (kindDef != null) return kindDef.LabelCap.ToString();

            // 未安装对应 DLC/Mod 时退回 defName 原文，至少不显示空白
            return raw ?? "";
        }

        /// <summary>
        /// 取列表中第一个非空字符串
        /// </summary>
        private static string FirstNonEmpty(List<string> list)
        {
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.IsNullOrEmpty(list[i])) return list[i];
            }
            return null;
        }

    }
}

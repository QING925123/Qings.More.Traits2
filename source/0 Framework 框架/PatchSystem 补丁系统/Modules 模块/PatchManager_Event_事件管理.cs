#nullable enable
using HarmonyLib;
using QING_Traits;
using QING_Traits.CacheSystem;
using QING_Traits.ConditionCheckers;
using QING_Traits.PatchSystem.EventSystem;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Verse;
using Verse.AI;

namespace QING_Traits.PatchSystem.Event
{
    /// <summary>
    /// 事件管理模块 - 统一处理所有与事件计数器相关的补丁
    /// 包括：伤害、击杀、吃饭、生病、治疗、建造、社交、采集、研究、睡眠、交易、制作、采矿、修理、烹饪、屠宰等事件
    /// </summary>
    public class PatchManager_Event_事件管理 : IPatchModule
    {
        public string ModuleName => "Event";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注册事件计数器补丁
            RegisterEventCounterPatches(harmony);

            // 注册事件系统拦截器补丁
            RegisterEventSystemPatches(harmony);
        }

        public void Unpatch(Harmony harmony)
        {
            // 移除事件计数器补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage)),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Thing), nameof(Thing.Ingested)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), 
                    [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)]),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(JobDriver_TendPatient), "MakeNewToils"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Frame), nameof(Frame.CompleteConstruction)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(JobDriver_PlantWork), "MakeNewToils"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(ResearchManager), nameof(ResearchManager.FinishProject)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(JobDriver), nameof(JobDriver.Cleanup)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.Close)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Thing), nameof(Thing.Destroy), [typeof(DestroyMode)]),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage), [typeof(DamageInfo)]),
                HarmonyPatchType.Prefix,
                harmony.Id
            );

            // 移除事件系统拦截器补丁
            harmony.Unpatch(
                AccessTools.Method(typeof(Thought), nameof(Thought.MoodOffset)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(ThoughtWorker_PsychicDrone), "CurrentStateInternal"),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(SkillUI), "GetSkillDescription"),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(SkillRecord), nameof(SkillRecord.Interval)),
                HarmonyPatchType.Transpiler,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
                    [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)]),
                HarmonyPatchType.Prefix,
                harmony.Id
            );
            harmony.Unpatch(
                AccessTools.Method(typeof(Quest), nameof(Quest.End)),
                HarmonyPatchType.Postfix,
                harmony.Id
            );
        }

        /// <summary>
        /// 注册事件计数器补丁
        /// </summary>
        private static void RegisterEventCounterPatches(Harmony harmony)
        {
            try
            {
                // 注册所有补丁（使用统一的后缀方法）
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn), nameof(Pawn.PreApplyDamage)),
                    prefix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.PreApplyDamagePrefix))
                );
                
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn), nameof(Pawn.Kill)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.Pawn_Kill_Postfix))
                );
                
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.Ingested)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.IngestedPostfix))
                );
                
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff), 
                        [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)]),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.AddHediffPostfix))
                );
                
                // 治疗工作完成
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver_TendPatient), "MakeNewToils"),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.JobDriver_TendPatient_MakeNewToils_Postfix))
                );
                
                // 建造完成
                harmony.Patch(
                    AccessTools.Method(typeof(Frame), nameof(Frame.CompleteConstruction)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.Frame_CompleteConstruction_Postfix))
                );
                
                // 采集完成
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver_PlantWork), "MakeNewToils"),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.JobDriver_PlantWork_MakeNewToils_Postfix))
                );
                
                // 研究完成
                harmony.Patch(
                    AccessTools.Method(typeof(ResearchManager), nameof(ResearchManager.FinishProject)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.ResearchManager_FinishProject_Postfix))
                );
                
                // DoBill类工作完成（制作/烹饪/修理/屠宰/采矿）- 使用JobDriver基类的Cleanup方法
                // 睡眠（Sleep）由 HediffComp_QING_EventCounter 组件侧自行检测，不在此注册
                harmony.Patch(
                    AccessTools.Method(typeof(JobDriver), nameof(JobDriver.Cleanup)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.JobDriver_Cleanup_Postfix))
                );
                
                // 交易完成
                harmony.Patch(
                    AccessTools.Method(typeof(Dialog_Trade), nameof(Dialog_Trade.Close)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.Dialog_Trade_Close_Postfix))
                );
                
                // 社交互动完成 - 补丁Pawn_InteractionsTracker.TryInteractWith方法
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith)),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.TryInteractWith_Postfix))
                );
                
                // 采矿完成 - 补丁Thing.Destroy方法，检测可矿物被销毁
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.Destroy), [typeof(DestroyMode)]),
                    postfix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.Thing_Destroy_Postfix))
                );
                
                // 采矿伤害记录 - 补丁Thing.TakeDamage方法，记录可矿物受到的伤害
                harmony.Patch(
                    AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage), [typeof(DamageInfo)]),
                    prefix: new HarmonyMethod(typeof(EventCounterPatches), nameof(EventCounterPatches.Thing_TakeDamage_Prefix))
                );
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventCounter] 注册Harmony补丁失败: {ex}");
            }
        }

        /// <summary>
        /// 注册事件系统拦截器补丁
        /// </summary>
        private static void RegisterEventSystemPatches(Harmony harmony)
        {
            try
            {
                // 注册心情值计算补丁
                harmony.Patch(
                    AccessTools.Method(typeof(Thought), nameof(Thought.MoodOffset)),
                    postfix: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.Thought_MoodOffset_Postfix))
                );

                // 注册ThoughtWorker计算补丁
                harmony.Patch(
                    AccessTools.Method(typeof(ThoughtWorker_PsychicDrone), "CurrentStateInternal"),
                    prefix: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.ThoughtWorker_PsychicDrone_Prefix))
                );

                // 注册事件执行补丁（包含 Finalizer 以处理 VTE 兼容性问题）
                harmony.Patch(
                    AccessTools.Method(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute)),
                    postfix: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.IncidentWorker_TryExecute_Postfix)),
                    finalizer: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.IncidentWorker_TryExecute_Finalizer))
                );

                // 注册技能描述构建补丁
                harmony.Patch(
                    AccessTools.Method(typeof(SkillUI), "GetSkillDescription"),
                    postfix: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.SkillUI_GetSkillDescription_Postfix))
                );

                // 注册技能遗忘速度补丁
                harmony.Patch(
                    AccessTools.Method(typeof(SkillRecord), nameof(SkillRecord.Interval)),
                    transpiler: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.SkillRecord_Interval_Transpiler))
                );

                // 注册Hediff添加补丁
                harmony.Patch(
                    AccessTools.Method(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
                        [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)]),
                    prefix: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.Pawn_HealthTracker_AddHediff_Prefix))
                );

                // 注册任务结束补丁
                harmony.Patch(
                    AccessTools.Method(typeof(Quest), nameof(Quest.End)),
                    postfix: new HarmonyMethod(typeof(EventSystemPatches), nameof(EventSystemPatches.Quest_End_Postfix))
                );
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 注册事件系统拦截器补丁失败: {ex}");
            }
        }

        /// <summary>
        /// 事件计数器补丁类
        /// </summary>
        public static class EventCounterPatches
        {
            // 使用 FieldRef 替代 Traverse，消除反射开销，性能更好
            private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> healthTrackerPawnRef =
                AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");
            private static readonly AccessTools.FieldRef<Pawn_InteractionsTracker, Pawn> interactionsTrackerPawnRef =
                AccessTools.FieldRefAccess<Pawn_InteractionsTracker, Pawn>("pawn");

            /// <summary>
            /// PreApplyDamage方法的前缀补丁
            /// 桥接到条件检测系统的公共伤害事件库
            /// </summary>
            public static void PreApplyDamagePrefix(Pawn __instance, ref DamageInfo dinfo)
            {
                // 桥接到公共检测器，由检测器统一处理伤害事件分发
                PawnRecentlyDamagedChecker.NotifyDamageTaken(__instance, dinfo);

                // === 病娇护主狂怒触发检测 ===
                // 当被执念目标受伤时，给施法者（病娇）添加战斗增益
                TryTriggerProtectiveRage(__instance, dinfo);

                
            }

            /// <summary>
            /// 尝试触发病娇的护主狂怒增益
            /// 当被执念目标受到伤害时，施法者获得临时战斗增益
            /// 
            /// 触发条件：
            /// 1. 受伤者必须是被执念目标（拥有执念标记Hediff）
            /// 2. 伤害值必须 > 0（实际造成伤害）
            /// 3. 施法者（病娇）必须存活且在当前地图
            /// 4. 冷却时间：30秒内不重复触发（防止频繁触发）
            /// 
            /// 增益效果（QING_Hediff_BJ_ProtectiveRage）：
            /// - 近战命中率 +25%
            /// - 射击精度 +20%
            /// - 移动速度 +30%
            /// - 受到伤害减免 15%
            /// - 近战伤害倍率 +20%
            /// - 持续时间：1小时（2500 ticks）
            /// </summary>
            private static void TryTriggerProtectiveRage(Pawn target, DamageInfo dinfo)
            {
                // 安全检查
                if (target?.health?.hediffSet == null || target.Dead || target.Destroyed)
                    return;

                // 检查伤害是否有效（>0才触发）
                if (dinfo.Amount <= 0f)
                    return;

                // 检查目标是否有执念标记（静态方法内部已做完整安全检查）
                var obsessionMark = HediffComp_BJ_执念标记.GetObsessionMark(target);
                if (obsessionMark == null)
                    return;

                // 获取施法者（病娇）
                var caster = obsessionMark.ObsessionSource;
                if (caster?.health?.hediffSet == null || caster.Dead || caster.Destroyed)
                    return;

                // 检查冷却时间（30秒 = 500 ticks，防止短时间内频繁触发）
                if (Find.TickManager.TicksGame - obsessionMark.lastRageTriggerTime < 500)
                    return;

                // 获取护主狂怒Hediff定义
                HediffDef rageDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_Hediff_BJ_ProtectiveRage");
                if (rageDef == null)
                {
                    LogUtil.Warning($"[QING_BJ] 无法找到护主狂怒Hediff定义: QING_Hediff_BJ_ProtectiveRage");
                    return;
                }

                // 检查是否已有增益（如果有则刷新持续时间）
                var existingRage = caster.SafeGetFirstHediffOfDef(rageDef);
                if (existingRage != null)
                {
                    // 刷新持续时间：移除旧的再添加新的
                    caster.health.RemoveHediff(existingRage);
                }

                // 添加护主狂怒增益
                var newRage = caster.health.AddHediff(rageDef);
                if (newRage != null)
                {
                    // 更新最后触发时间
                    obsessionMark.lastRageTriggerTime = Find.TickManager.TicksGame;

                    // 日志输出
                    LogUtil.Message($"[QING_BJ] 🔥 {caster.LabelShort}因{target.LabelShort}受伤而进入护主狂怒状态！");

                    // 发送消息通知（仅限玩家阵营）
                    if (caster.Faction == Faction.OfPlayer)
                    {
                        Messages.Message(
                            "QING_BJ.ProtectiveRage".Translate(caster.LabelShort, target.LabelShort),
                            caster,
                            MessageTypeDefOf.PositiveEvent  // 绿色正面消息
                        );
                    }
                }
            }

            /// <summary>
            /// Pawn.Kill方法的后缀补丁
            /// 在击杀敌人时递增击杀计数器（含目标过滤）
            /// </summary>
            public static void Pawn_Kill_Postfix(Pawn __instance, DamageInfo? dinfo)
            {
                if (__instance == null)
                    return;

                // === 病娇执念死亡检测 ===
                // 当被执念的目标死亡时，通知施法者刷新技能
                var obsessionMark = HediffComp_BJ_执念标记.GetObsessionMark(__instance);
                obsessionMark?.NotifyTargetDied();

                // 获取击杀者
                if (dinfo?.Instigator is not Pawn killer)
                    return;

                // 检查击杀者是否有事件计数器组件
                if (killer.health?.hediffSet == null)
                    return;

                // 派发到语义事件总线：补丁只负责识别「发生了一次击杀」这一语义，
                // 计数器遍历与击杀目标过滤（白名单 / 黑名单 / 类型开关）统一交给 PawnCounterEventHandler
                Qing_EventDispatch.NotifyCounter(killer, CounterType.Kill, 1f, __instance);
            }

            /// <summary>
            /// Ingested方法的后缀补丁
            /// 在进食时递增吃饭计数器
            /// </summary>
            public static void IngestedPostfix(Pawn ingester)
            {
                if (ingester == null || ingester.health?.hediffSet == null)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(ingester, CounterType.Eat);
            }

            /// <summary>
            /// AddHediff方法的后缀补丁
            /// 在生病时递增生病计数器
            /// </summary>
            public static void AddHediffPostfix(Pawn_HealthTracker __instance, Hediff hediff)
            {
                if (__instance == null || hediff == null)
                    return;

                // 获取Pawn（使用 FieldRef，性能更好）
                Pawn pawn = healthTrackerPawnRef(__instance);
                if (pawn == null || pawn.health?.hediffSet == null)
                    return;

                // 只计算真正的疾病类健康状态（会引发生病想法的）
                // 原实现使用 isBad 判断范围过宽（包括伤口、毒素、成瘾等）
                // 现改用 makesSickThought，与 RimWorld 原版 ThoughtWorker_Sick 保持一致
                if (!hediff.def.makesSickThought)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(pawn, CounterType.Sick);
            }

            /// <summary>
            /// JobDriver_TendPatient.MakeNewToils方法的后缀补丁
            /// 在完成医疗工作时递增治疗计数器
            /// </summary>
            public static void JobDriver_TendPatient_MakeNewToils_Postfix(JobDriver_TendPatient __instance, ref IEnumerable<Toil> __result)
            {
                if (__instance == null || __result == null)
                    return;

                // 获取工作Pawn
                Pawn worker = __instance.pawn;
                if (worker == null || worker.health?.hediffSet == null)
                    return;

                // 在最后一个Toil添加完成回调
                var toils = __result.ToList();
                if (toils.Count > 0)
                {
                    var lastToil = toils[toils.Count - 1];
                    lastToil.AddFinishAction(() =>
                    {
                        // 派发到语义事件总线（延迟到 toil 结束、治疗真正生效之后才计数）
                        Qing_EventDispatch.NotifyCounter(worker, CounterType.Heal);
                    });
                }

                __result = toils;
            }

            /// <summary>
            /// Frame.CompleteConstruction方法的后缀补丁
            /// 在建造完成时递增建造计数器
            /// </summary>
            public static void Frame_CompleteConstruction_Postfix(Frame __instance, Pawn worker)
            {
                if (__instance == null || worker == null || worker.health?.hediffSet == null)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(worker, CounterType.Build);
            }

            /// <summary>
            /// JobDriver_PlantWork.MakeNewToils方法的后缀补丁
            /// 在采集完成时递增采集计数器
            /// </summary>
            public static void JobDriver_PlantWork_MakeNewToils_Postfix(JobDriver_PlantWork __instance, ref IEnumerable<Toil> __result)
            {
                if (__instance == null || __result == null)
                    return;

                // 获取工作Pawn
                Pawn worker = __instance.pawn;
                if (worker == null || worker.health?.hediffSet == null)
                    return;

                // 在最后一个Toil添加完成回调
                var toils = __result.ToList();
                if (toils.Count > 0)
                {
                    var lastToil = toils[toils.Count - 1];
                    lastToil.AddFinishAction(() =>
                    {
                        // 派发到语义事件总线（延迟到 toil 结束、采集真正生效之后才计数）
                        Qing_EventDispatch.NotifyCounter(worker, CounterType.Harvest);
                    });
                }

                __result = toils;
            }

            /// <summary>
            /// ResearchManager.FinishProject方法的后缀补丁
            /// 在完成研究时递增研究计数器
            /// </summary>
            public static void ResearchManager_FinishProject_Postfix(ResearchManager __instance, ResearchProjectDef proj)
            {
                if (__instance == null || proj == null)
                    return;

                // 获取当前地图的所有殖民者
                var map = Find.CurrentMap;
                if (map == null)
                    return;

                // 【防御性修复】创建副本列表再遍历，防止研究完成时触发特性效果（如添加/移除hediff）
                // 导致 FreeColonistsSpawned 集合被修改而抛出 InvalidOperationException
                var colonists = map.mapPawns.FreeColonistsSpawned.ToList();
                foreach (var pawn in colonists)
                {
                    if (pawn.health?.hediffSet == null)
                        continue;

                    // 派发到语义事件总线：研究完成视为全体殖民者各自的研究事件
                    Qing_EventDispatch.NotifyCounter(pawn, CounterType.Research);
                }
            }

            /// <summary>
            /// JobDriver.Cleanup方法的后缀补丁
            /// 在DoBill类工作（制作/烹饪/修理/屠宰/采矿）完成时递增相应计数器
            /// 注意：睡眠（Sleep）不在此处处理，由 HediffComp_QING_EventCounter 在组件侧检测"入睡"上升沿，
            /// 因为原版 JobDriver_LayDown 的任务永远不会以 JobCondition.Succeeded 结束
            /// </summary>
            public static void JobDriver_Cleanup_Postfix(JobDriver __instance, JobCondition condition)
            {
                if (__instance == null || condition != JobCondition.Succeeded)
                    return;

                // 获取Pawn
                Pawn pawn = __instance.pawn;
                if (pawn == null || pawn.health?.hediffSet == null)
                    return;

                // 先解析出本次 DoBill 工作对应的计数器类型（无法归类则为 null）
                CounterType? resolvedType = ResolveDoBillCounterType(__instance);
                if (!resolvedType.HasValue)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(pawn, resolvedType.Value);
            }

            /// <summary>
            /// 解析 DoBill 类工作（制作 / 烹饪 / 修理 / 屠宰 / 采矿）对应的计数器类型。
            /// 判定规则与改造前逐条保持一致：
            /// 仅当 bill 与 recipe 均存在时才归类；Crafting 技能 → 制作、Cooking 技能 → 烹饪、
            /// 配方名含 repair → 修理、含 butcher/slaughter → 屠宰、Mining 技能或配方名含 mine → 采矿。
            /// 睡眠（Sleep）不在此处处理，由 HediffComp_QING_EventCounter 在组件侧检测「入睡」上升沿，
            /// 因为原版 JobDriver_LayDown 的任务永远不会以 JobCondition.Succeeded 结束。
            /// </summary>
            private static CounterType? ResolveDoBillCounterType(JobDriver jobDriver)
            {
                if (jobDriver is not JobDriver_DoBill doBillDriver)
                    return null;

                var bill = doBillDriver.BillGiver?.BillStack?.Bills?.FirstOrDefault();
                if (bill?.recipe == null)
                    return null;

                var workSkill = bill.recipe.workSkill;
                string recipeDefName = bill.recipe.defName.ToLower();

                if (workSkill != null && workSkill.defName == "Crafting")
                    return CounterType.Craft;

                if (workSkill != null && workSkill.defName == "Cooking")
                    return CounterType.Cook;

                if (recipeDefName.Contains("repair"))
                    return CounterType.Repair;

                if (recipeDefName.Contains("butcher") || recipeDefName.Contains("slaughter"))
                    return CounterType.Butcher;

                if ((workSkill != null && workSkill.defName == "Mining") || recipeDefName.Contains("mine"))
                    return CounterType.Mine;

                return null;
            }

            /// <summary>
            /// Dialog_Trade.Close方法的后缀补丁
            /// 在完成交易时递增交易计数器
            /// </summary>
            public static void Dialog_Trade_Close_Postfix(Dialog_Trade __instance)
            {
                if (__instance == null)
                    return;

                // 获取交易谈判者
                Pawn playerNegotiator = TradeSession.playerNegotiator;
                if (playerNegotiator == null || playerNegotiator.health?.hediffSet == null)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(playerNegotiator, CounterType.Trade);
            }

            /// <summary>
            /// Pawn_InteractionsTracker.TryInteractWith方法的后缀补丁
            /// 在社交互动成功时递增社交计数器
            /// 参考热络特性的实现
            /// </summary>
            public static void TryInteractWith_Postfix(Pawn_InteractionsTracker __instance, bool __result)
            {
                // 如果社交互动失败，直接返回
                if (!__result)
                    return;

                // 获取发起社交的Pawn（使用 FieldRef，性能更好）
                Pawn initiator = interactionsTrackerPawnRef(__instance);
                if (initiator == null || initiator.health?.hediffSet == null)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(initiator, CounterType.Social);
            }

            /// <summary>
            /// 静态字典：记录可矿物最后受到的伤害信息
            /// </summary>
            private static readonly Dictionary<Thing, DamageInfo> lastDamageInfo = [];

            #region ICacheManager 桥接实现

            /// <summary>
            /// ICacheManager 接口实现的嵌套类
            /// 让采矿伤害记录接入 CacheRegistry 的统一生命周期（读档 / 开新档时清空）
            ///
            /// 为什么必须清：字典键是 Thing 引用，残留会让整个旧地图无法被 GC 回收
            /// （读档丢弃地图时不会触发 Thing.Destroy，补丁本身的清理只能覆盖「被摧毁」这一条路径）。
            /// </summary>
            private sealed class CacheManagerImpl : QingCacheManagerBase
            {
                /// <summary>
                /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
                /// </summary>
                public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

                public override string CacheName => "MiningDamageRecord";

                public override int ItemCount => lastDamageInfo.Count;

                /// <summary>
                /// 作用域：GameState —— 记录的是本存档内矿物最后被谁打过
                /// </summary>
                public override CacheScope Scope => CacheScope.GameState;

                /// <summary>
                /// 清理优先级：132 —— 记录型字典，无依赖
                /// </summary>
                public override int ClearPriority => 132;

                /// <summary>
                /// 状态存储型缓存：只记录「谁被我挖过」，没有命中率概念
                /// </summary>
                public override bool TracksStatistics => false;

                public override void Clear()
                {
                    lastDamageInfo.Clear();
                }
            }

            #endregion

            /// <summary>
            /// Thing.Destroy方法的后缀补丁
            /// 在可矿物被销毁时递增采矿计数器
            /// </summary>
            public static void Thing_Destroy_Postfix(Thing __instance)
            {
                if (__instance == null)
                    return;

                // 先把记录摘掉，再判其它条件
                // 原因：字典是 static，不随存档释放；而下面任何一个 return 都会让记录永久残留。
                // 地图卸载 / 读档丢弃旧地图时并不一定触发 Thing.Destroy，
                // 残留的 Thing 引用会一直阻止整个旧地图对象被 GC 回收（这就是真实的内存泄漏路径）
                bool hadRecord = lastDamageInfo.TryGetValue(__instance, out DamageInfo dinfo);
                if (hadRecord)
                {
                    lastDamageInfo.Remove(__instance);
                }

                // 检查是否为可矿物
                if (!__instance.def.mineable)
                    return;

                // 没有记录则无从判断攻击者
                if (!hadRecord)
                    return;

                // 获取攻击者
                if (dinfo.Instigator is not Pawn miner || miner.health?.hediffSet == null)
                    return;

                // 派发到语义事件总线
                Qing_EventDispatch.NotifyCounter(miner, CounterType.Mine);
            }

            /// <summary>
            /// Thing.TakeDamage方法的前缀补丁
            /// 记录可矿物受到的伤害信息（用于采矿计数）
            /// </summary>
            public static void Thing_TakeDamage_Prefix(Thing __instance, DamageInfo dinfo)
            {
                // 只记录可矿物受到的伤害
                if (__instance == null || !__instance.def.mineable)
                    return;

                // 只记录由Pawn造成的伤害
                if (dinfo.Instigator is not Verse.Pawn)
                    return;

                // 记录或更新伤害信息
                lastDamageInfo[__instance] = dinfo;
            }
        }

        /// <summary>
        /// 事件系统拦截器补丁类
        /// </summary>
        public static class EventSystemPatches
        {
            // 使用 FieldRef 替代 Traverse，消除反射开销，性能更好
            private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Pawn> healthTrackerPawnRef =
                AccessTools.FieldRefAccess<Pawn_HealthTracker, Pawn>("pawn");

            #region 性能优化：特性缓存

            private static readonly Dictionary<int, bool> _traitCache = [];
            private static int _cacheTick = 0;
            private const int CACHE_CLEAR_INTERVAL = 2500;

            /// <summary>
            /// ✅ 性能优化v2：全局快速退出标志
            ///
            /// 核心思想：
            /// - 维护一个静态标志，表示"当前是否有任何殖民者拥有 QING_ 特性"
            /// - 如果没有任何人拥有 QING_ 特性，Postfix 可以在第一步就退出
            /// - 预期效果：减少 95%+ 的无效调用开销
            ///
            /// 更新策略：
            /// - 每 60 Tick (~1秒) 重新扫描一次所有殖民者
            /// - 初始值设为 true（保守策略），确保功能不失效
            /// </summary>
            private static bool _anyColonistHasQINGTrait = true;  // ✅ 初始值=true，保证功能正常
            private static int _globalFlagUpdateTick = 0;
            private const int GLOBAL_FLAG_UPDATE_INTERVAL = 60;  // ~1秒更新一次（更频繁）

            #endregion

            #region ICacheManager 桥接实现

            /// <summary>
            /// ICacheManager 接口实现的嵌套类
            /// 让心情补丁的两层静态状态接入 CacheRegistry 的统一生命周期（读档 / 开新档时复位）
            ///
            /// 为什么必须清：_traitCache 的键是 pawn.thingIDNumber，
            /// 而 thingIDNumber 只在单个存档内唯一 —— 读档后新存档的 Pawn 可能复用同一个号，
            /// 于是「是否有 QING_ 特性」会读到上一个存档的结论，导致心情偏移漏算或错算。
            /// </summary>
            private sealed class CacheManagerImpl : QingCacheManagerBase
            {
                /// <summary>
                /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
                /// </summary>
                public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

                public override string CacheName => "MoodTraitCache";

                public override int ItemCount => _traitCache.Count;

                /// <summary>
                /// 作用域：GameState —— 缓存的是本存档 Pawn 的特性检查结果
                /// </summary>
                public override CacheScope Scope => CacheScope.GameState;

                /// <summary>
                /// 清理优先级：133 —— 紧跟采矿记录之后
                /// </summary>
                public override int ClearPriority => 133;

                public override void Clear()
                {
                    _traitCache.Clear();

                    // 计数器一并归零：它们只是「距离上次清理过了多少次调用」的自增计数，
                    // 归零只会让下一次清理提前，不会漏清
                    _cacheTick = 0;
                    _globalFlagUpdateTick = 0;

                    // 全局标志复位为 true（保守策略）：宁可多算一次，也不能因为
                    // 上一个存档里「没人有 QING_ 特性」而让新存档的心情补丁被整体跳过
                    _anyColonistHasQINGTrait = true;
                }
            }

            #endregion

            /// <summary>
            /// 心情值计算补丁 - 性能优化v2版
            /// 
            /// 优化策略（三层防御）：
            /// 第一层：全局快速退出标志（新增）
            ///   - 如果当前没有任何殖民者拥有 QING_ 特性，立即返回
            ///   - 预期减少 95%+ 的无效调用
            ///   
            /// 第二层：结果值检查（原有）
            ///   - 如果心情偏移量为0，无需处理
            ///   
            /// 第三层：Pawn级别缓存（原有）
            ///   - 缓存Pawn的特性检查结果，避免重复遍历特性列表
            /// 
            /// 预期效果：
            /// - 帧时间占比从4.41%降至0.5%以下
            /// </summary>
            public static void Thought_MoodOffset_Postfix(Thought __instance, ref float __result)
            {
                // ✅ 第一层优化：全局快速退出标志
                // 如果当前没有任何殖民者拥有 QING_ 特性，直接跳过所有后续逻辑
                if (!_anyColonistHasQINGTrait)
                    return;

                // 第二层：结果值检查
                if (__result == 0f)
                    return;

                Pawn pawn = __instance.pawn;
                if (pawn == null)
                    return;

                int pawnHash = pawn.thingIDNumber;

                // 第三层：Pawn级别缓存
                if (!_traitCache.TryGetValue(pawnHash, out bool hasRelevantTrait))
                {
                    CacheManagerImpl.Instance.RecordMiss();
                    hasRelevantTrait = CheckHasMoodModifierTraits(pawn);
                    _traitCache[pawnHash] = hasRelevantTrait;
                }
                else
                {
                    CacheManagerImpl.Instance.RecordHit();
                }

                if (!hasRelevantTrait)
                    return;

                float? modifiedOffset = Qing_EventSystem.TriggerMoodOffsetCalculated(pawn, __instance, __result);
                if (modifiedOffset.HasValue)
                {
                    __result = modifiedOffset.Value;
                }
            }

            /// <summary>
            /// 定期清理特性缓存 + 更新全局标志位
            /// 在 GameComponent_Tick 中调用
            /// </summary>
            public static void ClearTraitCacheIfNeeded()
            {
                _cacheTick++;
                if (_cacheTick >= CACHE_CLEAR_INTERVAL)
                {
                    _cacheTick = 0;
                    _traitCache.Clear();
                }

                // ✅ 性能优化v2：定期更新全局快速退出标志
                _globalFlagUpdateTick++;
                if (_globalFlagUpdateTick >= GLOBAL_FLAG_UPDATE_INTERVAL)
                {
                    _globalFlagUpdateTick = 0;
                    UpdateGlobalQINGTraitFlag();
                }
            }

            /// <summary>
            /// ✅ 更新全局 QING_ 特性存在标志
            /// 
            /// 扫描所有地图的自由殖民者，检查是否有人拥有 QING_ 前缀的特性
            /// 如果没有任何人拥有，设置 _anyColonistHasQINGTrait = false
            /// 这样 Thought_MoodOffset_Postfix 可以在第一步就退出
            /// </summary>
            private static void UpdateGlobalQINGTraitFlag()
            {
                // 快速检查：如果当前没有加载的地图，直接返回 false
                if (Find.Maps == null || Find.Maps.Count == 0)
                {
                    _anyColonistHasQINGTrait = false;
                    return;
                }

                // 遍历所有地图的殖民者
                for (int m = 0; m < Find.Maps.Count; m++)
                {
                    Map map = Find.Maps[m];
                    if (map?.mapPawns?.FreeColonistsSpawned == null) continue;

                    var colonists = map.mapPawns.FreeColonistsSpawned;
                    for (int i = 0; i < colonists.Count; i++)
                    {
                        Pawn pawn = colonists[i];
                        if (pawn?.story?.traits?.allTraits == null) continue;

                        var traits = pawn.story.traits.allTraits;
                        for (int t = 0; t < traits.Count; t++)
                        {
                            string? defName = traits[t]?.def?.defName;
                            if (defName != null && defName.StartsWith("QING_"))
                            {
                                // ✅ 找到一个拥有 QING_ 特性的殖民者，立即设置标志并返回
                                _anyColonistHasQINGTrait = true;
                                return;
                            }
                        }
                    }
                }

                // 没有找到任何拥有 QING_ 特性的殖民者
                _anyColonistHasQINGTrait = false;
            }

            /// <summary>
            /// 检查Pawn是否具有心情修改相关的特性
            /// 快速路径：只检查已知的、会影响心情的特性
            /// </summary>
            private static bool CheckHasMoodModifierTraits(Pawn pawn)
            {
                if (pawn.story?.traits == null)
                    return false;

                var traits = pawn.story.traits.allTraits;
                for (int i = 0; i < traits.Count; i++)
                {
                    string? defName = traits[i].def?.defName;
                    if (defName == null) continue;

                    if (defName.StartsWith("QING_"))
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>
            /// ThoughtWorker计算补丁
            /// </summary>
            public static bool ThoughtWorker_PsychicDrone_Prefix(Pawn p, ref ThoughtState __result)
            {
                if (p == null)
                    return true;

                ThoughtState? state = Qing_EventSystem.TriggerThoughtWorkerCalculate(new ThoughtWorker_PsychicDrone(), p);
                if (state != null)
                {
                    __result = state.Value;
                    return false;
                }
                return true;
            }

            /// <summary>
            /// 事件执行补丁
            /// </summary>
            public static void IncidentWorker_TryExecute_Postfix(IncidentWorker __instance, IncidentParms parms, ref bool __result)
            {
                Qing_EventSystem.TriggerIncidentExecuted(__instance, parms, __result);
            }

            /// <summary>
            /// 事件执行 Finalizer：修复 VTE 导致的 Collection modified 异常
            /// 
            /// 问题根源：
            ///   当我们的 mod 与 VTE 同时加载时，袭击生成流程如下：
            ///   1. PawnGenerator.GeneratePawn() 生成袭击者
            ///   2. 我们的 TraitSlotFixer.Postfix() 修改了 traits 组合
            ///   3. Pawn.SpawnSetup() 将 Pawn 放到地图上
            ///   4. Notify_Spawned() 遍历 hediffSet.hediffs
            ///   5. VTE.SpawnSetup_Patch.Postfix() 检查新 traits，调用 health.AddHediff()
            ///   6. 💥 在 foreach 遍历过程中修改集合 → InvalidOperationException
            /// 
            /// 解决方案：
            ///   在 IncidentWorker.TryExecute 上注册 Finalizer，
            ///   捕获 Collection modified 异常并吞掉它（返回null表示异常被处理）
            ///   
            /// 为什么安全：
            ///   1. 这个异常的唯一后果是"部分Hediff的Spawned回调没被调用"
            ///   2. Hediff本身已被正确添加到Pawn身上（AddHediff在异常之前就成功了）
            ///   3. 缺少的只是初始化通知，大多数Hediff在下一个Tick会自动恢复正常
            ///   4. 比"袭击无法生成、整个事件链断裂"的后果轻得多
            /// </summary>
            public static Exception IncidentWorker_TryExecute_Finalizer(Exception __exception)
            {
                // Harmony Finalizer: return null = 吞掉异常/正常返回（标准用法）
                if (__exception == null) return null!;

                // 只吞掉 Collection modified 异常（VTE的bug导致的）
                if (__exception is InvalidOperationException invOpEx &&
                    invOpEx.Message.Contains("Collection was modified"))
                {
                    // 静默吞掉 - 这是VTE在Notify_Spawned遍历时修改hediff集合导致的
                    // 袭击仍然会正常生成，只是某些Hediff的初始化通知被跳过
                    return null!;
                }

                // 其他异常正常传播
                return __exception;
            }

            /// <summary>
            /// 技能描述构建补丁
            /// </summary>
            public static void SkillUI_GetSkillDescription_Postfix(SkillRecord sk, ref string __result)
            {
                if (sk == null)
                    return;

                string? modifiedDescription = Qing_EventSystem.TriggerSkillDescriptionBuilding(sk, __result);
                if (modifiedDescription != null)
                {
                    __result = modifiedDescription;
                }
            }

            /// <summary>
            /// 技能遗忘速度补丁
            /// </summary>
            public static IEnumerable<CodeInstruction> SkillRecord_Interval_Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                List<CodeInstruction> codeInstructions = [.. instructions];
                bool foundStloc0 = false;

                // 下列方法名均为硬编码常量，GetMethod 必定命中，不存在返回 null 的可能。
                // net10.0 的 System.Runtime 给 Type.GetMethod 标了可空返回（MethodInfo?），
                // 而本文件顶部启用了 #nullable enable，故用 ! 抑制 CS8600，保持与原 1.6 编译一致的零警告。
                MethodInfo triggerMethod = typeof(Qing_EventSystem).GetMethod("TriggerSkillForgetRateCalculated", BindingFlags.Public | BindingFlags.Static)!;
                MethodInfo applyMethod = typeof(EventSystemPatches).GetMethod("ApplyForgetRate", BindingFlags.Public | BindingFlags.Static)!;

                for (int i = 0; i < codeInstructions.Count; i++)
                {
                    CodeInstruction instruction = codeInstructions[i];
                    yield return instruction;

                    if (!foundStloc0 && instruction.opcode == OpCodes.Stloc_0)
                    {
                        foundStloc0 = true;
                        yield return new CodeInstruction(OpCodes.Ldloc_0);
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return new CodeInstruction(OpCodes.Ldloc_0);
                        yield return new CodeInstruction(OpCodes.Call, triggerMethod);
                        yield return new CodeInstruction(OpCodes.Call, applyMethod);
                        yield return new CodeInstruction(OpCodes.Stloc_0);
                    }
                }
            }

            /// <summary>
            /// 应用技能遗忘速度修改
            /// </summary>
            public static float ApplyForgetRate(float original, float? modified)
            {
                return modified ?? original;
            }

            /// <summary>
            /// Hediff添加补丁
            /// </summary>
            public static bool Pawn_HealthTracker_AddHediff_Prefix(Pawn_HealthTracker __instance, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
            {
                if (__instance == null || hediff == null)
                    return true;

                Pawn pawn = healthTrackerPawnRef(__instance);
                if (pawn == null)
                    return true;

                bool? allow = Qing_EventSystem.TriggerHediffAdding(pawn, hediff, part, dinfo);
                if (allow.HasValue)
                {
                    return allow.Value;
                }
                return true;
            }

            /// <summary>
            /// 任务结束补丁
            /// </summary>
            public static void Quest_End_Postfix(Quest __instance, QuestEndOutcome outcome)
            {
                if (__instance == null)
                    return;

                Qing_EventSystem.TriggerQuestEnd(__instance, outcome);
            }
        }

        /// <summary>
        /// 通用事件系统 - 提供游戏底层事件拦截点
        /// 允许其他模块注册回调，实现事件驱动的功能扩展
        ///
        /// 【通道定位（波次四正式确立的「分线通道」）】
        /// 本类是本项目的分线：**拦截型事件**专用通道。判定标准只有一条 —— 事件是否需要改写原版行为？
        /// - 需要改写原版返回值、短路原方法、改写 IL（心情偏移修正、ThoughtWorker 否决、AddHediff 拦截、
        ///   技能描述改写、遗忘速度 IL 注入）→ 走本类。因为这里的回调签名是 Func&lt;..., T?&gt;，
        ///   有返回值出口，能把改写结果写回原方法。
        /// - 只是通知「发生了什么」（进食、击杀、建造、交易等计数）→ 走总线 Qing_EventManager，
        ///   统一入口为 Qing_EventDispatch.NotifyCounter。
        ///
        /// 之所以两条通道不能合并：IEventHandler.HandleEvent 的签名是
        /// void HandleEvent(IGameEvent gameEvent)，没有任何返回值出口，装不下「拦截并改写」的语义；
        /// 反过来 Func 型回调也进不了总线的批处理与去重体系。各司其职，不要互相搬运。
        /// </summary>
        public static class Qing_EventSystem
        {
            #region 心情系统事件

            /// <summary>
            /// 心情值计算事件
            /// 参数：pawn - 角色, thought - 思考实例, moodOffset - 心情值
            /// 返回值：修改后的心情值（如果返回null则使用原值）
            /// </summary>
            public static event Func<Pawn, Thought, float, float?>? OnMoodOffsetCalculated;

            /// <summary>
            /// 触发心情值计算事件
            /// </summary>
            public static float? TriggerMoodOffsetCalculated(Pawn pawn, Thought thought, float moodOffset)
            {
                if (OnMoodOffsetCalculated == null)
                    return null;

                float? result = moodOffset;
                foreach (var handler in OnMoodOffsetCalculated.GetInvocationList())
                {
                    try
                    {
                        var handlerFunc = (Func<Pawn, Thought, float, float?>)handler;
                        result = handlerFunc(pawn, thought, result ?? moodOffset);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_EventSystem] 心情值计算事件处理错误: {ex}");
                    }
                }

                if (result.HasValue)
                {
                    float dispatchResult = result.Value;
                    TraitWorkerDispatch.OnMoodOffsetCalculated(pawn, thought, ref dispatchResult);
                    return dispatchResult;
                }
                return result;
            }

            #endregion

            #region ThoughtWorker事件

            /// <summary>
            /// ThoughtWorker计算事件
            /// 参数：worker - ThoughtWorker实例, pawn - 角色
            /// 返回值：计算后的ThoughtState（如果返回null则使用原值）
            /// </summary>
            public static event Func<ThoughtWorker, Pawn, ThoughtState?>? OnThoughtWorkerCalculate;

            /// <summary>
            /// 触发ThoughtWorker计算事件
            /// </summary>
            public static ThoughtState? TriggerThoughtWorkerCalculate(ThoughtWorker worker, Pawn pawn)
            {
                if (OnThoughtWorkerCalculate == null)
                    return null;

                ThoughtState? result = null;
                foreach (var handler in OnThoughtWorkerCalculate.GetInvocationList())
                {
                    try
                    {
                        var handlerFunc = (Func<ThoughtWorker, Pawn, ThoughtState?>)handler;
                        result = handlerFunc(worker, pawn);
                        if (result != null && result.Value.Active)
                        {
                            return result;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_EventSystem] ThoughtWorker计算事件处理错误: {ex}");
                    }
                }

                return result;
            }

            #endregion

            #region 事件执行事件

            /// <summary>
            /// 事件执行后事件
            /// 参数：worker - IncidentWorker实例, parms - 事件参数, success - 是否成功执行
            /// </summary>
            public static event Action<IncidentWorker, IncidentParms, bool>? OnIncidentExecuted;

            /// <summary>
            /// 触发事件执行后事件
            /// </summary>
            public static void TriggerIncidentExecuted(IncidentWorker worker, IncidentParms parms, bool success)
            {
                if (OnIncidentExecuted != null)
                {
                    foreach (var handler in OnIncidentExecuted.GetInvocationList())
                    {
                        try
                        {
                            var handlerAction = (Action<IncidentWorker, IncidentParms, bool>)handler;
                            handlerAction(worker, parms, success);
                        }
                        catch (Exception ex)
                        {
                            LogUtil.Error($"[QING_EventSystem] 事件执行后事件处理错误: {ex}");
                        }
                    }
                }
            }

            #endregion

            #region 技能相关事件

            /// <summary>
            /// 技能遗忘速度计算事件
            /// 参数：skillRecord - 技能记录, forgetRate - 遗忘速度
            /// 返回值：修改后的遗忘速度（如果返回null则使用原值）
            /// </summary>
            public static event Func<SkillRecord, float, float?>? OnSkillForgetRateCalculated;

            /// <summary>
            /// 触发技能遗忘速度计算事件
            /// </summary>
            public static float? TriggerSkillForgetRateCalculated(SkillRecord skillRecord, float forgetRate)
            {
                if (OnSkillForgetRateCalculated == null)
                    return null;

                float? result = forgetRate;
                foreach (var handler in OnSkillForgetRateCalculated.GetInvocationList())
                {
                    try
                    {
                        var handlerFunc = (Func<SkillRecord, float, float?>)handler;
                        result = handlerFunc(skillRecord, result ?? forgetRate);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_EventSystem] 技能遗忘速度计算事件处理错误: {ex}");
                    }
                }

                return result;
            }

            /// <summary>
            /// 技能描述构建事件
            /// 参数：skillRecord - 技能记录, description - 描述字符串
            /// 返回值：修改后的描述字符串（如果返回null则使用原值）
            /// </summary>
            public static event Func<SkillRecord, string, string?>? OnSkillDescriptionBuilding;

            /// <summary>
            /// 触发技能描述构建事件
            /// </summary>
            public static string? TriggerSkillDescriptionBuilding(SkillRecord skillRecord, string description)
            {
                if (OnSkillDescriptionBuilding == null)
                    return null;

                string? result = description;
                foreach (var handler in OnSkillDescriptionBuilding.GetInvocationList())
                {
                    try
                    {
                        var handlerFunc = (Func<SkillRecord, string, string?>)handler;
                        result = handlerFunc(skillRecord, result ?? description);
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_EventSystem] 技能描述构建事件处理错误: {ex}");
                    }
                }

                return result;
            }

            #endregion

            #region 健康状态相关事件

            /// <summary>
            /// 健康状态添加前事件
            /// 参数：pawn - 角色, hediff - 健康状态, part - 身体部位, dinfo - 伤害信息
            /// 返回值：是否允许添加健康状态（如果返回null则使用原值）
            /// </summary>
            public static event Func<Pawn, Hediff, BodyPartRecord, DamageInfo?, bool?>? OnHediffAdding;

            /// <summary>
            /// 触发健康状态添加前事件
            /// </summary>
            public static bool? TriggerHediffAdding(Pawn pawn, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
            {
                if (OnHediffAdding == null)
                    return null;

                bool? result = null;
                foreach (var handler in OnHediffAdding.GetInvocationList())
                {
                    try
                    {
                        var handlerFunc = (Func<Pawn, Hediff, BodyPartRecord, DamageInfo?, bool?>)handler;
                        result = handlerFunc(pawn, hediff, part, dinfo);
                        if (result.HasValue && !result.Value)
                        {
                            return false;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"[QING_EventSystem] 健康状态添加前事件处理错误: {ex}");
                    }
                }

                return result;
            }

            #endregion

            #region 任务相关事件

            /// <summary>
            /// 任务结束事件
            /// 参数：quest - 任务实例, outcome - 任务结果
            /// </summary>
            public static event Action<Quest, QuestEndOutcome>? OnQuestEnd;

            /// <summary>
            /// 触发任务结束事件
            /// </summary>
            public static void TriggerQuestEnd(Quest quest, QuestEndOutcome outcome)
            {
                if (OnQuestEnd != null)
                {
                    foreach (var handler in OnQuestEnd.GetInvocationList())
                    {
                        try
                        {
                            var handlerAction = (Action<Quest, QuestEndOutcome>)handler;
                            handlerAction(quest, outcome);
                        }
                        catch (Exception ex)
                        {
                            LogUtil.Error($"[QING_EventSystem] 任务结束事件处理错误: {ex}");
                        }
                    }
                }
            }

            #endregion
        }
    }
}
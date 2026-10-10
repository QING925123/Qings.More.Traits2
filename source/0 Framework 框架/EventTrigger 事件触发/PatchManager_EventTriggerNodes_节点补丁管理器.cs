using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using QING_Traits.PatchSystem;
using Verse;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件触发节点管理器（PatchManager_EventTriggerNodes）
    ///
    /// 【设计目标】
    /// 把常见"人生事件触发点"预置成代码节点（Harmony 补丁），
    /// 触发后统一调用 Qing_EventTriggerCenter.TryTrigger(pawn, eventKey)。
    /// 具体"触发哪个事件/触发条件"全部由 XML 的 QING_EventTriggerNodeDef 配置，
    /// 未来新增事件只需在 XML 添加节点实例 + 事件 Def，无需写代码。
    ///
    /// 【触发流程】
    /// 原版方法被拦截 → 提取目标小人列表 → TriggerNodes(nodeType, pawns)
    ///   → 查该 nodeType 的所有 QING_EventTriggerNodeDef 实例
    ///   → 逐个校验 enabled / eventKey / 目标过滤（如性别）
    ///   → 对通过校验的小人调 Qing_EventTriggerCenter.TryTrigger
    ///
    /// 【条件过滤】
    /// 过滤逻辑统一在 TriggerNodes 内判断（当前支持 genderFilter），
    /// 未来扩展过滤字段时只需在此处增加判断，无需改动各节点补丁。
    ///
    /// 【当前预置节点】（2026-08-13 精简后）
    ///   Marriage           - 婚礼完成（新郎 + 新娘）
    ///   Birth              - 顺利分娩（生母；父亲由 XML 的 genderFilter=Female 过滤，需 Biotech DLC）
    ///   FamilyMemberDied   - 亲属死亡（在世者）
    ///   Resurrected        - 被复活（由 PatchManager_Kill 的 Notify_Resurrected 回调触发，
    ///                         比 JobDriver_Resurrect 更可靠——覆盖所有复活路径）
    ///   ※ 骑士爵位事件不在此处：由 Patch_职位晋升钩子 监听 Pawn_RoyaltyTracker.OnPostTitleChanged，
    ///     首次获得 Knight 爵位时触发，判定时机比仪式 Toil 更可靠。
    /// </summary>
    public static class PatchManager_EventTriggerNodes
    {
        #region 节点 Def 缓存（首次访问构建）

        /// <summary>
        /// 按节点类型分组的节点 Def 缓存（QING_EventTriggerNodeDef 是静态 Def，运行期不变）
        /// </summary>
        private static Dictionary<QING_EventTriggerNodeType, List<QING_EventTriggerNodeDef>> nodeCache;

        private static List<QING_EventTriggerNodeDef> GetNodes(QING_EventTriggerNodeType type)
        {
            if (nodeCache == null)
            {
                nodeCache = [];
                foreach (var def in DefDatabase<QING_EventTriggerNodeDef>.AllDefs)
                {
                    if (def == null) continue;
                    if (!nodeCache.TryGetValue(def.nodeType, out var list))
                    {
                        list = [];
                        nodeCache[def.nodeType] = list;
                    }
                    list.Add(def);
                }
            }
            return nodeCache.TryGetValue(type, out var result) ? result : [];
        }

        #endregion

        #region 统一触发入口

        /// <summary>
        /// 触发指定节点类型的所有配置实例
        /// 对每个目标小人：校验节点 enabled / eventKey / 过滤条件 → TryTrigger
        ///
        /// 【多mod共存安全】整个流程用 try-catch 包裹：
        /// 本框架与其他 mod（如 VSIE）可能 patch 同一原版方法，
        /// 若此处抛出未捕获异常会冒泡打断 Harmony 后续补丁链、影响其他 mod，
        /// 因此所有异常在此隔离并记录，绝不外泄。
        /// </summary>
        /// <param name="nodeType">节点类型</param>
        /// <param name="pawns">目标小人列表（可能含 null/死亡，内部过滤）</param>
        public static void TriggerNodes(QING_EventTriggerNodeType nodeType, ICollection<Pawn> pawns)
        {
            if (pawns == null || pawns.Count == 0) return;

            try
            {
                var nodes = GetNodes(nodeType);
                if (nodes.Count == 0) return;

                foreach (var nodeDef in nodes)
                {
                    // 节点总开关 / 事件 key 校验
                    if (nodeDef == null || !nodeDef.enabled || nodeDef.eventKey.NullOrEmpty()) continue;

                    foreach (var pawn in pawns)
                    {
                        // 空引用 / 销毁 / 死亡防御（Resurrected 节点允许已死目标）
                        if (pawn == null || pawn.Destroyed) continue;
                        if (pawn.Dead && nodeType != QING_EventTriggerNodeType.Resurrected) continue;

                        // ---- 玩家派系过滤（默认开启）：敌人/访客/盟友不触发，避免被频繁误触发 ----
                        if (nodeDef.requirePlayerFaction &&
                            (Faction.OfPlayer == null || pawn.Faction != Faction.OfPlayer)) continue;

                        // ---- 目标过滤条件（XML 配置，代码判断）----
                        if (nodeDef.genderFilter.HasValue && pawn.gender != nodeDef.genderFilter.Value) continue;

                        // 触发事件（概率/冷却/奖励/文案由 QING_EventDef 控制）
                        // 单目标异常隔离：一个 pawn 触发失败不影响其余 pawn
                        try
                        {
                            Qing_EventTriggerCenter.TryTrigger(pawn, nodeDef.eventKey);
                        }
                        catch (Exception pawnEx)
                        {
                            LogUtil.Error($"[QING_EventSystem] 触发节点 {nodeType} 目标异常 ({pawn.LabelShort ?? "null"}): {pawnEx.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 触发节点 {nodeType} 执行异常: {ex.Message}\n{ex.StackTrace}");
            }
        }

        #endregion

        #region ==================== 预置节点补丁 ====================

        /// <summary>
        /// 婚礼完成：新郎 + 新娘
        /// </summary>
        [HarmonyPatch(typeof(MarriageCeremonyUtility), nameof(MarriageCeremonyUtility.Married))]
        [QingPatchOwner("Event")]
        public static class NodePatch_Marriage
        {
            public static void Postfix(Pawn firstPawn, Pawn secondPawn)
            {
                TriggerNodes(QING_EventTriggerNodeType.Marriage, [firstPawn, secondPawn]);
            }
        }

        /// <summary>
        /// 分娩结果：顺利分娩（Birth），触发"实际分娩者"（birther）
        /// - birtherThing 是原方法参数：实际分娩的小人（普通分娩=怀孕母亲；
        ///   肉仆等"活体容器"不分性别，男性也可分娩，因此不限定性别，也不配 genderFilter）
        /// - 只触发分娩者，不传父亲（避免父亲也获得特性）
        ///
        /// 【兼容性】与 Qing_TraitInheritance_Patch / Patch_肉仆双生妊娠 处于同一方法链，
        /// 使用参数名匹配注入（Thing birtherThing / Pawn geneticMother）。
        /// 刻意不做 Prepare 判断：项目现有 DLC 补丁（如 Patch_职位晋升钩子）均为纯 HarmonyPatch 写法，
        /// Prepare 在 PatchAll 时机的求值可能导致补丁未应用；DLC 依赖由 XML requiredDlc 兜底。
        /// </summary>
        [HarmonyPatch(typeof(PregnancyUtility), "ApplyBirthOutcome")]
        [QingPatchOwner("Event")]
        public static class NodePatch_Birth
        {
            public static void Postfix(Thing __result, Thing birtherThing, Pawn geneticMother)
            {
                if (__result is Pawn)
                {
                    // 优先取实际分娩者（birther）；找不到时回退基因母亲
                    Pawn birther = birtherThing as Pawn ?? geneticMother;
                    if (birther == null) return;

                    if (Qing_Mod.Settings?.ShowDebugLog == true)
                        LogUtil.Message($"[QING_EventSystem] Birth 节点触发: 分娩者 {birther.LabelShort}");
                    TriggerNodes(QING_EventTriggerNodeType.Birth, [birther]);
                }
            }
        }

        /// <summary>
        /// 亲属死亡：在世亲属
        /// 仅当添加的思想确认为"亲属死亡"思想（PawnRelationDef.diedThought/diedThoughtFemale，
        /// 且关系好感度≥20）时触发，避免其他个体思想误触发（参考 VSIE 的判定逻辑）
        ///
        /// 【性能优化】IndividualThoughtToAdd.Add 是所有个体记忆的入口（中高频调用），
        /// 因此把"遍历 PawnRelationDef 判断死亡思想"预计算为 HashSet&lt;ThoughtDef&gt;，
        /// 运行时 O(1) 查找；未命中（绝大多数记忆）直接短路返回，零额外开销。
        /// </summary>
        [HarmonyPatch(typeof(IndividualThoughtToAdd), "Add")]
        [QingPatchOwner("Event")]
        public static class NodePatch_FamilyDied
        {
            /// <summary>
            /// 满足条件（关系好感度≥20）的所有"死亡思想"缓存
            /// 懒加载：首次触发时构建，之后 O(1) 查找
            /// </summary>
            private static HashSet<ThoughtDef> familyDeathThoughts;

            private static HashSet<ThoughtDef> FamilyDeathThoughts
            {
                get
                {
                    if (familyDeathThoughts == null)
                    {
                        familyDeathThoughts = [];
                        foreach (var relDef in DefDatabase<PawnRelationDef>.AllDefs)
                        {
                            if (relDef == null || relDef.opinionOffset < 20) continue;
                            if (relDef.diedThought != null) familyDeathThoughts.Add(relDef.diedThought);
                            if (relDef.diedThoughtFemale != null) familyDeathThoughts.Add(relDef.diedThoughtFemale);
                        }
                    }
                    return familyDeathThoughts;
                }
            }

            public static void Postfix(IndividualThoughtToAdd __instance)
            {
                // IndividualThoughtToAdd 是结构体，直接访问字段（addTo/thought 是引用类型可空判断）
                if (__instance.addTo == null || __instance.thought == null) return;

                // O(1) 判定是否为"亲属死亡"思想；非死亡思想直接短路
                if (!FamilyDeathThoughts.Contains(__instance.thought.def)) return;

                TriggerNodes(QING_EventTriggerNodeType.FamilyMemberDied, [__instance.addTo]);
            }
        }

        #endregion
    }
}

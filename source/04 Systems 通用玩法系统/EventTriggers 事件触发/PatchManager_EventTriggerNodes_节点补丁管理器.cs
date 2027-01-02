using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using QING_Traits.PatchSystem;
using QING_Traits.EventBus;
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
    ///   Birth              - 活婴出生（实际分娩者，需 Biotech DLC）
    ///   FamilyMemberDied   - 亲属死亡（在世者）
    ///   Resurrected        - 被复活（由 PatchManager_Kill 的 Notify_Resurrected 回调触发，
    ///                         比 JobDriver_Resurrect 更可靠——覆盖所有复活路径）
    ///   ParentsBothDied    - 双亲皆已离世（由 PatchManager_Kill 的 Kill_Post 回调触发，本类只提供判定入口）
    ///   LegendaryCrafted   - 制造出传奇品质物品（QualityUtility.SendCraftNotification）
    ///   InspirationStarted - 获得灵感（InspirationHandler.TryStartInspiration）
    ///   PsychicBonded      - 建立/被建立心灵链接（HediffSet.AddDirect，需 Biotech）
    ///   WitnessedFleshShaping - 目睹血肉塑造（CompAbilityEffect_FleshbeastFromCorpse.Apply，需 Anomaly）
    ///   AuroraSeen         - 目睹极光（GameCondition_Aurora.Init）
    ///   MechThreatDefeated - 击退机械集群 / 清理虫巢（MemoryThoughtHandler.TryGainMemory）
    ///   BondWithAnimal     - 与动物建立羁绊（Pawn_RelationsTracker.AddDirectRelation）
    ///   ※ 骑士爵位事件不在此处：由 Patch_职位晋升钩子 监听 Pawn_RoyaltyTracker.OnPostTitleChanged，
    ///     首次获得 Knight 爵位时触发，判定时机比仪式 Toil 更可靠。
    /// </summary>
    public static class PatchManager_EventTriggerNodes
    {
        // 原版无待治疗伤病时会直接返回，按医生的实际记录增量判定。
        [HarmonyPatch(typeof(TendUtility), nameof(TendUtility.DoTend))]
        [QingPatchOwner("Event")]
        internal static class NodePatch_PatientTended
        {
            public static void Prefix(Pawn doctor, Pawn patient, out int __state)
            {
                __state = doctor?.records != null
                    ? doctor.records.GetAsInt(RecordDefOf.TimesTendedOther) : -1;
            }

            public static void Postfix(Pawn doctor, Pawn patient, int __state, bool __runOriginal)
            {
                if (__runOriginal && __state >= 0 && doctor?.records?.GetAsInt(RecordDefOf.TimesTendedOther) > __state)
                {
                    // 治疗计数按实际完成的治疗批次结算。见证和人物事件仍只接受殖民者治疗他人。
                    Qing_EventDispatch.NotifyCounter(doctor, CounterType.Heal);
                    if (doctor == patient || !doctor.IsFreeColonist) return;
                    BestFriend.Witness(patient, doctor, "Tended");
                    TriggerSingle(QING_EventTriggerNodeType.PatientTended, doctor);
                }
            }
        }

        [HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
        [QingPatchOwner("Event")]
        internal static class NodePatch_TradeCompleted
        {
            public static void Prefix(TradeDeal __instance, out (Pawn Actor, TradeLine[] Lines) __state)
            {
                __state = default;
                if (TradeSession.giftMode || TradeSession.playerNegotiator == null) return;
                __state.Actor = TradeSession.playerNegotiator;
                try
                {
                    if (GetNodes(QING_EventTriggerNodeType.TradeResult).Count != 0 ||
                        ResultCounters.Trade && PawnCounterEventHandler.HasResultCounter(__state.Actor, CounterType.Trade))
                        __state.Lines = TradeLine.Capture(__instance.AllTradeables);
                }
                catch (Exception ex) { LogUtil.Error($"[QING] 读取交易明细失败 {ex}"); }
            }

            public static void Postfix(bool __runOriginal, bool __result, bool actuallyTraded,
                (Pawn Actor, TradeLine[] Lines) __state)
            {
                if (!__runOriginal || !__result || !actuallyTraded || __state.Actor == null || TradeSession.giftMode) return;
                var actor = __state.Actor;
                try
                {
                    if (__state.Lines is { Length: > 0 } lines)
                    {
                        if (ResultCounters.Trade) PawnCounterEventHandler.ApplyResult(actor, CounterType.Trade, default, lines);
                        TriggerNodesCore(QING_EventTriggerNodeType.TradeResult, null, actor, trade: lines);
                    }
                    Qing_EventDispatch.NotifyCounter(actor, CounterType.Trade);
                }
                catch (Exception ex) { LogUtil.Error($"[QING] 交易计数失败 {ex}"); }
                TriggerSingle(QING_EventTriggerNodeType.TradeCompleted, actor);
            }
        }

        // Def 加载完成后的第一次实际调用才扫描一次。没有配置成果规则时不查角色、不包装枚举器。
        private static class ResultCounters
        {
            internal static readonly bool Craft, Trade;
            static ResultCounters()
            {
                foreach (var def in DefDatabase<HediffDef>.AllDefsListForReading)
                {
                    if (def.comps == null) continue;
                    foreach (var comp in def.comps)
                        if (comp is HediffCompProperties_QING_EventCounter props)
                        {
                            Craft |= props.craftResult != null;
                            Trade |= props.tradeResult != null;
                        }
                }
            }
        }

        [HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
        [QingPatchOwner("Event")]
        internal static class NodePatch_CraftResult
        {
            // 传递式后置在修改 __result 的普通后置之后运行，读取巧夺天工处理后的最终品质。
            [HarmonyPostfix, HarmonyPriority(Priority.Last)]
            public static IEnumerable<Thing> Observe(IEnumerable<Thing> products, Pawn worker,
                RecipeDef recipeDef, List<Thing> ingredients)
            {
                if (worker == null || products == null) return products;
                bool nodes = GetNodes(QING_EventTriggerNodeType.CraftResult).Count != 0;
                bool counters = ResultCounters.Craft && PawnCounterEventHandler.HasResultCounter(worker, CounterType.Craft);
                return nodes || counters ? Forward(products, worker, recipeDef, ingredients, nodes, counters) : products;
            }

            private static IEnumerable<Thing> Forward(IEnumerable<Thing> products, Pawn worker,
                RecipeDef recipe, List<Thing> input, bool nodes, bool counters)
            {
                foreach (var item in products)
                {
                    try
                    {
                        var result = new CraftOutcome(recipe, item, input);
                        if (counters) PawnCounterEventHandler.ApplyResult(worker, CounterType.Craft, result, null);
                        if (nodes) TriggerNodesCore(QING_EventTriggerNodeType.CraftResult, null, worker, craft: result);
                    }
                    catch (Exception ex) { LogUtil.Error($"[QING] 制作成果处理失败 {ex}"); }
                    yield return item;
                }
            }
        }

        [HarmonyPatch(typeof(Recipe_InstallArtificialBodyPart), nameof(Recipe_InstallArtificialBodyPart.ApplyOnPawn))]
        [QingPatchOwner("Event")]
        internal static class NodePatch_ProstheticInstalled
        {
            public static void Prefix(Pawn pawn, BodyPartRecord part, out Hediff __state)
            {
                __state = part == null ? null : pawn?.health?.hediffSet?.GetDirectlyAddedPartFor(part);
            }

            public static void Postfix(Recipe_InstallArtificialBodyPart __instance, Pawn pawn,
                BodyPartRecord part, Pawn billDoer, Hediff __state)
            {
                if (billDoer == null || part == null || pawn?.IsFreeColonist != true) return;
                var installed = pawn.health?.hediffSet?.GetDirectlyAddedPartFor(part);
                if (installed != null && installed != __state && installed.def == __instance.recipe.addsHediff)
                    TriggerSingle(QING_EventTriggerNodeType.ProstheticInstalled, pawn);
            }
        }

        #region 节点 Def 缓存（首次访问构建）

        /// <summary>
        /// 按节点类型分组的节点 Def 缓存（QING_EventTriggerNodeDef 是静态 Def，运行期不变）
        /// </summary>
        private static Dictionary<QING_EventTriggerNodeType, List<QING_EventTriggerNodeDef>> nodeCache;

        private static readonly List<QING_EventTriggerNodeDef> emptyNodes = [];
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
            return nodeCache.TryGetValue(type, out var result) ? result : emptyNodes;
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
            TriggerNodesCore(nodeType, pawns, null);
        }

        internal static void TriggerSingle(QING_EventTriggerNodeType nodeType, Pawn pawn)
        {
            if (pawn != null) TriggerNodesCore(nodeType, null, pawn);
        }

        private static void TriggerNodesCore(QING_EventTriggerNodeType nodeType, ICollection<Pawn> pawns, Pawn single,
            string context = null, CraftOutcome craft = default, TradeLine[] trade = null)
        {

            try
            {
                var nodes = GetNodes(nodeType);
                if (nodes.Count == 0) return;

                // 复活瞬间的殖民者刚被 ForceSetStateToUnspawned、尚未重新 Spawn（GenSpawn.Spawn 在
                // Notify_Resurrected 返回之后），此刻没有任何所在地；仅 Resurrected 节点放行"无所在地"，
                // 其余节点由触发中心统一要求身处地图或世界对象，挡住幽灵殖民者。
                bool allowUnplaced = nodeType == QING_EventTriggerNodeType.Resurrected;

                foreach (var nodeDef in nodes)
                {
                    // 节点总开关 / 事件 key 校验
                    if (nodeDef == null || !nodeDef.enabled || nodeDef.eventKey.NullOrEmpty()) continue;

                    if ((nodeType == QING_EventTriggerNodeType.CraftResult) != (nodeDef.craftResult != null) ||
                        (nodeType == QING_EventTriggerNodeType.TradeResult) != (nodeDef.tradeResult != null)) continue;
                    if (nodeDef.craftResult != null && nodeDef.craftResult.Units(craft) <= 0) continue;
                    if (nodeDef.tradeResult != null && nodeDef.tradeResult.Units(trade) <= 0) continue;
                    if (single != null)
                        TriggerForPawn(nodeDef, nodeType, single, allowUnplaced, context);
                    else
                        foreach (var pawn in pawns)
                            TriggerForPawn(nodeDef, nodeType, pawn, allowUnplaced);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 触发节点 {nodeType} 执行异常: {ex}");
            }
        }

        private static void TriggerForPawn(QING_EventTriggerNodeDef nodeDef, QING_EventTriggerNodeType nodeType,
            Pawn pawn, bool allowUnplaced, string context = null)
        {
            // 空引用 / 销毁 / 死亡防御（Resurrected 节点允许已死目标）
            if (pawn == null || pawn.Destroyed) return;
            if (pawn.Dead && nodeType != QING_EventTriggerNodeType.Resurrected) return;

            // ---- 玩家派系过滤（默认开启）：敌人/访客/盟友不触发，避免被频繁误触发 ----
            if (nodeDef.requirePlayerFaction &&
                (Faction.OfPlayer == null || pawn.Faction != Faction.OfPlayer)) return;

            // ---- 目标过滤条件（XML 配置，代码判断）----
            if (nodeDef.genderFilter.HasValue && pawn.gender != nodeDef.genderFilter.Value) return;

            // 触发事件（概率/冷却/奖励/文案由 QING_EventDef 控制）
            // 单目标异常隔离：一个 pawn 触发失败不影响其余 pawn
            try
            {
                Qing_EventTriggerCenter.TryTriggerCore(pawn, pawn, pawn.MapHeld, nodeDef.eventKey, allowUnplaced, context);
            }
            catch (Exception pawnEx)
            {
                LogUtil.Error($"[QING_EventSystem] 触发节点 {nodeType} 目标异常 ({pawn.LabelShort ?? "null"}): {pawnEx.Message}");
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
        /// 双生的第二个孩子单独生成，不重复执行此节点。
        /// 刻意不做 Prepare 判断：项目现有 DLC 补丁（如 Patch_职位晋升钩子）均为纯 HarmonyPatch 写法，
        /// Prepare 在 PatchAll 时机的求值可能导致补丁未应用；DLC 依赖由 XML requiredDlc 兜底。
        /// </summary>
        [HarmonyPatch(typeof(PregnancyUtility), "ApplyBirthOutcome")]
        [QingPatchOwner("Event")]
        public static class NodePatch_Birth
        {
            public static void Postfix(Thing __result, Thing birtherThing)
            {
                // 培养舱没有实际分娩者，不能把这次机会记到基因母亲名下。
                if (__result is Pawn { Dead: false } && birtherThing is Pawn birther)
                {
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

        #region ==================== 双亲离世（由 PatchManager_Kill 回调，不另挂补丁） ====================

        /// <summary>
        /// 双亲离世节点：死者是某殖民者的父/母时，检查该子女是否"双亲皆已离世"。
        ///
        /// 【为什么写在这里而不是挂 HarmonyPatch】
        /// Pawn.Kill 已被 PatchManager_Kill 的 Pawn_Kill_Patch 占用（Prefix + Postfix），
        /// 按项目补丁管理纪律"同一目标方法同一补丁类型必须合并"，
        /// 这里只提供被 Kill_Post 调用的判定入口，不重复挂钩。
        ///
        /// 【"双亲"怎么算】
        /// 1.7 里普通父母关系是 PawnRelationDefOf.Parent；
        /// Biotech 激活时妊娠出生的孩子对生父母建的是 PawnRelationDefOf.ParentBirth（1.7 新增，仅 Biotech）。
        /// 两者合并去重后 ≥2 个、且全部 Dead == true → 判定为双亲皆亡。
        /// 不要求"同一 tick 死亡"：父/母先后离世，后一位死亡的那一刻满足条件即触发。
        /// 若先死者的尸体早已消失导致该条关系被清理，只剩 1 个父母关系 → 不触发（符合"必须有双亲"）。
        /// </summary>
        public static void TriggerParentsBothDied(Pawn deadPawn)
        {
            if (deadPawn == null || !deadPawn.Dead) return;

            // 只有人类才有父母/子女关系；动物、机械体直接跳过，免得每次死亡都白跑一趟
            if (!deadPawn.RaceProps.Humanlike) return;

            // 没配节点 Def 时完全不做事（连 relations.Children 的迭代器都不分配）
            if (GetNodes(QING_EventTriggerNodeType.ParentsBothDied).Count == 0) return;

            try
            {
                // relations.Children 是即时计算的迭代器：遍历"与我有直接关系的人"里
                // 对我持有 Parent 关系的那批，即所有子女
                foreach (var child in deadPawn.relations.Children)
                {
                    if (child == null || child.Destroyed || child.Dead) continue;
                    if (!IsOrphaned(child)) continue;

                    TriggerNodes(QING_EventTriggerNodeType.ParentsBothDied, [child]);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 双亲离世节点判定异常: {ex}");
            }
        }

        /// <summary>父母关系临时缓冲（静态复用，避免每次判定都分配 List）</summary>
        private static readonly List<Pawn> tmpParents = [];

        /// <summary>
        /// 判定该殖民者是否"双亲皆已离世"：
        /// 父母关系（Parent + Biotech 的 ParentBirth）去重后 ≥2，且全部已死。
        /// </summary>
        private static bool IsOrphaned(Pawn child)
        {
            var relations = child?.relations;
            if (relations == null) return false;

            tmpParents.Clear();
            var direct = relations.DirectRelations;
            for (int i = 0; i < direct.Count; i++)
            {
                var rel = direct[i];
                if (rel.otherPawn == null) continue;

                if (rel.def == PawnRelationDefOf.Parent
                    || (ModsConfig.BiotechActive && rel.def == PawnRelationDefOf.ParentBirth))
                {
                    // 去重：同一个人可能同时挂着 Parent（抚养）与 ParentBirth（生）
                    if (!tmpParents.Contains(rel.otherPawn)) tmpParents.Add(rel.otherPawn);
                }
            }

            if (tmpParents.Count < 2) return false;   // 单亲 / 不知父母 → 不算"双亲"

            for (int i = 0; i < tmpParents.Count; i++)
            {
                if (!tmpParents[i].Dead) return false; // 还有一位在世
            }
            return true;
        }

        #endregion

        #region ==================== 2026-10 新增经历触发点 ====================

        /// <summary>
        /// 制造出传奇品质物品：制作者
        ///
        /// 原版所有"成品完成"路径都会走 QualityUtility.SendCraftNotification
        /// （GenRecipe.PostProcessProduct 制作 / Frame.CompleteConstruction 建造 /
        ///  JobDriver_BuildCubeSculpture.PlaceAndFinish 雕刻），一处挂钩即全覆盖。
        /// </summary>
        [HarmonyPatch(typeof(QualityUtility), nameof(QualityUtility.SendCraftNotification))]
        [QingPatchOwner("Event")]
        public static class NodePatch_LegendaryCrafted
        {
            public static void Postfix(Thing thing, Pawn worker)
            {
                if (worker == null || thing == null) return;

                // 只有带品质组件的成品才可能是传奇（原料、半成品没有 CompQuality）
                var compQuality = (thing as ThingWithComps)?.TryGetComp<CompQuality>();
                if (compQuality == null) return;
                if (compQuality.Quality != QualityCategory.Legendary) return;

                TriggerNodes(QING_EventTriggerNodeType.LegendaryCrafted, [worker]);
            }
        }

        /// <summary>
        /// 获得灵感：灵感持有者
        /// 只认 __result == true（真的进入了灵感状态），避免"尝试失败"也发特性。
        /// </summary>
        [HarmonyPatch(typeof(InspirationHandler), nameof(InspirationHandler.TryStartInspiration))]
        [QingPatchOwner("Event")]
        public static class NodePatch_InspirationStarted
        {
            public static void Postfix(InspirationHandler __instance, InspirationDef def, bool __result)
            {
                if (!__result) return;

                var pawn = __instance?.pawn;
                if (pawn == null) return;

                TriggerNodesCore(QING_EventTriggerNodeType.InspirationStarted, null, pawn, def?.defName);
            }
        }

        /// <summary>
        /// 建立 / 被建立心灵链接：链接双方
        ///
        /// HediffSet.AddDirect 是 hediff 进入身体的统一入口；心灵链接双方各有一个 Hediff_PsychicBond，
        /// 所以同一对夫妻会各自触发一次（oncePerPawn 保证每人一生只拿一次特性）。
        /// HediffDef 不能静态缓存：Biotech 未激活时 PsychicBond 根本没注册，必须在运行期懒解析。
        /// </summary>
        [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.AddDirect))]
        [QingPatchOwner("Event")]
        public static class NodePatch_PsychicBonded
        {
            private static HediffDef psychicBondDef;
            private static bool psychicBondDefResolved;

            public static void Postfix(HediffSet __instance, Hediff hediff)
            {
                PerfMonitor.MarkMountDirect(hediff);
                // 高频入口（每次往身体里加 hediff 都走这里）：先做最便宜的短路
                if (hediff?.def == null || __instance == null) return;

                if (!psychicBondDefResolved)
                {
                    psychicBondDefResolved = true;
                    if (ModsConfig.BiotechActive)
                    {
                        psychicBondDef = DefDatabase<HediffDef>.GetNamedSilentFail("PsychicBond");
                    }
                }

                if (psychicBondDef == null || hediff.def != psychicBondDef) return;

                var pawn = __instance.pawn;
                if (pawn == null || pawn.Dead) return;

                TriggerSingle(QING_EventTriggerNodeType.PsychicBonded, pawn);
            }
        }

        /// <summary>
        /// 目睹血肉塑造：施法者所在地图的全体殖民者
        ///
        /// CompAbilityEffect_FleshbeastFromCorpse 属于 Anomaly，但类型本身编在 Assembly-CSharp 主程序集里，
        /// DLC 未激活时不会被实例化，挂补丁是安全的（XML 侧另有 requiredDlc=Anomaly 双保险）。
        /// </summary>
        [HarmonyPatch(typeof(CompAbilityEffect_FleshbeastFromCorpse), nameof(CompAbilityEffect_FleshbeastFromCorpse.Apply))]
        [QingPatchOwner("Event")]
        public static class NodePatch_WitnessedFleshShaping
        {
            public static void Postfix(CompAbilityEffect_FleshbeastFromCorpse __instance)
            {
                // AbilityComp.parent（public 字段）→ Ability.pawn（public 字段）
                var caster = __instance?.parent?.pawn;
                var map = caster?.MapHeld;
                if (map == null) return;

                // 同地图全体殖民者都可能"看见"
                TriggerNodes(QING_EventTriggerNodeType.WitnessedFleshShaping, map.mapPawns.FreeColonistsSpawned);
            }
        }

        /// <summary>
        /// 目睹极光：极光影响地图上的殖民者
        ///
        /// GameCondition_Aurora.Init 由 GameConditionManager.RegisterCondition 调用，
        /// 调用前 gameConditionManager 已赋值，所以 Postfix 里 AffectedMaps 可用。
        /// 一次极光只 Init 一次（持续期间不重复），天然做到"每次极光只判一回"。
        /// </summary>
        [HarmonyPatch(typeof(GameCondition_Aurora), nameof(GameCondition_Aurora.Init))]
        [QingPatchOwner("Event")]
        public static class NodePatch_AuroraSeen
        {
            public static void Postfix(GameCondition_Aurora __instance)
            {
                if (__instance == null) return;

                var maps = __instance.AffectedMaps;
                if (maps == null) return;

                for (int i = 0; i < maps.Count; i++)
                {
                    var map = maps[i];
                    if (map == null) continue;

                    TriggerNodes(QING_EventTriggerNodeType.AuroraSeen, map.mapPawns.FreeColonistsSpawned);
                }
            }
        }

        /// <summary>
        /// 击退机械集群 / 清理虫巢：获得对应思绪者
        ///
        /// 原版给这两个思绪都走 MemoryThoughtHandler.TryGainMemory(Thought_Memory, Pawn)：
        ///   机械集群 - LordJob_MechanoidDefendBase.OnDefeat 给同地图 FreeColonistsSpawned 加 DefeatedMechCluster
        ///   虫巢     - 击毁虫巢时加 DefeatedInsectHive
        ///
        /// 【与已有补丁的关系】该方法已被 Patch_特性心情统一修正 挂了 Prefix(特性免疫) + Postfix(持续时间倍率)。
        /// 本类是同方法的第三个 Postfix，职责独立（只做事件触发），与那两个互补、执行顺序无影响。
        ///
        /// 【为什么还要 GetFirstMemoryOfDef 复核】特性免疫 Prefix 返回 false 时原方法被跳过、思绪没进脑，
        /// 但所有 Postfix 仍会执行 —— 不复核就会"没真正看到战果也给特性"。
        /// </summary>
        [HarmonyPatch(typeof(MemoryThoughtHandler), "TryGainMemory", [typeof(Thought_Memory), typeof(Pawn)])]
        [QingPatchOwner("Event")]
        public static class NodePatch_MechThreatDefeated
        {
            private static ThoughtDef defeatedMechClusterDef;
            private static ThoughtDef defeatedInsectHiveDef;
            private static bool threatThoughtsResolved;

            public static void Postfix(MemoryThoughtHandler __instance, Thought_Memory newThought)
            {
                // 高频入口（每次加记忆都走这里）：先做最便宜的短路
                if (newThought?.def == null || __instance == null) return;

                if (!threatThoughtsResolved)
                {
                    threatThoughtsResolved = true;
                    defeatedMechClusterDef = ThoughtDefOf.DefeatedMechCluster;
                    defeatedInsectHiveDef = ThoughtDefOf.DefeatedInsectHive;
                }

                var def = newThought.def;
                if (def != defeatedMechClusterDef && def != defeatedInsectHiveDef) return;

                // 复核：思绪确实进脑了（排除被特性免疫 Prefix 拦下的情况）
                if (__instance.GetFirstMemoryOfDef(def) == null) return;

                var pawn = __instance.pawn;
                if (pawn == null || pawn.Dead) return;

                TriggerNodesCore(QING_EventTriggerNodeType.MechThreatDefeated, null, pawn,
                    def == defeatedMechClusterDef ? "MechCluster" : "InsectHive");
            }
        }

        /// <summary>原版一次 Add 同时写入双方关系，只在确实从无到有时派发一次。</summary>
        [HarmonyPatch(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.AddDirectRelation))]
        [QingPatchOwner("Event")]
        public static class NodePatch_BondWithAnimal
        {
            public static void Prefix(Pawn_RelationsTracker __instance, PawnRelationDef def, Pawn otherPawn, out bool __state)
            {
                __state = def == PawnRelationDefOf.Bond && otherPawn != null &&
                    Current.ProgramState == ProgramState.Playing && !__instance.DirectRelationExists(def, otherPawn);
            }

            public static void Postfix(Pawn_RelationsTracker __instance, Pawn ___pawn, PawnRelationDef def,
                Pawn otherPawn, bool __state, bool __runOriginal)
            {
                if (!__state || !__runOriginal || !__instance.DirectRelationExists(def, otherPawn)) return;
                var owner = ___pawn.RaceProps.Animal ? otherPawn : ___pawn;
                var animal = owner == ___pawn ? otherPawn : ___pawn;
                if (owner.Dead || animal.Dead || !animal.RaceProps.Animal || !owner.RaceProps.Humanlike) return;
                History.GameComponent_TraitHistory.Instance?.Bond(owner, animal);
                BestFriend.RelationChanged(owner, animal);
                TriggerSingle(QING_EventTriggerNodeType.BondWithAnimal, owner);
            }
        }

        #endregion
    }
}

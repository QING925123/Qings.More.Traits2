using System;
using System.Collections.Generic;
using Verse;
using RimWorld;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件触发中心（Qing_EventTriggerCenter）
    ///
    /// 【定位】
    /// 事件触发框架的统一入口。未来的事件补丁（EventPatches/ 文件夹）拦截游戏原生事件后，
    /// 只需要调用本中心一行代码即可触发对应的 QING_EventDef 并发放奖励。
    ///
    /// 【事件补丁标准写法】（模板见 EventPatches/EventPatches_开发模板.cs）
    ///     [HarmonyPatch(typeof(XXX), "YYY")]
    ///     public static class Patch_结婚事件
    ///     {
    ///         public static void Postfix(Pawn a, Pawn b)
    ///         {
    ///             Qing_EventTriggerCenter.TryTrigger(a, "QING.Event.Marriage");
    ///             Qing_EventTriggerCenter.TryTrigger(b, "QING.Event.Marriage");
    ///         }
    ///     }
    ///
    /// 【触发流程】
    ///     0. 空值防护 + 目标有效性过滤（自由殖民者 + 必须身处地图或世界对象，挡住"幽灵殖民者"）
    ///     1. 按 key 查 DefDatabase&lt;QING_EventDef&gt;（查不到 → 日志警告，放行）
    ///     2. 检查 enabled 总开关
    ///     3. 概率判定（MPSafeRandom.Chance，联机确定性）
    ///     4. 冷却判定（GameComponent_EventTriggerState）
    ///     5. 每人一生一次判定（oncePerPawn）
    ///     6. 执行奖励列表（QING_TraitRewardExecutor.ExecuteRewardList，桥接通用奖励执行器）
    ///     7. 发送通知（信函/浮动消息）
    ///     8. 记录触发状态（冷却 + 每人一次）
    /// </summary>
    public static class Qing_EventTriggerCenter
    {
        /// <summary>
        /// 事件 Def 缓存：key → QING_EventDef
        /// 首次触发时构建，之后 O(1) 查询，避免每次遍历 DefDatabase 做字符串比较
        /// （QING_EventDef 是静态 Def，运行期不会新增，缓存一次即可）
        /// </summary>
        private static Dictionary<string, QING_EventDef> defCache;

        /// <summary>
        /// 按 key 查询事件 Def（带缓存）
        /// </summary>
        private static QING_EventDef GetEventDef(string eventKey)
        {
            if (defCache == null)
            {
                defCache = [];
                foreach (var def in DefDatabase<QING_EventDef>.AllDefs)
                {
                    // 防御：key 为空或重复时跳过，避免缓存冲突
                    if (!string.IsNullOrEmpty(def.key) && !defCache.ContainsKey(def.key))
                    {
                        defCache[def.key] = def;
                    }
                }
            }
            return defCache.TryGetValue(eventKey, out var result) ? result : null;
        }

        /// <summary>
        /// 简化触发入口：目标小人同时作为 traitHolder 与 organizer，地图自动从 Pawn 获取
        /// 适用于绝大多数单目标事件（结婚、出生、家人死亡、招募、复活等）
        /// </summary>
        /// <param name="pawn">事件涉及的小人</param>
        /// <param name="eventKey">事件标识（对应 QING_EventDef.key）</param>
        /// <param name="allowUnplaced">是否允许角色此刻不在任何地图/世界对象中（仅复活瞬间的 Resurrected 节点为 true）</param>
        /// <returns>是否成功触发</returns>
        public static bool TryTrigger(Pawn pawn, string eventKey, bool allowUnplaced = false)
        {
            if (pawn == null) return false;
            return TryTrigger(pawn, pawn, pawn.MapHeld, eventKey, allowUnplaced);
        }

        /// <summary>
        /// 事件目标有效性（中央防线）：
        /// 必须是"玩家在用的自由殖民者"——除 IsFreeColonist 外，还要求确实身处某个地图
        /// （含地图容器/被搬运/地图内建筑）或世界对象（商队、在途运输舱）。
        /// 挡住"幽灵殖民者"：被开局编辑器（精心准备/Character Editor 等）丢弃的角色
        /// 仍满足 IsFreeColonist，但不在任何地图/世界对象中。
        /// allowUnplaced：复活瞬间的角色刚被 ForceSetStateToUnspawned、尚未重新 Spawn，
        /// 此时 MapHeld/GetRootTile 都拿不到位置，只对 Resurrected 节点放行。
        /// </summary>
        private static bool IsValidEventTarget(Pawn pawn, bool allowUnplaced)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead) return false;
            if (!pawn.IsFreeColonist) return false;
            if (allowUnplaced) return true;
            // MapHeld 沿 ParentHolder 链找根 Map（覆盖地图容器、被搬运等）；
            // GetRootTile 沿 ParentHolder 链找世界对象（商队 Caravan、在途运输舱 TravellingTransporters）
            return pawn.MapHeld != null || ThingOwnerUtility.GetRootTile(pawn).Valid;
        }

        /// <summary>
        /// 完整触发入口：可分别指定 traitHolder（奖励持有者）与 organizer（发起者）与地图
        /// 适用于事件涉及多个角色、且需要区分发起者与受益者的场景
        /// （例如"A 的家人去世"事件里，traitHolder 是 A，organizer 可传事件发起者或同为 A）
        /// </summary>
        /// <param name="traitHolder">奖励持有者（奖励 target=Self/AllColonists 等的解析基准）</param>
        /// <param name="organizer">组织/发起者（奖励 target=Organizer/AllParticipants 等用）</param>
        /// <param name="map">地图上下文（奖励 target=AllColonists 等用；可传 null 自动兜底）</param>
        /// <param name="eventKey">事件标识（对应 QING_EventDef.key）</param>
        /// <param name="allowUnplaced">是否允许角色此刻不在任何地图/世界对象中（仅复活瞬间的 Resurrected 节点为 true）</param>
        /// <returns>是否成功触发</returns>
        public static bool TryTrigger(Pawn traitHolder, Pawn organizer, Map map, string eventKey, bool allowUnplaced = false)
        {
            // ---- 0. 空值防护 ----
            if (traitHolder == null || string.IsNullOrEmpty(eventKey)) return false;

            // ---- 0.5 只对"玩家在用的自由殖民者"触发（中央防线）----
            // 全工程所有事件（节点类/骑士爵位等）都汇聚到本入口，在此统一过滤：
            // 非殖民者（NPC/访客/盟友/奴隶/囚犯等）一律不触发，避免"不认识的 NPC 弹窗选特性"。
            // IsValidEventTarget 在 IsFreeColonist（玩家派系 + 人类 + HostFaction==null）之外，
            // 还要求角色不在 Destroyed/Dead 状态、且确实身处地图或世界对象（商队/在途运输舱），
            // 挡住被开局编辑器丢弃、却仍满足 IsFreeColonist 的"幽灵殖民者"。
            if (!IsValidEventTarget(traitHolder, allowUnplaced)) return false;

            // ---- 1. 查找事件 Def（走缓存，O(1)） ----
            QING_EventDef eventDef = GetEventDef(eventKey);
            if (eventDef == null)
            {
                LogUtil.Warning($"[QING_EventSystem] 未找到事件定义: {eventKey}");
                return false;
            }

            // ---- 2. 总开关 ----
            if (!eventDef.enabled) return false;

            // ---- 2.1 DLC 要求拦截：所需 DLC 未激活时直接不触发（防御，避免依赖缺失）----
            // 注意：ModsConfig.IsActive 只认完整 packageId（如 "Ludeon.RimWorld.Biotech"），
            // XML 里配的短名（"Biotech"/"Royalty"）必须经 IsDlcActive 映射后才能正确判断。
            if (!eventDef.requiredDlc.NullOrEmpty() && !IsDlcActive(eventDef.requiredDlc)) return false;

            // ---- 2.5 设置页面的"事件控制"开关（Qing_Mod 设置 → 事件控制 → 游戏事件/QING事件）
            //      未在设置中操作过的事件默认启用（IsEventEnabled 默认 true）；
            //      Settings 空时视为启用（防御，不阻断事件）
            if (Qing_Mod.Settings?.IsEventEnabled(eventDef.defName) == false) return false;

            // ---- 3. 概率判定（联机确定性随机） ----
            if (!MPSafeRandom.Chance(eventDef.chance, traitHolder, "Event_" + eventDef.defName)) return false;

            // ---- 4/5. 状态检查（性能优化：组件只取一次、状态键只拼一次，
            //          原实现单次触发最多 4 次 GetComponent + 4 次字符串拼接）----
            GameComponent_EventTriggerState triggerState = null;
            string stateKey = null;
            if (eventDef.cooldownTicks > 0 || eventDef.oncePerPawn)
            {
                triggerState = EventTriggerStateUtility.GetComponent();
                if (triggerState != null)
                    stateKey = GameComponent_EventTriggerState.BuildStateKey(eventKey, traitHolder);
            }

            // ---- 4. 冷却判定（组件不可用时放行，与原 EventTriggerStateUtility 的保守策略一致）----
            if (eventDef.cooldownTicks > 0 && triggerState != null && !triggerState.CanTriggerByKey(stateKey)) return false;

            // ---- 5. 每人一生一次判定 ----
            if (eventDef.oncePerPawn && triggerState != null && triggerState.HasTriggeredOnceByKey(stateKey)) return false;

            // ---- 6. 特性三选一流程（发信可延迟，替代固定 rewards） ----
            if (eventDef.useTraitChoices)
            {
                return TrySendTraitChoiceLetter(eventDef, traitHolder, eventKey, triggerState, stateKey);
            }

            // ---- 6b. 执行奖励列表（普通流程，桥接通用奖励执行器） ----
            Map effectiveMap = map ?? traitHolder.MapHeld;
            QING_TraitRewardExecutor.ExecuteRewardList(
                eventDef.rewards,
                traitHolder,
                organizer ?? traitHolder,
                effectiveMap,
                0f,
                null);

            // ---- 7. 发送通知（信函优先，其次浮动消息；两者均为翻译 key） ----
            SendEventNotification(eventDef, traitHolder);

            // ---- 8. 记录触发状态 ----
            RecordTriggerState(eventDef, traitHolder, triggerState, stateKey);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING_EventSystem] 事件触发: {eventKey} → {traitHolder.LabelShort}");
            }

            return true;
        }

        /// <summary>
        /// 特性三选一流程：抽取候选 → 发一封信（可延迟）→ 玩家点开弹窗选择
        /// 发信即记录触发状态（锁定冷却/每人一次），防止重复发信
        /// </summary>
        private static bool TrySendTraitChoiceLetter(QING_EventDef eventDef, Pawn pawn, string eventKey,
            GameComponent_EventTriggerState triggerState = null, string stateKey = null)
        {
            // ---- 抽取候选特性 ----
            // 池优先：配了 choiceTraitPoolKey 就完全交给特性池系统（Def 级筛选在池里定义，
            // Pawn 级适配由 choiceFitMode 控制）；没配则退回旧的「前缀 + 白名单」逻辑。
            // 两条路径的抽取权重同源，都是玩家设置里的刷新率（commonality）。
            // 旧分支读的是 [Obsolete] 字段（仅为旧版 XML 兼容而保留），
            // 这里关掉 CS0618 是刻意的：兼容分支必须能编译，且不该在构建日志里刷警告。
#pragma warning disable CS0618 // 类型或成员已过时
            var choices = !eventDef.choiceTraitPoolKey.NullOrEmpty()
                ? Qing_EventTraitChoicesHelper.GenerateCandidatesFromPool(
                    pawn, eventDef.traitChoicesCount, eventDef.choiceTraitPoolKey, eventDef.choiceFitMode)
                : Qing_EventTraitChoicesHelper.GenerateCandidates(
                    pawn, eventDef.traitChoicesCount, eventDef.choiceOnlyQINGTraits, eventDef.choiceTraitPool);
#pragma warning restore CS0618 // 类型或成员已过时
            if (choices.Count == 0)
            {
                LogUtil.Warning($"[QING_EventSystem] 事件 {eventKey} 无可选特性候选（commonality 均为0或与现有特性冲突）");
                return false;
            }

            // ---- 发信即锁定触发状态（冷却 + 每人一生一次） ----
            if (stateKey == null && (eventDef.cooldownTicks > 0 || eventDef.oncePerPawn))
            {
                triggerState = EventTriggerStateUtility.GetComponent();
                stateKey = triggerState != null ? GameComponent_EventTriggerState.BuildStateKey(eventKey, pawn) : null;
            }
            RecordTriggerState(eventDef, pawn, triggerState, stateKey);

            // ---- 随机选择模式（设置勾选）：不弹三选一对话框，直接随机发放并发结果信 ----
            if (Qing_Mod.Settings?.RandomTraitSelection == true)
            {
                return ExecuteRandomTraitSelection(eventDef, pawn, choices);
            }

            // ---- 信封标题与正文（直接文本：默认中文写于 Def XML，英文由 InjectedDefs 覆盖；
            //      Formatted 只替换 {PAWN_nameDef} 等占位符，不做 key 翻译） ----
            string title = eventDef.choiceTitle.NullOrEmpty()
                ? ""
                : new TaggedString(eventDef.choiceTitle).Formatted(pawn.Named("PAWN")).Resolve();
            string text = eventDef.choiceText.NullOrEmpty()
                ? ""
                : new TaggedString(eventDef.choiceText).Formatted(pawn.Named("PAWN")).Resolve();

            // ---- 创建并发送信件 ----
            var letter = QING_EventTraitLetter.Create(pawn, choices, eventKey, eventDef.choiceAllowCancel, title, text);
            if (letter == null) return false;

            Find.LetterStack.ReceiveLetter(letter);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QING_EventSystem] 事件触发(特性三选一): {eventKey} → {pawn.LabelShort}，候选 {choices.Count} 个");
            }
            return true;
        }

        /// <summary>
        /// 随机选择模式：设置勾选"随机选择"后，不再弹三选一对话框，
        /// 直接从候选里随机选一个特性发放（桥接通用奖励执行器），
        /// 并发一封信告知玩家事件后获得了什么特性。
        /// </summary>
        private static bool ExecuteRandomTraitSelection(QING_EventDef eventDef, Pawn pawn, List<Trait> choices)
        {
            try
            {
                // ---- 随机选一个候选（联机确定性随机） ----
                var chosen = MPSafeRandom.SelectFromList(choices, pawn, "EventRandom_" + eventDef.defName);
                if (chosen?.def == null) return false;

                // ---- 桥接通用奖励执行器发放特性 ----
                var rewards = new List<TraitRewardConfig>
                {
                    new() {
                        rewardType = TraitRewardType.TraitGive,
                        target = TraitRewardTarget.Self,
                        traitDef = chosen.def,
                        traitDegree = chosen.Degree
                    }
                };
                QING_TraitRewardExecutor.ExecuteRewardListSimple(rewards, pawn);

                // ---- 发结果信：复用每事件的 choiceTitle/choiceText（美化文案），无需额外编辑 ----
                // 标题 = choiceTitle（为空时回退事件 label）
                // 正文 = choiceText + "获得特性：XXX"
                string title = eventDef.choiceTitle.NullOrEmpty()
                    ? (eventDef.label.NullOrEmpty() ? eventDef.defName : eventDef.label)
                    : new TaggedString(eventDef.choiceTitle).Formatted(pawn.Named("PAWN")).Resolve();

                string text = eventDef.choiceText.NullOrEmpty()
                    ? ""
                    : new TaggedString(eventDef.choiceText).Formatted(pawn.Named("PAWN")).Resolve();
                string gainedLine = "QING_Event_RandomTraitGained".Translate(chosen.LabelCap);

                text = text.NullOrEmpty() ? gainedLine : text + "\n\n" + gainedLine;

                // 使用原版正面蓝信，展示事件结果
                Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.PositiveEvent, new LookTargets(pawn));

                if (Qing_Mod.Settings?.ShowDebugLog == true)
                {
                    LogUtil.Message($"[QING_EventSystem] 事件触发(随机选择): {eventDef.key} → {pawn.LabelShort} 获得特性 {chosen.LabelCap}");
                }
                return true;
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_EventSystem] 事件随机选择执行异常: {ex}");
                return false;
            }
        }

        /// <summary>
        /// 记录事件触发状态（冷却 + 每人一生一次）
        /// 复用调用方已取好的组件与状态键，避免重复 GetComponent / 字符串拼接
        /// </summary>
        private static void RecordTriggerState(QING_EventDef eventDef, Pawn pawn,
            GameComponent_EventTriggerState triggerState, string stateKey)
        {
            if (triggerState == null || stateKey == null) return;

            if (eventDef.cooldownTicks > 0)
            {
                triggerState.SetCooldownByKey(stateKey, eventDef.cooldownTicks);
            }
            if (eventDef.oncePerPawn)
            {
                triggerState.RecordOnceByKey(stateKey);
            }
        }

        /// <summary>
        /// 事件通知发送（翻译 key 语义，符合项目本地化规范）
        /// 优先发送信函（letterTitleKey + letterTextKey），否则发送浮动消息（messageText 视为翻译 key）
        /// </summary>
        private static void SendEventNotification(QING_EventDef eventDef, Pawn pawn)
        {
            if (eventDef == null || pawn == null) return;

            try
            {
                // ---- 信函分支：letterTitleKey + letterTextKey 均在 Keyed 文件中定义 ----
                if (!string.IsNullOrEmpty(eventDef.letterTitleKey) && !string.IsNullOrEmpty(eventDef.letterTextKey))
                {
                    QING_TraitRewardExecutor.SendNotification(
                        null, null, pawn, eventDef.letterTitleKey, eventDef.letterTextKey, eventDef.defName);
                    return;
                }

                // ---- 浮动消息分支：messageText 是翻译 key，显示时自动本地化 ----
                if (!string.IsNullOrEmpty(eventDef.messageText))
                {
                    string localized = eventDef.messageText.Translate(pawn.Named("PAWN")).Resolve();
                    Messages.Message(localized, new LookTargets(pawn),
                        QING_TraitRewardExecutor.ResolveMessageType(eventDef.messageType));
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_EventSystem] 事件通知发送异常: {ex}");
            }
        }

        /// <summary>
        /// 判断指定 DLC 是否激活（兼容短名与完整 packageId）
        /// 短名映射：Biotech/Royalty/Ideology/Anomaly/Odyssey → Ludeon.RimWorld.XXX
        /// （ModsConfig.IsActive 只认完整 packageId，直接传 "Biotech" 会永远返回 false，
        ///   导致 requiredDlc 配置的事件被静默拦截）
        /// </summary>
        private static bool IsDlcActive(string dlcId)
        {
            if (dlcId.NullOrEmpty()) return true;

            string packageId = dlcId switch
            {
                "Biotech" => "Ludeon.RimWorld.Biotech",
                "Royalty" => "Ludeon.RimWorld.Royalty",
                "Ideology" => "Ludeon.RimWorld.Ideology",
                "Anomaly" => "Ludeon.RimWorld.Anomaly",
                "Odyssey" => "Ludeon.RimWorld.Odyssey",
                _ => dlcId
            };
            return ModsConfig.IsActive(packageId);
        }
    }
}

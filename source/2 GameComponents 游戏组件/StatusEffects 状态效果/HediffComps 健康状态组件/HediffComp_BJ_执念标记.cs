using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 病娇执念标记组件
    /// 附加在被执念目标身上的健康状态组件
    /// 
    /// 核心职责：
    /// 1. 记录执念来源（施加此状态的角色）
    /// 2. 显示执念来源信息（UI标签："被XXX执念"）
    /// 3. 被动响应：Hediff被移除时通知施法者刷新技能
    /// 4. 提供静态查询接口
    /// 
    /// 设计理念：
    /// 此组件专注于"数据存储"和"被动响应"
    /// 所有主动检测逻辑由GameComponent_BJ_执念管理器负责
    /// 
    /// 为什么分离？
    /// - HediffComp在宿主死亡后停止运行，无法做死亡检测
    /// - GameComponent运行在游戏层面，不受任何角色状态影响
    /// - 职责单一：标记数据+显示，管理器=检测+清理
    /// </summary>
    public class HediffComp_BJ_执念标记 : HediffComp
    {
        /// <summary>
    /// 组件属性
    /// </summary>
    public HediffCompProperties_BJ_执念标记 Props => (HediffCompProperties_BJ_执念标记)props;

    /// <summary>
    /// 执念来源（施加此状态的角色）
    /// 在技能使用时由Ability Comp设置
    /// </summary>
    private Pawn obsessionSource;

    /// <summary>
    /// 上次触发护主狂怒的时间（用于冷却检测）
    /// 防止短时间内频繁触发增益
    /// </summary>
    public int lastRageTriggerTime = -99999;

    /// <summary>
    /// 死亡处理已执行标志
    /// 防止 Notify_PawnDied、CompPostPostRemoved、NotifyTargetDied 重复触发死亡逻辑
    /// </summary>
    private bool deathProcessed = false;

    #region 序列化支持

    /// <summary>
    /// 保存/加载执念来源数据
    /// 解决存档加载后施法者信息丢失的核心bug
    /// 
    /// 使用 CompExposeData（HediffComp的序列化钩子，而非ExposeData）
    /// Scribe_References.Look 正确处理 Pawn 引用的跨存档加载和失效检测
    /// </summary>
    public override void CompExposeData()
    {
        base.CompExposeData();

        // 【2026-12 修复】不再用 obsessionSource.Map == null 判定引用失效。
        // 原因：远行队 / 世界地图上的 Pawn 处于 despawn 状态，Thing.Map 必然返回 null
        //（1.7 实测：mapIndexOrState < 0 → null），但这不代表引用无效 ——
        // Scribe_References.Look 保存的是 GetUniqueLoadID()，只要该 Pawn 仍被序列化
        //（远行队成员 / WorldPawns 池），读档时 LoadedObjectDirectory 就能正常解析回来。
        //
        // 旧实现的问题：在 Saving 分支里直接把字段置 null，连内存中的关系一起清掉，
        // 所以病娇一踏上远行队，只要期间发生任意一次存档（autosave 就够），
        // 回家后执念关系凭空消失、心情线与技能判定全部失效，只能重新施加。
        //
        // 现在只清理「确定已经无法再引用」的状态：已销毁 / 已死亡。
        if (Scribe.mode == LoadSaveMode.Saving
            && obsessionSource != null
            && (obsessionSource.Destroyed || obsessionSource.Dead))
        {
            obsessionSource = null;
        }

        Scribe_References.Look(ref obsessionSource, "obsessionSource");
        Scribe_Values.Look(ref deathProcessed, "deathProcessed");
    }

    #endregion

        #region 执念来源管理

        /// <summary>
        /// 设置执念来源
        /// 由技能效果组件在赋予Hediff后调用
        /// </summary>
        /// <param name="source">施加执念的角色</param>
        public void SetObsessionSource(Pawn source)
        {
            if (obsessionSource != null && obsessionSource != source)
                GameComponent_BJ_执念管理器.MarkRemoved(obsessionSource, parent.pawn);
            obsessionSource = source;
            GameComponent_BJ_执念管理器.RegisterObsession(source, parent.pawn);
            
            // 新执念建立时，重置死亡处理标志
            deathProcessed = false;
            
            LogUtil.Message($"[QING_BJ] 病娇执念关系已建立: {source?.LabelShort ?? "未知"} -> {parent.pawn.LabelShort}");
        }

        /// <summary>
        /// 清空执念来源（关系被动终止时使用）
        ///
        /// 与 SetObsessionSource(null) 的区别：
        /// - 不写「关系已建立」日志（调用方是终止流程，写建立日志会误导排查）
        /// - 不重置 deathProcessed（关系已经终止，不需要再走死亡善后）
        ///
        /// 典型调用点：施法者已死亡/失去病娇特性后由管理器清理残留 Hediff 之前，
        /// 先把来源清空，避免 RemoveHediff 触发 CompPostPostRemoved 的死亡分支，
        /// 在病娇早已不存在的情况下还去加丧亲记忆或触发精神崩溃。
        /// </summary>
        public void ClearObsessionSource()
        {
            GameComponent_BJ_执念管理器.MarkRemoved(obsessionSource, parent.pawn);
            obsessionSource = null;
        }

        /// <summary>
        /// 获取执念来源角色（公开属性，供外部访问）
        /// </summary>
        public Pawn ObsessionSource => obsessionSource;

        /// <summary>
        /// 获取执念来源角色
        /// </summary>
        /// <returns>施加此执念的角色，可能为null</returns>
        public Pawn GetObsessionSource()
        {
            return obsessionSource;
        }

        #endregion

        /// <summary>
        /// 组件附加标签 - 显示执念来源信息
        /// 让被执念者健康面板显示"被XXX执念"
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                if (obsessionSource != null && !obsessionSource.Destroyed)
                {
                    return "QING_BJ.ObsessionLabel".Translate(obsessionSource.LabelShort);
                }
                return null;
            }
        }

        #region 被动响应：Pawn死亡时立即通知
        /// <summary>
        /// 当宿主Pawn死亡时调用（RimWorld内置钩子）
        /// 
        /// 这是最直接、最高效的死亡检测方式！
        /// 当被执念的目标死亡时，此方法会被自动调用，无需遍历所有Pawn
        /// </summary>
        /// <param name="dinfo">伤害信息</param>
        /// <param name="culprit">导致死亡的Hediff</param>
        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);

            // 防重复执行：如果死亡处理已经完成，跳过
            if (deathProcessed)
            {
                LogUtil.Message($"[QING_BJ] Notify_PawnDied: 死亡处理已执行，跳过（防重复）");
                return;
            }

            // 如果没有记录的施法者或施法者已失效，无法通知
            if (obsessionSource == null || obsessionSource.Destroyed || obsessionSource.Dead)
                return;

            // 标记死亡处理已开始
            deathProcessed = true;

            LogUtil.Message($"[QING_BJ] 执念目标{parent.pawn.LabelShort}已死亡，立即通知施法者{obsessionSource.LabelShort}");

            // 目标死亡时的特殊处理：触发丧亲之痛和杀意狂怒
            RefreshCasterAbilityOnTargetDeath();
        }

        #endregion

        #region 被动响应：Hediff移除时刷新技能
        /// <summary>
        /// Hediff被移除后调用（被动响应机制）
        /// 
        /// 触发场景：
        /// 1. 医疗操作移除了Hediff -> 直接触发
        /// 2. 其他mod/原因移除 -> 同样触发
        /// 3. 目标死亡时，Hediff会被移除，触发此方法
        /// 
        /// 统一处理：通知施法者其执念已解除，刷新技能冷却
        /// </summary>
        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            GameComponent_BJ_执念管理器.MarkRemoved(obsessionSource, parent.pawn);

            // 施法者有效性检查
            // 注意：施法者为null不一定是错误，可能是以下合理情况：
            // 1. 施法者角色已离开地图/死亡并被清理
            // 2. 跨存档加载时原施法者已不存在
            // 这些情况都视为正常清理流程，记录信息日志即可
            if (obsessionSource == null)
            {
                LogUtil.Message("[QING_BJ] CompPostPostRemoved: 施法者为null（可能已被清理），正常跳过");
                return;
            }
            if (obsessionSource.Destroyed)
            {
                LogUtil.Message("[QING_BJ] CompPostPostRemoved: 施法者已销毁，正常跳过");
                return;
            }
            if (obsessionSource.Dead)
            {
                LogUtil.Message("[QING_BJ] CompPostPostRemoved: 施法者已死亡，正常跳过");
                return;
            }

            // 判断是否是因为死亡导致的Hediff移除
            bool isDeath = parent.pawn != null && parent.pawn.Dead;
            LogUtil.Message($"[QING_BJ] CompPostPostRemoved: 目标={parent.pawn?.LabelShort ?? "null"}, 目标死亡={isDeath}, 施法者={obsessionSource.LabelShort}");

            if (isDeath)
            {
                // 防重复执行：如果 Notify_PawnDied 已经处理过，跳过
                if (deathProcessed)
                {
                    LogUtil.Message($"[QING_BJ] CompPostPostRemoved: 死亡处理已由Notify_PawnDied完成，跳过（防重复）");
                    return;
                }

                // 标记死亡处理已完成
                deathProcessed = true;

                // 目标死亡时：触发完整的死亡处理逻辑（丧亲之痛+杀意狂怒）
                RefreshCasterAbilityOnTargetDeath();
            }
            else
            {
                // 非死亡情况：仅刷新技能冷却
                RefreshCasterAbilityCooldown();
            }
        }

        /// <summary>
        /// 刷新施法者的病娇执念技能冷却
        /// 让施法者可以重新使用技能选择新的执念目标
        /// </summary>
        private void RefreshCasterAbilityCooldown()
        {
            if (obsessionSource?.abilities == null)
                return;

            // 使用统一的工具方法查找并重置冷却
            bool success = AbilityUtility.FindAndResetCooldown(obsessionSource, "QING_Ability_Obsession", "QING_BJ.HediffRemoved");
            
            if (success)
            {
                LogUtil.Message($"[QING_BJ] {obsessionSource.LabelShort}的执念已解除（Hediff移除触发），技能已刷新");
            }
        }

        #endregion

        #region 静态查询方法
        /// <summary>
        /// 静态方法：检测指定Pawn是否拥有执念标记
        /// 供外部系统快速查询，无需遍历所有Hediff
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>如果存在执念标记则返回对应组件实例，否则返回null</returns>
        public static HediffComp_BJ_执念标记 GetObsessionMark(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
                return null;

            var allHediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < allHediffs.Count; i++)
            {
                var comp = allHediffs[i].TryGetComp<HediffComp_BJ_执念标记>();
                if (comp != null)
                    return comp;
            }

            return null;
        }

        /// <summary>
        /// 静态方法：按来源精确查找执念标记
        ///
        /// 为什么需要它？
        /// 同一个目标身上可能残留多条同 def 的 Hediff（历史存档、异常重复施放等），
        /// GetObsessionMark 只返回第一条，一旦第一条的来源不是我们要找的人，
        /// 关系校验就会整体失败（原实现里换绑/清理判断都踩过这个坑）。
        /// </summary>
        /// <param name="pawn">被执念的目标</param>
        /// <param name="source">执念来源（病娇）</param>
        /// <returns>来源匹配的组件，没有则返回null</returns>
        public static HediffComp_BJ_执念标记 GetObsessionMark(Pawn pawn, Pawn source)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
                return null;

            var allHediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < allHediffs.Count; i++)
            {
                var comp = allHediffs[i].TryGetComp<HediffComp_BJ_执念标记>();
                if (comp != null && comp.obsessionSource == source)
                    return comp;
            }

            return null;
        }

        /// <summary>
        /// 静态方法：查找「尚未绑定来源」的执念标记
        ///
        /// Apply 阶段专用：CompProperties_AbilityGiveHediff 会先按 XML 顺序创建 Hediff，
        /// 此时新建的那条 source 为 null。用它精确定位本次新建的实例，
        /// 避免误改别人已经绑定的执念（抢绑 bug）。
        /// </summary>
        public static HediffComp_BJ_执念标记 GetUnboundObsessionMark(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
                return null;

            var allHediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < allHediffs.Count; i++)
            {
                var comp = allHediffs[i].TryGetComp<HediffComp_BJ_执念标记>();
                if (comp != null && comp.obsessionSource == null)
                    return comp;
            }

            return null;
        }

        /// <summary>
        /// 静态方法：简化版检测，仅返回bool
        /// </summary>
        /// <param name="pawn">要检测的角色</param>
        /// <returns>true表示该Pawn被某人执念</returns>
        public static bool HasObsessionMark(Pawn pawn)
        {
            return GetObsessionMark(pawn) != null;
        }

        #endregion
        
        #region 死亡回调接口（供外部调用）
        /// <summary>
        /// 外部调用的死亡通知接口
        /// 当被执念的目标死亡时，由外部系统（如GameComponent或补丁）调用此方法
        /// 
        /// 这是解决"HediffComp在宿主死后停止运行"问题的关键接口
        /// 通过让外部的、持续运行的系统来通知此组件目标已死亡
        /// </summary>
        public void NotifyTargetDied()
        {
            if (obsessionSource == null || obsessionSource.Destroyed || obsessionSource.Dead)
            {
                LogUtil.Warning($"[QING_BJ] 无法通知施法者：施法者无效");
                return;
            }

            // 防重复执行：如果死亡处理已经完成，跳过
            if (deathProcessed)
            {
                LogUtil.Message($"[QING_BJ] NotifyTargetDied: 死亡处理已执行，跳过（防重复）");
                return;
            }

            // 标记死亡处理已开始
            deathProcessed = true;

            LogUtil.Message($"[QING_BJ] 收到死亡通知: {parent.pawn.LabelShort}已死亡，通知施法者{obsessionSource.LabelShort}");

            // 刷新施法者技能
            RefreshCasterAbilityOnTargetDeath();
        }

        /// <summary>
        /// 目标死亡时的技能刷新逻辑
        /// 与普通的Hediff移除不同，这里会发送特殊的通知消息
        /// 并触发病娇的精神崩溃（杀意狂怒）
        /// </summary>
        private void RefreshCasterAbilityOnTargetDeath()
        {
            if (obsessionSource?.abilities == null)
                return;

            var abilities = obsessionSource.abilities.abilities;
            for (int i = 0; i < abilities.Count; i++)
            {
                if (abilities[i].def.defName == "QING_Ability_Obsession")
                {
                    // 使用统一的工具方法重置冷却（包含标准API+反射双重保险）
                    AbilityUtility.ForceResetCooldown(abilities[i], "QING_BJ");

                    LogUtil.Message($"[QING_BJ] {obsessionSource.LabelShort}的病娇执念技能已因目标死亡而刷新！");

                    // 发送游戏内消息通知玩家（仅对玩家阵营角色）
                    if (obsessionSource.Faction == Faction.OfPlayer)
                    {
                        Messages.Message(
                            "QING_BJ.ObsessionTargetDied".Translate(
                                obsessionSource.LabelShort,
                                parent.pawn.LabelShort),
                            obsessionSource,
                            MessageTypeDefOf.NegativeEvent
                        );
                    }

                    break;
                }
            }

            // 触发病娇精神崩溃：杀意狂怒
            TriggerYandereBreakdown();

            // 添加丧亲之痛记忆（10天高额心情减益）
            AddGriefMemory();
        }

        /// <summary>
        /// 为病娇角色添加丧亲之痛记忆
        /// 
        /// 使用 Thought_Memory 类型，持续10天
        /// 心情减益：-30
        /// </summary>
        private void AddGriefMemory()
        {
            if (obsessionSource?.needs?.mood?.thoughts?.memories == null)
                return;

            ThoughtDef griefDef = ThoughtDef.Named("QING_BJ_Grief");
            
            if (griefDef == null)
            {
                LogUtil.Error($"[QING_BJ] 无法找到丧亲之痛ThoughtDef: QING_BJ_Grief");
                return;
            }

            // 添加丧亲之痛记忆（自动处理 {0}{1} 占位符）
            obsessionSource.needs.mood.thoughts.memories.TryGainMemory(griefDef, parent.pawn);

            LogUtil.Message($"[QING_BJ] {obsessionSource.LabelShort}因{parent.pawn.LabelShort}死亡而陷入丧亲之痛（持续10天）");
        }

        /// <summary>
        /// 触发病娇的杀意狂怒崩溃
        /// 当执念目标死亡时，病娇会陷入无法控制的暴怒状态
        /// 
        /// 使用原版 MentalStateDef: MurderousRage（杀意狂怒）
        /// 效果：攻击视野内最近的任何生物
        /// </summary>
        private void TriggerYandereBreakdown()
        {
            if (obsessionSource == null || obsessionSource.Dead || obsessionSource.Destroyed)
                return;

            // 检查是否已经有精神状态
            if (obsessionSource.InMentalState)
                return;

            // 获取原版杀意狂怒定义
            MentalStateDef murderousRageDef = DefDatabase<MentalStateDef>.GetNamedSilentFail("MurderousRage");
            if (murderousRageDef == null)
            {
                LogUtil.Warning($"[QING_BJ] 无法找到MurderousRage定义，跳过精神崩溃触发");
                return;
            }

            // 触发杀意狂怒
            bool success = obsessionSource.mindState.mentalStateHandler.TryStartMentalState(
                murderousRageDef,
                parent.pawn.LabelShort,  // 原因：目标的名字
                forceWake: true          // 强制唤醒
            );

            if (success)
            {
                LogUtil.Message($"[QING_BJ] {obsessionSource.LabelShort}因{parent.pawn.LabelShort}的死亡而陷入杀意狂怒！");
                
                // 发送特殊的崩溃消息
                if (obsessionSource.Faction == Faction.OfPlayer)
                {
                    Messages.Message(
                        "QING_BJ.YandereBreakdown".Translate(
                            obsessionSource.LabelShort,
                            parent.pawn.LabelShort),
                        obsessionSource,
                        MessageTypeDefOf.ThreatBig  // 红色威胁消息
                    );
                }
            }
            else
            {
                LogUtil.Warning($"[QING_BJ] {obsessionSource.LabelShort}未能进入杀意狂怒状态");
            }
        }

        #endregion
    }
}

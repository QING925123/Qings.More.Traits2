using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 病娇执念锁定组件属性
    /// 用于配置技能的执念锁定行为
    /// </summary>
    public class CompProperties_AbilityBJ_ObsessionLock : CompProperties_AbilityEffect
    {
        /// <summary>
        /// 要检测的执念Hediff定义名
        /// 默认为 QING_Hediff_Obsession
        /// </summary>
        public string obsessionHediffDef = "QING_Hediff_Obsession";

        /// <summary>
        /// 技能被禁用时显示的原因文本Key
        /// 翻译文件中需提供对应翻译
        /// </summary>
        public string lockedMessageKey = "QING_BJ.ObsessionAbilityLocked";

        /// <summary>
        /// 构造函数：绑定组件类
        /// </summary>
        public CompProperties_AbilityBJ_ObsessionLock()
        {
            this.compClass = typeof(CompAbilityEffect_BJ_执念锁定);
        }
    }

    /// <summary>
    /// 病娇执念锁定组件
    /// 附加在"病娇执念"技能上的效果组件
    ///
    /// 核心功能：
    /// 1. 在技能尝试使用时检测施法者是否已经对某人施加了执念
    /// 2. 如果施法者已有活跃的执念目标 → 禁用技能并显示提示消息
    /// 3. 如果施法者没有执念目标 → 允许正常使用技能
    ///
    /// 检测机制：
    /// - 遍历地图上所有Pawn，查找其身上的 QING_Hediff_Obsession
    /// - 检查该Hediff的执念标记组件中的来源是否为当前施法者
    /// - 若找到匹配项，说明施法者已有执念目标，禁止再次使用
    ///
    /// 工作流程：
    /// Valid() → 检测执念状态 → 返回bool决定是否可用
    /// </summary>
    public class CompAbilityEffect_BJ_执念锁定 : CompAbilityEffect
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public new CompProperties_AbilityBJ_ObsessionLock Props =>
            (CompProperties_AbilityBJ_ObsessionLock)this.props;

        /// <summary>
        /// 验证技能是否可以使用
        /// 在玩家点击技能时调用
        ///
        /// 核心逻辑（重构版）：
        /// 1. 获取施法者Pawn
        /// 2. 查找施法者的执念目标
        /// 3. 如果目标存活 → 禁用（返回false）
        /// 4. 如果目标已死亡/销毁 → 清理Hediff + 刷新冷却 + 允许使用（返回true）
        /// 5. 如果没有执念目标 → 允许使用（返回true）
        /// </summary>
        /// <param name="target">目标信息（此组件不使用）</param>
        /// <param name="throwMessages">是否显示错误消息</param>
        /// <returns>true表示可以施放，false表示不可施放</returns>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            // 获取施法者
            Pawn caster = parent.pawn;
            if (caster == null || caster.Dead || caster.Destroyed)
                return false;

            // 查找施法者的执念目标
            Pawn obsessionTarget = FindObsessionTarget(caster);

            // 情况1：没有执念目标 → 允许使用（但要检查是否是因为目标死亡导致找不到）
            if (obsessionTarget == null)
            {
                LogUtil.Message($"[QING_BJ] Valid: 未找到执念目标，施法者={caster.LabelShort}, 技能冷却剩余={parent.CooldownTicksRemaining}");
                
                // 如果技能处于冷却状态，可能是因为目标已死亡但冷却未刷新
                // 主动刷新冷却，让技能可用
                if (parent.CooldownTicksRemaining > 0)
                {
                    LogUtil.Message($"[QING_BJ] Valid: 技能处于冷却状态，强制刷新冷却");
                    
                    // 使用统一的工具方法重置冷却（包含标准API+反射双重保险）
                    AbilityUtility.ForceResetCooldown(parent, "QING_BJ.Valid");
                }
                
                // 直接返回true，允许使用技能
                // 因为我们已经确认没有执念目标，且已经处理了冷却问题
                return true;
            }

            // 情况2：有执念目标且存活 → 禁用技能
            if (!obsessionTarget.Dead && !obsessionTarget.Destroyed)
            {
                if (throwMessages)
                {
                    string message = Props.lockedMessageKey.Translate(
                        caster.LabelShort,
                        obsessionTarget.LabelShort);
                    Messages.Message(message, caster, MessageTypeDefOf.RejectInput);
                }
                return false;
            }

            // 情况3：有执念目标但已死亡/销毁 → 清理并允许使用
            CleanDeadObsession(caster, obsessionTarget);
            // 直接返回true，允许使用技能
            return true;
        }

        /// <summary>
        /// 查找指定施法者的执念目标
        /// 遍历地图上所有Pawn，查找被此施法者执念的目标
        /// 
        /// 多病娇支持：每个病娇角色独立查找自己的执念目标，互不影响
        /// 
        /// 注意：目标死亡的检测主要由 HediffComp_BJ_执念标记.Notify_PawnDied() 处理
        /// 此方法主要用于技能使用前的验证
        /// </summary>
        /// <param name="caster">要查找的施法者</param>
        /// <returns>执念目标Pawn，如果没有则返回null</returns>
        private Pawn FindObsessionTarget(Pawn caster)
        {
            // 安全检查
            if (caster.Map == null)
                return null;

            // 获取执念Hediff定义
            HediffDef obsessionDef = HediffDef.Named(Props.obsessionHediffDef);
            if (obsessionDef == null)
            {
                LogUtil.Error($"[QING_BJ] 无法找到执念Hediff定义: {Props.obsessionHediffDef}");
                return null;
            }

            // 遍历地图上所有Pawn，查找是否有被此人执念的目标
            List<Pawn> allPawns = caster.Map.mapPawns.AllPawns;
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn targetPawn = allPawns[i];

                // 检查目标是否有执念Hediff
                if (!targetPawn.health.hediffSet.HasHediff(obsessionDef))
                    continue;

                // 获取执念标记组件
                var markComp = HediffComp_BJ_执念标记.GetObsessionMark(targetPawn);
                if (markComp == null)
                    continue;

                // 检查执念来源是否为当前施法者
                Pawn source = markComp.GetObsessionSource();
                if (source == caster)
                {
                    // 找到了！返回这个执念目标（不管它是否存活）
                    return targetPawn;
                }
            }

            // 没有找到任何执念目标
            return null;
        }

        /// <summary>
        /// 清理已死亡的执念状态
        /// 当检测到执念目标已死亡/销毁时调用
        /// 
        /// 执行操作：
        /// 1. 移除死亡目标身上的执念Hediff（如果还存在）
        /// 2. 刷新施法者的技能冷却为0，使其可以重新使用
        /// 3. 发送通知消息给玩家
        /// </summary>
        /// <param name="caster">施法者（病娇角色）</param>
        /// <param name="deadTarget">已死亡的执念目标</param>
        private void CleanDeadObsession(Pawn caster, Pawn deadTarget)
        {
            // 移除死亡目标身上的执念Hediff（如果还存在）
            HediffDef obsessionDef = HediffDef.Named(Props.obsessionHediffDef);
            if (obsessionDef != null && deadTarget.health?.hediffSet != null)
            {
                var hediffs = deadTarget.health.hediffSet.hediffs;
                for (int i = hediffs.Count - 1; i >= 0; i--)
                {
                    if (hediffs[i].def == obsessionDef)
                    {
                        deadTarget.health.RemoveHediff(hediffs[i]);
                    }
                }
            }

            // 刷新施法者的技能冷却，让技能立即可用
            parent.StartCooldown(0);

            // 发送消息通知玩家（仅对玩家阵营）
            if (caster.Faction == Faction.OfPlayer)
            {
                Messages.Message(
                    "QING_BJ.ObsessionTargetDied".Translate(
                        caster.LabelShort,
                        deadTarget.LabelShort),
                    caster,
                    MessageTypeDefOf.NegativeEvent
                );
            }

            LogUtil.Message($"[QING_BJ] {caster.LabelShort}的执念目标{deadTarget.LabelShort}已死亡，技能冷却已刷新");
        }

        /// <summary>
        /// 技能效果执行后调用
        /// 在成功赋予目标执念状态后，设置执念来源信息
        ///
        /// 注意：此方法在 CompAbilityEffect_GiveHediff 之后调用，
        /// 所以此时目标身上已经有了执念Hediff
        /// </summary>
        /// <param name="target">技能目标</param>
        /// <param name="outComps">输出的新创建的Hediff列表</param>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            // 确保执念全局管理器已注册并运行
            // 这会在第一次使用技能时激活死亡检测机制
            _ = GameComponent_BJ_执念管理器.Instance;

            // 获取目标和施法者
            Pawn targetPawn = target.Pawn;
            Pawn caster = parent.pawn;

            if (targetPawn == null || caster == null)
                return;

            // 获取刚赋予的执念Hediff的标记组件
            var markComp = HediffComp_BJ_执念标记.GetObsessionMark(targetPawn);
            if (markComp != null)
            {
                // 设置执念来源为施法者
                markComp.SetObsessionSource(caster);

                // 同步写入执念反向索引（病娇 → 目标）
                // 这样情境心情/社交看法的查询可以 O(1) 命中，无需再全图扫描
                GameComponent_BJ_执念管理器.RegisterObsession(caster, targetPawn);

                // 立即刷新施法者的情境心情缓存
                // 原因：病娇距离心情（ThoughtWorker_BJ_Proximity）是情境心情，
                // 默认每100tick才重新计算一次。
                // 如果不主动刷新，释放技能后需要等约1.67秒才会显示距离心情。
                // 存读档后生效也是因为加载时心情系统会重新初始化。
                if (caster.needs?.mood?.thoughts?.situational != null)
                {
                    caster.needs.mood.thoughts.situational.Notify_SituationalThoughtsDirty();
                }

                // 可选：发送确认消息（仅对玩家阵营角色）
                if (caster.Faction == Faction.OfPlayer)
                {
                    Messages.Message(
                        "QING_BJ.ObsessionApplied".Translate(caster.LabelShort, targetPawn.LabelShort),
                        caster,
                        MessageTypeDefOf.PositiveEvent
                    );
                }
            }
        }
    }
}

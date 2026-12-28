using RimWorld;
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
        /// 技能被禁用时显示的原因文本Key（参数：施法者名、现有目标名）
        /// 翻译文件中需提供对应翻译
        /// </summary>
        public string lockedMessageKey = "QING_BJ.ObsessionAbilityLocked";

        /// <summary>
        /// 目标是自己时的提示文本Key（参数：施法者名）
        /// </summary>
        public string selfMessageKey = "QING_BJ.TargetSelf";

        /// <summary>
        /// 目标已经被执念时的提示文本Key（参数：施法者名、目标名）
        /// </summary>
        public string alreadyObsessedMessageKey = "QING_BJ.TargetAlreadyObsessed";

        /// <summary>
        /// 目标无效（空 / 已死亡 / 已销毁）时的提示文本Key（参数：施法者名）
        /// </summary>
        public string invalidTargetMessageKey = "QING_BJ.TargetInvalid";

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
    /// 1. 施放前校验：目标合法、不是自己、没有已被别人执念、施法者自己还没有存活目标
    /// 2. 施放后绑定：把执念来源写进"本次新建"的那条 Hediff，并写入反向索引
    ///
    /// 关系查询统一走 GameComponent_BJ_执念管理器：
    /// 管理器会扫「已加载地图 → 远行队 → 世界 Pawn 池」三段，
    /// 因此目标远行（Map == null）时关系依然成立，不需要重新绑定。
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
        ///
        /// 重要：本方法必须是「只读」的。
        /// 1.7 里 Verb.ValidateTarget 会被 Verb_CastAbility.OnGUI 每帧调用，
        /// 而它内部会调用各个 CompAbilityEffect 的 Valid。
        /// 历史实现在 Valid 里重置冷却、发消息、删 Hediff，
        /// 结果就是：打开瞄准界面后冷却被反复清零、日志每帧刷屏、全图扫描每帧执行。
        ///
        /// 禁止条件：
        /// 1. 目标非法（空 / 已死亡 / 已销毁）
        /// 2. 目标就是施法者本人
        /// 3. 目标身上已有执念（不论来源是谁，保证一个目标只被一个人执念）
        /// 4. 施法者已经有一个存活的执念目标（目标远行也算）
        /// </summary>
        /// <param name="target">目标信息</param>
        /// <param name="throwMessages">是否显示错误消息（框架一般只在非每帧路径上传 true）</param>
        /// <returns>true表示可以施放，false表示不可施放</returns>
        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent?.pawn;
            if (caster == null || caster.Dead || caster.Destroyed)
                return false;

            Pawn targetPawn = target.Pawn;
            if (targetPawn == null || targetPawn.Dead || !targetPawn.Spawned || targetPawn.Map != caster.Map)
                return Reject(throwMessages, Props.invalidTargetMessageKey, caster, null);

            // 不能对自己使用：执念是「对他人」的关系
            if (targetPawn == caster)
                return Reject(throwMessages, Props.selfMessageKey, caster, targetPawn);

            // 目标已被任何人执念 → 禁止（避免一条 Hediff 上叠两层关系，也避免抢绑）
            if (HediffComp_BJ_执念标记.HasObsessionMark(targetPawn))
                return Reject(throwMessages, Props.alreadyObsessedMessageKey, caster, targetPawn);

            // 施法者已有存活目标 → 禁止
            // 管理器现在会扫地图 + 远行队 + 世界 Pawn 池，目标远行时也算「已有目标」
            Pawn existing = GameComponent_BJ_执念管理器.GetObsessionTarget(caster);
            if (existing != null && !existing.Dead && !existing.Destroyed)
                return Reject(throwMessages, Props.lockedMessageKey, caster, existing);

            return true;
        }

        /// <summary>
        /// 统一的拒绝逻辑：可选地弹出提示消息，并返回 false
        /// </summary>
        private bool Reject(bool throwMessages, string key, Pawn caster, Pawn target)
        {
            if (!throwMessages || key.NullOrEmpty() || caster == null)
                return false;

            // 先 ToString() 再拼：1.7 的 TaggedString 隐式转 string 会 StripTags，
            // 直接赋给 string 会把动态参数里的富文本一起剥掉
            string message = target != null
                ? key.Translate(caster.LabelShort, target.LabelShort).ToString()
                : key.Translate(caster.LabelShort).ToString();

            Messages.Message(message, caster, MessageTypeDefOf.RejectInput);
            return false;
        }

        /// <summary>
        /// 技能效果执行后调用
        ///
        /// XML 里 CompAbilityEffect_GiveHediff 排在本组件之前，
        /// 所以进入这里时目标身上已经有一条「刚创建、来源为 null」的执念 Hediff。
        ///
        /// 必须用 GetUnboundObsessionMark 精确定位本次新建的实例：
        /// GetObsessionMark 只返回第一条，目标身上若有其他来源的残留标记，
        /// 就会改错对象，造成「抢绑」（别人的执念被改成自己的，自己的仍是 null）。
        /// </summary>
        /// <param name="target">技能目标</param>
        /// <param name="dest">目的地（本技能不使用）</param>
        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);

            Pawn caster = parent?.pawn;
            Pawn targetPawn = target.Pawn;

            if (caster == null || targetPawn == null
                || caster.Dead || caster.Destroyed
                || targetPawn.Dead || targetPawn.Destroyed)
            {
                return;
            }

            HediffComp_BJ_执念标记 markComp = HediffComp_BJ_执念标记.GetUnboundObsessionMark(targetPawn);
            if (markComp == null)
            {
                parent.ResetCooldown();
                // 说明 GiveHediff 没有成功创建 Hediff，或该 Hediff 已被别人抢先绑定
                LogUtil.Warning($"[QING_BJ] 施放后未找到可绑定的执念标记：caster={caster.LabelShort}, target={targetPawn.LabelShort}");
                return;
            }

            // 设置执念来源为施法者
            // 原版给状态和写入来源之间仍可能触发其他模组的回调。只撤销未绑定的新标记。
            Pawn existing = GameComponent_BJ_执念管理器.GetObsessionTarget(caster);
            if ((existing != null && !existing.Dead && !existing.Destroyed) ||
                targetPawn.health.hediffSet.hediffs.Exists(h =>
                    h != markComp.parent && h.TryGetComp<HediffComp_BJ_执念标记>() != null))
            {
                targetPawn.health.RemoveHediff(markComp.parent);
                parent.ResetCooldown();
                return;
            }
            markComp.SetObsessionSource(caster);
            Patch_Ability_FinishFx.Confirm(parent, target);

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
                    "QING_BJ.ObsessionApplied".Translate(caster.LabelShort, targetPawn.LabelShort).ToString(),
                    caster,
                    MessageTypeDefOf.PositiveEvent
                );
            }
        }
    }
}

using System;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// QING_ 技能效果扩展基类（继承 DefModExtension）
    /// 
    /// 仿照 VPE 的 VEF.Abilities.AbilityExtension 设计：
    /// - 每个技能可在 modExtensions 中挂任意多个 QING_AbilityExtension 子类（可堆叠）
    /// - 由 QING_Ability.Activate 在施法时按 XML 顺序逐个驱动
    /// - 子类只需实现 Apply，即可复用统一的目标解析与生命周期
    /// 
    /// 支持的钩子（全部虚方法，按需重写）：
    /// - Apply：施法时执行效果（必需核心钩子）
    /// - ValidateTarget：圈选目标时的合法性校验（可选，返回 false 则无法对该目标施法）
    /// - DrawEffectPreview：圈选/悬停时的预览绘制（可选，例如额外范围圈）
    /// </summary>
    public abstract class QING_AbilityExtension : DefModExtension
    {
        /// <summary>
        /// 施法时执行效果。
        /// 由 QING_Ability.Activate 在 base.Activate（原版 comps）之后，按 XML 顺序调用。
        /// </summary>
        /// <param name="ability">施法中的 QING_Ability 实例（可读取 def/pawn/目标解析）</param>
        /// <param name="target">圈选目标</param>
        /// <param name="dest">目标（多数技能与 target 相同）</param>
        public abstract void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest);

        /// <summary>
        /// 圈选目标时的合法性校验（可选重写）。
        /// 默认返回 true；子类可通过此钩子在施法前拦截非法目标（如：目标已死亡/已带同状态）。
        /// 注意：该钩子由 QING_Ability.Activate 在施法入口统一调用，校验失败将拒绝施法。
        /// </summary>
        /// <param name="ability">施法者能力实例</param>
        /// <param name="target">待校验目标</param>
        /// <param name="throwMessages">是否弹出拒绝消息（由原版圈选逻辑传入）</param>
        /// <returns>true 允许施法，false 拒绝</returns>
        public virtual bool ValidateTarget(QING_Ability ability, LocalTargetInfo target, bool throwMessages = false)
        {
            return true;
        }

        /// <summary>
        /// 施法者状态门禁（可选重写）：施法前检查"施法者自身"是否允许施法。
        /// 类似 VPE 的 IsEnabledForPawn：在技能可用性判定（CanCast）被调用，
        /// 用于拦截倒地、死亡、施法冲突、资源不足等施法者侧的非法状态。
        /// </summary>
        /// <param name="ability">施法者能力实例</param>
        /// <param name="reason">拒绝原因（显示给玩家），无原因可留空</param>
        /// <returns>true 允许施法，false 拒绝</returns>
        public virtual bool IsEnabledForPawn(QING_Ability ability, out string reason)
        {
            reason = string.Empty;
            return true;
        }

        /// <summary>
        /// 预览绘制（可选重写）。
        /// 在技能按钮悬停或目标圈选时被调用，可用于绘制额外的效果范围/连线等。
        /// 基础范围环已由 QING_Ability.OnGizmoUpdate 处理，此钩子用于补充。
        /// </summary>
        /// <param name="ability">施法者能力实例</param>
        /// <param name="target">当前悬停/圈选目标</param>
        public virtual void DrawEffectPreview(QING_Ability ability, LocalTargetInfo target)
        {
        }

        // ==================== 出手瞬间反馈（1.7 前摇四件套的补充） ====================
        // 背景：AbilityDef 原生的 warmupEffecter / warmupStartSound / warmupSound 只覆盖「前摇读条期间」，
        // 技能真正生效的那一刻（出手瞬间）在 1.7 引擎里没有任何原生反馈入口。
        // 这里提供三个可选字段：默认全为 null = 完全不产生任何行为（零副作用、零性能开销），
        // 由 XML 在任意 QING_AbilityExtension 子类节点上显式填写即开启，
        // 由 QING_Ability.Activate 在扩展效果执行完毕后统一驱动（每个技能只播一次）。

        /// <summary>出手瞬间播放的一次性音效。必须是 OneShot 型 SoundDef（Sustainer 型会被 PlayOneShot 拒绝）。</summary>
        public SoundDef castFeedbackSound;

        /// <summary>出手瞬间生成的一次性特效。播完即 Cleanup，不会残留在 effecterMaintainer 里。</summary>
        public EffecterDef castFeedbackEffecter;

        /// <summary>出手瞬间抛出的粒子（FleckDef）。可与 castFeedbackEffecter 同时使用，也可单独使用。</summary>
        public FleckDef castFeedbackFleck;

        /// <summary>castFeedbackFleck 的缩放倍数，1 = 原尺寸。</summary>
        public float castFeedbackScale = 1f;

        /// <summary>true = 反馈固定在施法者身上；false = 落在圈选目标所在格。</summary>
        public bool castFeedbackOnCaster = false;

        /// <summary>
        /// 是否配置了任意一项出手瞬间反馈。
        /// QING_Ability 用它判断哪个扩展负责播（只播第一个配置了的，避免多扩展重复叠加）。
        /// </summary>
        public bool HasCastFeedback =>
            castFeedbackSound != null || castFeedbackEffecter != null || castFeedbackFleck != null;

        /// <summary>
        /// 播放出手瞬间反馈。
        /// 由 QING_Ability.Activate 在全部扩展 Apply 完成后调用；单项失败只记日志，不影响其他项与其他扩展。
        /// </summary>
        /// <param name="ability">施法中的技能实例（用于取施法者与地图）</param>
        /// <param name="target">圈选目标（目标无效或 castFeedbackOnCaster=true 时退回施法者自身）</param>
        public void PlayCastFeedback(QING_Ability ability, LocalTargetInfo target)
        {
            if (!HasCastFeedback)
            {
                return;
            }
            if (ability == null)
            {
                return;
            }

            // 防御：施法者必须已生成在地图上，否则没有任何可播放的空间载体
            Pawn caster = ability.pawn;
            if (caster == null || !caster.Spawned)
            {
                return;
            }
            Map map = caster.Map;
            if (map == null)
            {
                return;
            }

            // 决定落点：目标无效（Self 模式常见）或显式要求施法者身上时，落在施法者脚下
            IntVec3 cell = (castFeedbackOnCaster || !target.IsValid) ? caster.Position : target.Cell;
            if (!cell.IsValid || !cell.InBounds(map))
            {
                cell = caster.Position;
            }

            // 音效：走 SoundStarter 扩展方法（1.7 仍存在），必须 OneShot 型 SoundDef
            if (castFeedbackSound != null)
            {
                string soundName = castFeedbackSound.defName;
                QING_AbilityExtensionSafety.SafeInvoke(
                    () => castFeedbackSound.PlayOneShot(new TargetInfo(cell, map)),
                    $"CastFeedback.Sound defName={soundName}");
            }

            // 特效：Spawn 后立即 Cleanup，保证只演一次不会挂在维护器里
            if (castFeedbackEffecter != null)
            {
                string effecterName = castFeedbackEffecter.defName;
                QING_AbilityExtensionSafety.SafeInvoke(
                    delegate
                    {
                        Effecter effecter = castFeedbackEffecter.Spawn(cell, map, castFeedbackScale);
                        if (effecter != null)
                        {
                            effecter.Cleanup();
                        }
                    },
                    $"CastFeedback.Effecter defName={effecterName}");
            }

            // 粒子：FleckMaker.Static 的 Vector3 重载（1.7 核实存在）
            if (castFeedbackFleck != null)
            {
                string fleckName = castFeedbackFleck.defName;
                Vector3 pos = cell.ToVector3Shifted();
                QING_AbilityExtensionSafety.SafeInvoke(
                    () => FleckMaker.Static(pos, map, castFeedbackFleck, castFeedbackScale),
                    $"CastFeedback.Fleck defName={fleckName}");
            }
        }
    }

    /// <summary>
    /// 通用防御性执行辅助：把"尝试执行某扩展动作"包装为安全调用。
    /// 确保单个扩展异常不会打断整个施法流程（与 QING_Ability.Activate 的 try-catch 互补）。
    /// </summary>
    internal static class QING_AbilityExtensionSafety
    {
        /// <summary>
        /// 安全执行一个委托，捕获并记录异常。
        /// </summary>
        /// <param name="action">要执行的动作</param>
        /// <param name="context">日志上下文（如 defName/扩展名）</param>
        public static void SafeInvoke(Action action, string context)
        {
            if (action == null)
            {
                return;
            }
            try
            {
                action();
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_AbilityExtension] 执行异常 [{context}]: {ex}");
            }
        }
    }
}

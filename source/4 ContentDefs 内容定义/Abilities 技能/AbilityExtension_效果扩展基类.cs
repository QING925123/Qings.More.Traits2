using System;
using RimWorld;
using Verse;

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

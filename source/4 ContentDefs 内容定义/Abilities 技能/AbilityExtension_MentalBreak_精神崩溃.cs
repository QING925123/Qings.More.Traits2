using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_ 技能精神崩溃扩展：施法后使目标进入指定的精神崩溃（MentalState）状态
    /// 
    /// 设计意图：
    /// 提供"数据驱动"的崩溃触发能力，替代在每个技能里手写 comp 逻辑。
    /// - 崩溃类型可配置（mentalStateDef），例如 Berserk（狂暴）、PanicFlee（恐慌逃跑）等
    /// - 只对"人类"生效（RaceProps.Humanlike），机械体/动物/虫族等不会受影响
    /// - 目标解析复用 QING_Ability 的目标模式（自身/圈选目标）
    /// 
    /// 用法：挂在 &lt;QING_Traits.QING_AbilityDef&gt; 的 modExtensions 中，可与其他扩展堆叠：
    /// <li Class="QING_Traits.QING_AbilityExtension_MentalBreak">
    ///     <mentalStateDef>Berserk</mentalStateDef>
    ///     <applyToCaster>true</applyToCaster>
    /// </li>
    /// </summary>
    public class QING_AbilityExtension_MentalBreak : QING_AbilityExtension
    {
        /// <summary>
        /// 要触发的崩溃类型（MentalStateDef，必填）。
        /// 例：Berserk（狂暴）、PanicFlee（恐慌逃跑）、FireStartingSpree（纵火狂欢）等原版/Mod 精神状态。
        /// </summary>
        public MentalStateDef mentalStateDef;

        /// <summary>
        /// 是否对施法者自身触发（true=对自身；false=对圈选目标）。
        /// Self 型技能（如战意激发）应设为 true。
        /// </summary>
        public bool applyToCaster = false;

        /// <summary>
        /// 崩溃原因（可选）。非空时会追加到系统自动弹出的崩溃信末尾。
        /// </summary>
        public string reason;

        /// <summary>
        /// 是否弹出消息提示（默认 false 静默触发；精神崩溃系统本身会弹信，此消息用于额外反馈）。
        /// </summary>
        public bool showMessage = false;

        /// <summary>
        /// 消息翻译 key（可选）。留空使用通用 key：QING_AbilityMentalBreak_Triggered。
        /// </summary>
        public string messageKey = "";

        /// <summary>
        /// 施法执行：按配置触发目标的精神崩溃。
        /// 由 QING_Ability.Activate 在 base.Activate（原版 comps）之后，按 XML 顺序调用。
        /// </summary>
        /// <param name="ability">施法中的 QING_Ability 实例</param>
        /// <param name="target">圈选目标</param>
        /// <param name="dest">目标（多数技能与 target 相同）</param>
        public override void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest)
        {
            // 防御性空值检查：施法者无效直接返回
            if (ability == null || ability.pawn == null)
            {
                return;
            }

            // 防御性检查：崩溃类型必须已配置
            if (mentalStateDef == null)
            {
                LogUtil.Warning("[QING_AbilityExtension_MentalBreak] mentalStateDef 为 null，请检查 XML 配置");
                return;
            }

            // 1. 解析目标：applyToCaster=true 时作用于施法者自身，否则作用于圈选目标
            Pawn targetPawn = applyToCaster ? ability.pawn : target.Pawn;
            if (targetPawn == null || targetPawn.Dead)
            {
                return;
            }

            // 2. 只对人类有效：机械体/动物/虫族/异形等一律不触发
            if (!targetPawn.RaceProps.Humanlike)
            {
                return;
            }

            // 3. 防御性检查：精神状态系统必须可用
            if (targetPawn.mindState == null || targetPawn.mindState.mentalStateHandler == null)
            {
                return;
            }

            // 4. 已在精神状态中则跳过（避免覆盖已有崩溃）
            if (targetPawn.InMentalState)
            {
                return;
            }

            // 5. 强制触发崩溃
            //    forced=true：绕过"精神崩溃被阻挡"（MentalBreaksBlocked）判定，保证技能必定生效；
            //    forceWake=true：若目标在睡眠则强制唤醒后进入崩溃。
            bool success = targetPawn.mindState.mentalStateHandler.TryStartMentalState(
                mentalStateDef,
                reason,
                forced: true,
                forceWake: true);

            // 6. 触发成功后的消息反馈（可选）
            if (success && showMessage)
            {
                ShowResultMessage(ability, targetPawn);
            }
        }

        /// <summary>
        /// 显示崩溃触发消息。
        /// 使用自定义 messageKey（若配置）或通用翻译 key，支持 {0}=施法者 {1}=技能名 {2}=崩溃类型。
        /// </summary>
        /// <param name="ability">施法者能力实例</param>
        /// <param name="targetPawn">触发崩溃的目标</param>
        private void ShowResultMessage(QING_Ability ability, Pawn targetPawn)
        {
            Pawn caster = ability.pawn;
            if (caster == null)
            {
                return;
            }

            string key = !messageKey.NullOrEmpty() ? messageKey : "QING_AbilityMentalBreak_Triggered";

            string text;
            try
            {
                // 通用 key 需要 {0}/{1}/{2} 三个参数：施法者 / 技能名 / 崩溃类型
                text = key.Translate(caster.LabelShort, ability.def.label, mentalStateDef.LabelCap);
            }
            catch (System.Exception ex)
            {
                // 自定义 key 参数数量不符时回退为无参数翻译，避免红字
                LogUtil.Warning($"[QING_AbilityExtension_MentalBreak] 消息翻译异常({key})，已回退: {ex.Message}");
                text = key.Translate();
            }

            if (caster.Spawned)
            {
                Messages.Message(text, caster, MessageTypeDefOf.NegativeEvent);
            }
            else
            {
                Messages.Message(text, MessageTypeDefOf.NegativeEvent);
            }
        }
    }
}

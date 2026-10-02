using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.EventSystem
{
    /// <summary>
    /// 事件特性三选一信（QING_EventTraitLetter）
    ///
    /// 【定位】
    /// "特性三选一"事件使用的自定义信件。它是一封标准信（StandardLetter 子类），
    /// 天然支持"可延迟"（留在信件列表稍后打开）与"可关闭"（取消弹窗后信保留）。
    ///
    /// 【流程】
    ///   玩家点开信 → override OpenLetter() 弹出自定义三选一弹窗 Dialog_EventTraitChoices
    ///   - 确认选择 → 通过通用奖励执行器发放特性 → 移除本信
    ///   - 取消      → 关闭弹窗，本信保留（候选不丢失，可稍后再选）
    ///
    /// 【存档】
    /// 保存 pawn 引用、候选特性列表、事件 key、允许取消标记；
    /// 若信被保留后存档再读档，仍可正常打开选择。
    /// </summary>
    public class QING_EventTraitLetter : StandardLetter
    {
        /// <summary>目标小人（获得特性的对象）</summary>
        public Pawn pawn;

        /// <summary>候选特性列表（三选一）</summary>
        public List<Trait> choices;

        /// <summary>事件 key（关联 QING_EventDef，用于记录触发状态）</summary>
        public string eventKey;

        /// <summary>弹窗是否允许取消（true=取消后信保留；false=必须选择）</summary>
        public bool allowCancel = true;

        /// <summary>
        /// 是否已处理（确认选择并发放特性后置 true）
        /// 用于历史信只读保护：已处理的信再次点开只显示介绍，禁止重复附加特性
        /// </summary>
        public bool processed;

        /// <summary>
        /// 创建一封三选一事件信（工厂方法）
        /// </summary>
        /// <param name="pawn">目标小人</param>
        /// <param name="choices">候选特性列表</param>
        /// <param name="eventKey">事件 key</param>
        /// <param name="allowCancel">弹窗是否允许取消</param>
        /// <param name="title">信件标题（已翻译文本）</param>
        /// <param name="text">信件正文（已翻译文本，语言美化文案）</param>
        /// <returns>创建的信；LetterDef 缺失时返回 null</returns>
        public static QING_EventTraitLetter Create(
            Pawn pawn, List<Trait> choices, string eventKey, bool allowCancel, string title, string text)
        {
            var letterDef = DefDatabase<LetterDef>.GetNamedSilentFail("QING_EventTraitLetter");
            if (letterDef == null)
            {
                LogUtil.Error("[QING_EventSystem] 未找到 LetterDef: QING_EventTraitLetter，无法发送事件信");
                return null;
            }

            var letter = (QING_EventTraitLetter)LetterMaker.MakeLetter(
                title, text, letterDef, new LookTargets(pawn));
            letter.pawn = pawn;
            letter.choices = choices;
            letter.eventKey = eventKey;
            letter.allowCancel = allowCancel;
            return letter;
        }

        /// <summary>
        /// 打开信件：弹出自定义三选一弹窗
        /// 防御：目标已失效或候选为空时，直接移除信件（安全降级，不弹窗）
        /// 已处理保护：确认选择过的信（processed=true）只读展示标题+正文，
        ///   不再弹出三选一——避免玩家在历史消息中反复点开重新附加特性
        /// </summary>
        public override void OpenLetter()
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead ||
                choices == null || choices.Count == 0)
            {
                Find.LetterStack.RemoveLetter(this);
                return;
            }

            // 已处理（确认选择过）的信：仅只读展示介绍（标题 + 正文），不可再次选择
            if (processed)
            {
                string readOnlyText = Text.Resolve();
                Find.WindowStack.Add(new Dialog_MessageBox(
                    readOnlyText, "Close".Translate(), null, Label));
                return;
            }

            Find.WindowStack.Add(new Dialog_EventTraitChoices(this));
        }

        /// <summary>
        /// 序列化：保存自定义数据以支持跨存档延迟打开
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Collections.Look(ref choices, "choices", LookMode.Deep);
            Scribe_Values.Look(ref eventKey, "eventKey");
            Scribe_Values.Look(ref allowCancel, "allowCancel", true);
            Scribe_Values.Look(ref processed, "processed", false);

            // 反序列化防御：参考 Trait.ExposeData 的跨引用修复
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && choices == null)
            {
                choices = [];
            }
        }
    }
}

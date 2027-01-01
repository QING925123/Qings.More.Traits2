using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性：激进思想 (B级)
    /// 
    /// 参考实现：HVT_RadicalThinker（MentalState_RadThinker）的简化版
    /// 
    /// 效果：
    /// 每10天（600,000 ticks），创建一个全新的随机意识形态并转换过去。
    /// 简化差异：
    ///   - 不分析memes兼容性（不扫描agreeable/disagreeable traits）
    ///   - 不保留旧ideo引用
    ///   - 不添加post-conversion buff
    ///   - 但保留完整的随机意识形态生成流程
    /// 
    /// 性能说明：
    /// - 用基类 IntervalElapsedFor 做每 Pawn 独立累计计时。不用 IsHashIntervalTick 的原因：
    ///   它只在 TicksGame 恰好整除间隔的那一帧为 true，而 TickRare 是每 Pawn 约 2520t
    ///   才轮到一次的稀疏采样，600000 与 2520 的公因数只有 120，会导致大量 Pawn 永不触发。
    /// - IdeoGenerator.MakeIdeo 仅在触发时调用（每10天一次），无累积开销
    /// - 所有空值路径均有防御性检查
    /// </summary>
    [TraitWorkerFor("QING_JJSX")]
    [TraitWorkerTick(TickGroup.TickRare)]
    public class TraitWorker_JiJinSiXiang : TraitWorkerBase
    {
        /// <summary>检查间隔：10天（600,000 ticks）</summary>
        internal const int CHECK_INTERVAL = 600000;

        public override void TickRare(Pawn pawn, Trait trait)
        {
            // 防御性检查：空值和状态
            if (pawn == null || pawn.Dead || pawn.Destroyed) return;
            if (pawn.ideo == null) return;
            if (!ModsConfig.IdeologyActive) return;

            // 每 Pawn 独立累计计时，满 10 天才换一次意识形态
            if (!IntervalElapsedFor(pawn, CHECK_INTERVAL)) return;

            // 经典模式（无meme体系）下跳过，无法生成随机文化
            if (pawn.Ideo.classicMode) return;

            // 生成全新的随机意识形态
            // 联机兼容：替换 RandomElement，确保两端抽到同一个文化基础
            Ideo newIdeo = IdeoGenerator.MakeIdeo(
                MPSafeRandom.SelectFromList(DefDatabase<IdeoFoundationDef>.AllDefs, pawn, "JJSX_IdeoFoundation")
            );
            if (newIdeo == null) return;

            // 继承旧文化的风格背景（保持文化连续性）
            newIdeo.culture = pawn.Ideo.culture;

            // 随机化所有内容
            newIdeo.foundation.RandomizePlace();
            newIdeo.memes.Clear();
            newIdeo.memes.AddRange(IdeoUtility.GenerateRandomMemes(
                new IdeoGenerationParms(Faction.OfPlayer.def, false)
            ));
            newIdeo.SortMemesInDisplayOrder();

            // 如果有神祇基础，生成神祇
            if (newIdeo.foundation is IdeoFoundation_Deity deityFoundation)
            {
                deityFoundation.GenerateDeities();
            }

            // 随机化符号、领袖头衔、图标、戒律、描述、风格
            newIdeo.foundation.GenerateTextSymbols();
            newIdeo.foundation.GenerateLeaderTitle();
            newIdeo.foundation.RandomizeIcon();
            newIdeo.foundation.RandomizePrecepts(true,
                new IdeoGenerationParms(Faction.OfPlayer.def, false));
            newIdeo.RegenerateDescription(true);
            newIdeo.foundation.RandomizeStyles();

            // 执行转换
            pawn.ideo.SetIdeo(newIdeo);

            // 注册到游戏管理器（防止重复注册）
            if (!Find.IdeoManager.IdeosListForReading.Contains(newIdeo))
            {
                Find.IdeoManager.Add(newIdeo);
            }

            // 弹出通知消息（使用翻译key，左上角标准消息）
            Messages.Message(
                "QING_JJSX.CreatedNewIdeo".Translate(pawn.Named("PAWN")).Resolve(),
                pawn,
                MessageTypeDefOf.NeutralEvent
            );
        }
    }
}

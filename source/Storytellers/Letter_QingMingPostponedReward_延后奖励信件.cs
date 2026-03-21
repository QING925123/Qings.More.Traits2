using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 延后奖励信件
    /// 点击后打开奖励选择窗口
    /// </summary>
    public class Letter_QingMingPostponedReward : ChoiceLetter
    {
        public override bool CanDismissWithRightClick
        {
            get
            {
                return false;
            }
        }

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                yield return new DiaOption("QING_Reward_Choose".Translate())
                {
                    resolveTree = true,
                    action = () =>
                    {
                        // 移除信件
                        Find.LetterStack.RemoveLetter(this);

                        // 打开延后奖励窗口（延迟执行，确保信件先关闭）
                        LongEventHandler.QueueLongEvent(() =>
                        {
                            var gameComponent = GameComponent_QingMing.Instance;
                            if (gameComponent != null)
                            {
                                gameComponent.OpenPostponedRewardWindow();
                            }
                        }, "OpeningRewardWindow", false, null);
                    }
                };
            }
        }
    }
}

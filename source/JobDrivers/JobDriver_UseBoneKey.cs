using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 骨头钥匙使用工作驱动
    /// 负责处理骨头钥匙的使用流程:拿起道具 -> 读条 -> 触发效果 -> 销毁道具
    /// </summary>
    public class JobDriver_UseBoneKey : JobDriver
    {
        /// <summary>
        /// 获取道具(骨头钥匙)
        /// </summary>
        private Thing Item => this.job.GetTarget(TargetIndex.A).Thing;

        /// <summary>
        /// 预约道具
        /// </summary>
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return this.pawn.Reserve(this.Item, this.job, 1, -1, null, errorOnFailed);
        }

        /// <summary>
        /// 创建工作流程
        /// </summary>
        protected override IEnumerable<Toil> MakeNewToils()
        {
            // 1. 拿起道具
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, false, false);

            // 2. 读条(1秒 = 60 ticks)
            Toil wait = Toils_General.Wait(60);
            wait.WithProgressBarToilDelay(TargetIndex.A);
            yield return wait;

            // 3. 执行效果
            Toil finalize = new Toil
            {
                initAction = () =>
                {
                    Pawn user = this.pawn;
                    Thing item = this.Item;

                    // 随机选择一个苦难事件
                    string randomIncidentDefName = BoneKeyUtility.SufferingIncidents[Rand.Range(0, BoneKeyUtility.SufferingIncidents.Count)];
                    IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail(randomIncidentDefName);

                    if (incidentDef != null && user.Map != null)
                    {
                        // 执行苦难事件
                        IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, user.Map);
                        incidentDef.Worker.TryExecute(parms);

                        // 获得300苦难点
                        var gameComponent = Storytellers.GameComponent_QingMing.Instance;
                        if (gameComponent != null)
                        {
                            gameComponent.AddSufferingPoints(
                                300,
                                "QING_BoneKey_SufferingPointsGained".Translate(),
                                user,
                                Storytellers.SufferingRecordType.RiskyGamble,
                                "QING_BoneKey_SufferingPointsReason".Translate()
                            );

                            // 发送消息
                            Messages.Message(
                                "QING_BoneKey_Used".Translate(user.LabelShort),
                                user,
                                MessageTypeDefOf.PositiveEvent
                            );
                        }
                    }

                    // 销毁道具
                    item.Destroy();
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
            yield return finalize;
        }
    }
}

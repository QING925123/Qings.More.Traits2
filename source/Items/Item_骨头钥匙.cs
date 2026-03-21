using RimWorld;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 骨头钥匙 - 苦难叙事者的特殊道具
    /// 使用后随机触发一个苦难事件，并获得300苦难点
    /// </summary>
    public static class BoneKeyUtility
    {
        /// <summary>
        /// 定义可用的苦难事件列表
        /// </summary>
        public static readonly List<string> SufferingIncidents = new List<string>
        {
            "QING_Incident_Punishment_CrowGaze",
            "QING_Incident_Punishment_HarvestBetrayal",
            "QING_Incident_Punishment_AnimalMadness",
            "QING_Incident_Punishment_BuildingSigh",
            "QING_Incident_Punishment_MemoryLoss",
            "QING_Incident_Punishment_TimeWound"
        };
    }

    public class CompBoneKey : CompUsable
    {
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("UseItem"), this.parent);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);
        }
    }

    public class CompTargetEffect_BoneKey : CompTargetEffect
    {
        public CompBoneKey CompBoneKey => this.parent.GetComp<CompBoneKey>();

        public override void DoEffectOn(Pawn user, Thing target)
        {
            Map map = user.Map;
            if (map == null)
                return;

            // 随机选择一个苦难事件
            string randomIncidentDefName = BoneKeyUtility.SufferingIncidents[Rand.Range(0, BoneKeyUtility.SufferingIncidents.Count)];
            IncidentDef incidentDef = DefDatabase<IncidentDef>.GetNamedSilentFail(randomIncidentDefName);

            if (incidentDef != null)
            {
                // 执行苦难事件
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
                incidentDef.Worker.TryExecute(parms);

                // 获得300苦难点
                var gameComponent = Storytellers.GameComponent_QingMing.Instance;
                if (gameComponent != null)
                {
                    gameComponent.AddSufferingPoints(
                        300,
                        "QING_BoneKey_SufferingPointsGained".Translate(),
                        user,
                        Storytellers.SufferingRecordType.Challenge,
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
            this.parent.Destroy();
        }
    }

    public class CompProperties_TargetEffect_BoneKey : CompProperties
    {
        public CompProperties_TargetEffect_BoneKey()
        {
            this.compClass = typeof(CompTargetEffect_BoneKey);
        }
    }
}

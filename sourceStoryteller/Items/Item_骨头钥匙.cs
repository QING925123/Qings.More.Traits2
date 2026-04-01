using RimWorld;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace QING_Storytellers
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
        /// <summary>
        /// 重写 TryStartUseJob 方法,使用正确的 JobDef
        /// </summary>
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_UseBoneKey"), this.parent);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);
        }
    }

    /// <summary>
    /// 骨头钥匙效果组件
    /// 负责创建使用骨头钥匙的工作
    /// </summary>
    public class CompTargetEffect_BoneKey : CompTargetEffect
    {
        /// <summary>
        /// 执行效果 - 创建使用骨头钥匙的工作
        /// </summary>
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (!user.IsColonistPlayerControlled)
            {
                return;
            }

            // 创建使用骨头钥匙的工作
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_UseBoneKey"), this.parent);
            job.count = 1;
            user.jobs.TryTakeOrderedJob(job, new JobTag?(JobTag.Misc), false);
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

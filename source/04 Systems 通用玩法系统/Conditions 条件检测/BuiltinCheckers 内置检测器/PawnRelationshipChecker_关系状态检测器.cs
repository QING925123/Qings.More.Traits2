using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 关系状态检测模式
    /// 定义关系检测的各种维度
    /// </summary>
    public enum RelationshipCheckMode
    {
        /// <summary>
        /// 与特定Pawn有特定关系（如配偶、亲属、朋友等）
        /// </summary>
        HasSpecificRelation,

        /// <summary>
        /// 关系亲密度超过阈值
        /// </summary>
        RelationshipAboveThreshold,

        /// <summary>
        /// 关系亲密度低于阈值（敌对关系）
        /// </summary>
        RelationshipBelowThreshold,

        /// <summary>
        /// 是否有配偶或恋人
        /// </summary>
        HasSpouseOrLover,

        /// <summary>
        /// 是否有血亲关系（父母、子女、兄弟姐妹）
        /// </summary>
        HasBloodRelative,

        /// <summary>
        /// 是否是某个组织的成员（如派系、殖民地）
        /// </summary>
        IsMemberOfFaction,

        /// <summary>
        /// 最近是否失去重要的人（死亡、离开等）
        /// </summary>
        RecentLossOfLovedOne,

        /// <summary>
        /// 是否被囚禁
        /// </summary>
        IsPrisoner
    }

    /// <summary>
    /// Pawn关系状态检测器
    /// 检测Pawn的社会关系和人际关系，包括亲情、爱情、友情、敌对关系等维度
    /// 参考 Geneva Checklist 的 CrimeChecker_Kin 和 CrimeChecker_Enemy 实现
    /// 可用于特性系统（如"孤独者" - 无社交需求但技能-10%）和苦难点系统（如失去配偶=重度抑郁风险）
    /// 支持复杂的关系网络分析和情感计算
    /// </summary>
    public class PawnRelationshipChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public RelationshipCheckMode Mode { get; set; } = RelationshipCheckMode.HasSpecificRelation;

        /// <summary>
        /// 目标关系Def列表（用于 HasSpecificRelation 模式）
        /// 检查是否存在这些类型的关系
        /// </summary>
        public List<PawnRelationDef> TargetRelations { get; set; }

        /// <summary>
        /// 目标关系Def名称列表（备用）
        /// </summary>
        public List<string> TargetRelationDefNames { get; set; }

        /// <summary>
        /// 亲密度阈值（用于 RelationshipAboveThreshold 和 RelationshipBelowThreshold 模式）
        /// 默认0.5表示中等亲密程度
        /// </summary>
        public float OpinionThreshold { get; set; } = 0.5f;

        /// <summary>
        /// 目标Pawn（用于与特定Pawn的关系检测）
        /// 如果为null，则检查所有相关Pawn
        /// </summary>
        public Pawn TargetPawn { get; set; }

        /// <summary>
        /// 目标派系（用于 IsMemberOfFaction 模式）
        /// </summary>
        public Faction TargetFaction { get; set; }

        /// <summary>
        /// 时间窗口ticks（用于 RecentLossOfLovedOne 模式）
        /// 在此时间内发生亲人丧失则触发
        /// 默认60000 ticks = 1游戏日
        /// </summary>
        public int LossTimeWindow { get; set; } = 60000;

        /// <summary>
        /// 最小关系数量（用于 HasSpouseOrLover 和 HasBloodRelative 等模式）
        /// 需要至少这么多关系才触发
        /// 默认1表示只要有1个即可
        /// </summary>
        public int MinimumRelationCount { get; set; } = 1;

        /// <summary>
        /// 是否只检测活着的Pawn（用于 HasBloodRelative 等）
        /// true = 只计算存活的关系
        /// false = 包括已死亡的关系
        /// </summary>
        public bool AliveOnly { get; set; } = true;

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnRelationship_" + Mode.ToString();

        public override CheckFrequency Frequency => CheckFrequency.Daily;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            // 非人类种族可能没有完整的社会关系系统
            if (!context.Pawn.RaceProps.Humanlike)
                return false;

            return Mode switch
            {
                RelationshipCheckMode.HasSpecificRelation => CheckSpecificRelation(context),
                RelationshipCheckMode.RelationshipAboveThreshold => CheckOpinionAbove(context),
                RelationshipCheckMode.RelationshipBelowThreshold => CheckOpinionBelow(context),
                RelationshipCheckMode.HasSpouseOrLover => CheckHasSpouseOrLover(context),
                RelationshipCheckMode.HasBloodRelative => CheckHasBloodRelative(context),
                RelationshipCheckMode.IsMemberOfFaction => CheckFactionMembership(context),
                RelationshipCheckMode.RecentLossOfLovedOne => CheckRecentLoss(context),
                RelationshipCheckMode.IsPrisoner => CheckIsPrisoner(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测Pawn是否有特定类型的关系
        /// </summary>
        private bool CheckSpecificRelation(ConditionCheckContext context)
        {
            var targetRelations = GetTargetRelations();
            
            if (targetRelations.Count == 0)
            {
                return false;
            }

            // 原先是 List<(string relation, string targetName)>，但其内容从未被读取（只用到 .Count），
            // 其中拼进去的中文（如「(亡)」）属于死数据；改为纯计数
            int foundRelationsCount = 0;

            foreach (PawnRelationDef relationDef in targetRelations)
            {
                // 获取所有与此Pawn相关的其他Pawn
                IEnumerable<Pawn> relatedPawns = GetRelatedPawns(context.Pawn, relationDef);

                foreach (Pawn other in relatedPawns)
                {
                    if (AliveOnly && !other.Dead)
                    {
                        foundRelationsCount++;
                    }
                    else if (!AliveOnly)
                    {
                        foundRelationsCount++;
                    }
                }
            }

            if (foundRelationsCount >= MinimumRelationCount)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测与特定Pawn或其他Pawn的亲密度是否超过阈值
        /// </summary>
        private bool CheckOpinionAbove(ConditionCheckContext context)
        {
            IEnumerable<Pawn> pawnsToCheck = TargetPawn != null 
                ? [TargetPawn] 
                : GetAllRelatedPawns(context.Pawn);

            var highOpinionPawns = new List<(string name, float opinion)>();

            foreach (Pawn other in pawnsToCheck)
            {
                float opinion = CalculateOpinion(context.Pawn, other);

                if (opinion >= OpinionThreshold)
                {
                    highOpinionPawns.Add((other.LabelShort, opinion));
                }
            }

            if (highOpinionPawns.Count > 0)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测与特定Pawn或其他Pawn的亲密度是否低于阈值（敌对关系）
        /// </summary>
        private bool CheckOpinionBelow(ConditionCheckContext context)
        {
            IEnumerable<Pawn> pawnsToCheck = TargetPawn != null 
                ? [TargetPawn] 
                : GetAllRelatedPawns(context.Pawn);

            var lowOpinionPawns = new List<(string name, float opinion)>();

            foreach (Pawn other in pawnsToCheck)
            {
                float opinion = CalculateOpinion(context.Pawn, other);

                if (opinion <= OpinionThreshold)
                {
                    lowOpinionPawns.Add((other.LabelShort, opinion));
                }
            }

            if (lowOpinionPawns.Count > 0)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测Pawn是否有配偶或恋人
        /// </summary>
        private bool CheckHasSpouseOrLover(ConditionCheckContext context)
        {
            // 原先是 List<string>，但内容从未被读取（只用到 .Count），
            // 其中拼进去的中文（如「(配偶)」「(恋人)」）属于死数据；改为纯计数
            int spouseAndLoverCount = 0;

            // 获取配偶
            Pawn spouse = context.Pawn.relations?.GetFirstDirectRelationPawn(PawnRelationDefOf.Spouse);
            if (spouse != null && (!AliveOnly || !spouse.Dead))
            {
                spouseAndLoverCount++;
            }

            // 获取恋人
            foreach (Pawn lover in context.Pawn.relations?.RelatedPawns ?? [])
            {
                if (context.Pawn.relations.DirectRelationExists(PawnRelationDefOf.Lover, lover))
                {
                    if (!AliveOnly || !lover.Dead)
                    {
                        spouseAndLoverCount++;
                    }
                }
            }

            if (spouseAndLoverCount >= MinimumRelationCount)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测Pawn是否有血亲关系（父母、子女、兄弟姐妹）
        /// </summary>
        private bool CheckHasBloodRelative(ConditionCheckContext context)
        {
            var bloodRelatives = new List<string>();

            // 常见的血亲关系定义
            PawnRelationDef[] bloodRelationDefs =
            [
                PawnRelationDefOf.Parent,
                PawnRelationDefOf.Child,
                PawnRelationDefOf.Sibling,
                PawnRelationDefOf.Grandparent,
                PawnRelationDefOf.Grandchild,
                PawnRelationDefOf.NephewOrNiece,
                PawnRelationDefOf.UncleOrAunt,
                PawnRelationDefOf.Cousin,
                PawnRelationDefOf.HalfSibling
            ];

            foreach (PawnRelationDef relationDef in bloodRelationDefs)
            {
                foreach (Pawn relative in GetRelatedPawns(context.Pawn, relationDef))
                {
                    if (AliveOnly && relative.Dead)
                        continue;

                    bloodRelatives.Add($"{relative.LabelShort}({relationDef.label})");
                }
            }

            if (bloodRelatives.Count >= MinimumRelationCount)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测Pawn是否是某个组织的成员
        /// </summary>
        private bool CheckFactionMembership(ConditionCheckContext context)
        {
            if (TargetFaction != null)
            {
                // 检查是否是特定派系的成员
                if (context.Pawn.Faction == TargetFaction)
                {
                    return true;
                }

                return false;
            }

            // 未指定派系时，检查是否有任何派系归属
            if (context.Pawn.Faction != null)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测Pawn最近是否失去了重要的人
        /// 通过检查负面思想来判断
        /// </summary>
        private bool CheckRecentLoss(ConditionCheckContext context)
        {
            if (context.Pawn.needs?.mood?.thoughts == null)
                return false;

            var thoughtCache = new List<Thought>();
            context.Pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughtCache);

            var lossThoughts = new List<(Thought thought, string description)>();

            foreach (Thought thought in thoughtCache)
            {
                if (thought == null)
                    continue;

                // 检查是否是丧亲相关的思想
                if (IsLossOfLovedOneThought(thought.def))
                {
                    lossThoughts.Add((thought, thought.def.label));
                }
            }

            if (lossThoughts.Count > 0)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// 检测Pawn是否被囚禁
        /// </summary>
        private bool CheckIsPrisoner(ConditionCheckContext context)
        {
            if (context.Pawn.IsPrisonerOfColony || context.Pawn.IsPrisoner)
            {
                // 原先此处有一个只赋值、从不读取的 prisonStatus 中文局部变量，已清理
                return true;
            }

            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取目标关系Def列表
        /// </summary>
        private List<PawnRelationDef> GetTargetRelations()
        {
            if (TargetRelations != null && TargetRelations.Count > 0)
                return TargetRelations;

            if (TargetRelationDefNames != null && TargetRelationDefNames.Count > 0)
            {
                var defs = new List<PawnRelationDef>();
                foreach (string defName in TargetRelationDefNames)
                {
                    PawnRelationDef def = DefDatabase<PawnRelationDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        defs.Add(def);
                }
                return defs;
            }

            return [];
        }

        /// <summary>
        /// 获取与指定Pawn有特定关系的所有Pawn
        /// </summary>
        private static IEnumerable<Pawn> GetRelatedPawns(Pawn pawn, PawnRelationDef relationDef)
        {
            if (pawn.relations == null)
                return [];

            return pawn.relations.RelatedPawns.Where(other =>
                pawn.relations.DirectRelationExists(relationDef, other));
        }

        /// <summary>
        /// 获取所有与该Pawn有直接关系的Pawn
        /// </summary>
        private static IEnumerable<Pawn> GetAllRelatedPawns(Pawn pawn)
        {
            if (pawn.relations == null)
                return [];

            return pawn.relations.RelatedPawns;
        }

        /// <summary>
        /// 计算两个Pawn之间的亲密度
        /// 综合考虑直接关系、思想记忆、社交互动等因素
        /// 返回 -100 到 +100 的值
        /// </summary>
        private static float CalculateOpinion(Pawn pawn1, Pawn pawn2)
        {
            if (pawn1 == null || pawn2 == null || pawn1 == pawn2)
                return 0f;

            // 方法1：使用原版的 opinion 系统
            try
            {
                float opinion = pawn1.relations.OpinionOf(pawn2);
                return opinion;
            }
            catch (System.Exception ex)
            {
                LogUtil.ErrorOnce(ex);
                // 如果原版方法不可用，使用替代方案
            }

            // 方法2：基于思想记忆估算
            float estimatedOpinion = 0f;

            // 检查正面思想
            if (pawn1.needs?.mood?.thoughts != null)
            {
                var thoughts = new List<Thought>();
                pawn1.needs.mood.thoughts.GetAllMoodThoughts(thoughts);

                foreach (Thought thought in thoughts)
                {
                    if (thought is Thought_MemorySocial socialThought && socialThought.otherPawn == pawn2)
                    {
                        estimatedOpinion += socialThought.MoodOffset();
                    }
                }
            }

            return estimatedOpinion;
        }

        /// <summary>
        /// 判断是否为丧亲相关思想
        /// </summary>
        private static bool IsLossOfLovedOneThought(ThoughtDef def)
        {
            if (def == null)
                return false;

            string defName = def.defName.ToLower();

            string[] lossKeywords =
            [
                "died",             // 死亡
                "killed",           // 被杀
                "lost",             // 失去
                "deathof",          // ...之死
                "buried",           // 埋葬
                "corpse",           // 尸体
                "murdered",         // 谋杀
                "kidnapped",        // 被绑架
                "gone",             // 离去
                "missing"           // 失踪
            ];

            return lossKeywords.Any(keyword => defName.Contains(keyword));
        }

        #endregion
    }
}

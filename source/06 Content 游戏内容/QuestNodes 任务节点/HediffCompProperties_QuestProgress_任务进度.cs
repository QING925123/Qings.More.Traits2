using RimWorld;
using Verse;
using System.Collections.Generic;

namespace QING_Traits
{
    /// <summary>
    /// 任务进度组件属性
    /// </summary>
    public class HediffCompProperties_QuestProgress : HediffCompProperties
    {
        public int questsPerRank = 5;
        public int historyLimit = 20;
        internal List<AdventurerStage> Ranks { get; } = [];
        internal bool Journal => Ranks.Count > 1;

        // 保持原版 stages 顺序，翻译路径不依赖加载时动态插入的阶段。
        public override void ResolveReferences(HediffDef parent)
        {
            base.ResolveReferences(parent);
            Ranks.Clear();
            if (parent.stages == null || parent.stages.Count < 2 ||
                parent.stages[0] is not AdventurerStage) return;
            var inherited = new List<AbilityDef>();
            foreach (var stage in parent.stages)
            {
                if (stage is not AdventurerStage rank) { Ranks.Clear(); return; }
                int i = Ranks.Count;
                rank.threshold = i == 0 ? 0 : rank.requiredQuests != 0
                    ? rank.requiredQuests : Ranks[i - 1].threshold + questsPerRank;
                rank.minSeverity = i / (float)(parent.stages.Count - 1);
                rank.unlocked.Clear();
                if (rank.abilities != null)
                    foreach (var skill in rank.abilities)
                        if (skill != null && !inherited.Contains(skill)) inherited.Add(skill);
                rank.unlocked.AddRange(inherited);
                if (rank.rankOnlyAbilities != null)
                    foreach (var skill in rank.rankOnlyAbilities)
                        if (skill != null && !rank.unlocked.Contains(skill)) rank.unlocked.Add(skill);
                Ranks.Add(rank);
            }
        }

        internal int RankFor(int count)
        {
            for (int i = Ranks.Count - 1; i > 0; i--)
                if (count >= Ranks[i].threshold) return i;
            return 0;
        }

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (var error in base.ConfigErrors(parentDef)) yield return error;
            if (!Journal)
            {
                if (parentDef.defName == "QING_Hediff_QuestProgress")
                    yield return "冒险手记需要无称号阶段和至少一个称号，均须使用 AdventurerStage";
                yield break;
            }
            if (questsPerRank <= 0 || historyLimit < 0) yield return "任务步长必须为正，履历容量不能为负";
            var ids = new HashSet<string>();
            for (int i = 0; i < Ranks.Count; i++)
            {
                var rank = Ranks[i];
                if (string.IsNullOrWhiteSpace(rank.rankId) || !ids.Add(rank.rankId))
                    yield return $"第 {i} 阶 rankId 缺失或重复";
                if (i > 0 && rank.threshold <= Ranks[i - 1].threshold)
                    yield return $"第 {i} 阶门槛必须递增";
            }
        }

        /// <summary>
        /// 兼容荣耀之路等旧式进度配置。总任务数量
        /// </summary>
        public int totalQuests = 9;

        /// <summary>
        /// 检查间隔（游戏刻）
        /// </summary>
        public int checkIntervalTicks = 5000;

        /// <summary>
        /// 是否显示等级提升消息
        /// </summary>
        public bool showMessage = true;

        /// <summary>
        /// 等级配置列表
        /// </summary>
        public List<QuestStageConfig> stages = [];

        public HediffCompProperties_QuestProgress()
        {
            compClass = typeof(HediffComp_QuestProgress);
        }
    }

    /// <summary>
    /// 任务进度等级配置
    /// </summary>
    public class QuestStageConfig
    {
        /// <summary>
        /// 该等级需要的最小任务数量
        /// 0 = 自动计算（根据totalQuests和stages.Count）
        /// </summary>
        public int minQuests = 0;

        /// <summary>
        /// 该等级的严重度
        /// </summary>
        public float severity = 0.33f;

        /// <summary>
        /// 等级描述（自然语言）
        /// </summary>
        public string description = "";

        /// <summary>
        /// 等级描述翻译键
        /// </summary>
        public string descriptionKey = "";

        /// <summary>
        /// 等级提升消息（自然语言）
        /// </summary>
        public string message = "";

        /// <summary>
        /// 等级提升消息翻译键
        /// </summary>
        public string messageKey = "";

        /// <summary>
        /// 消息类型
        /// </summary>
        public MessageTypeDef messageType = null;
    }
}

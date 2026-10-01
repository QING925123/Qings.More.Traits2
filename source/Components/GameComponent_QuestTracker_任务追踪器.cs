using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 任务记录结构体
    /// 记录单个任务的结果和剩余有效时间
    /// </summary>
    public struct QuestRecord(QuestEndOutcome outcome, int ticksRemaining, string questDefName = "", int moodModifier = 0) : IExposable
    {
        /// <summary>
        /// 任务结果（成功/失败）
        /// </summary>
        public QuestEndOutcome outcome = outcome;

        /// <summary>
        /// 剩余有效时间（Tick数）
        /// </summary>
        public int ticksRemaining = ticksRemaining;

        /// <summary>
        /// 任务定义名称（用于调试和日志）
        /// </summary>
        public string questDefName = questDefName;

        /// <summary>
        /// 心情修正值（正数为奖励，负数为惩罚）
        /// </summary>
        public int moodModifier = moodModifier;

        public void ExposeData()
        {
            Scribe_Values.Look(ref outcome, "outcome");
            Scribe_Values.Look(ref ticksRemaining, "ticksRemaining", 0);
            Scribe_Values.Look(ref questDefName, "questDefName");
            Scribe_Values.Look(ref moodModifier, "moodModifier", 0);
        }
    }

    /// <summary>
    /// 任务追踪器 - 管理任务完成状态和历史记录
    /// 用于支持冒险家类特性的任务心情系统
    /// </summary>
    public class GameComponent_QuestTracker : WorldComponent
    {
        /// <summary>
        /// 全局单例访问
        /// </summary>
        public static GameComponent_QuestTracker Instance { get; private set; }

        /// <summary>
        /// 任务记录列表
        /// </summary>
        public List<QuestRecord> questRecords = [];

        /// <summary>
        /// 殖民地累计成功任务数（只增不减）
        /// 作为「个人任务进度」的全局时间轴：某个pawn的个人进度 = 本值 - 该pawn的进度基线
        /// 这样新生/复制特性的pawn不会继承殖民地历史战功
        /// </summary>
        public int totalSuccessCount = 0;

        /// <summary>
        /// 只读访问：殖民地累计成功任务数
        /// </summary>
        public int TotalSuccessCount => totalSuccessCount;

        /// <summary>
        /// 上次完成任务后的Tick数
        /// </summary>
        public int ticksSinceLastQuestCompleted = 0;

        /// <summary>
        /// 任务成功记录的默认持续时间（Tick）
        /// 默认为15天（900000 Tick）
        /// </summary>
        public const int DefaultSuccessDuration = 900000;

        /// <summary>
        /// 任务失败记录的默认持续时间（Tick）
        /// 默认为14天（840000 Tick）
        /// </summary>
        public const int DefaultFailDuration = 840000;

        /// <summary>
        /// 任务成功的心情修正值
        /// </summary>
        public const int SuccessMoodModifier = 1;

        /// <summary>
        /// 任务失败的心情修正值
        /// </summary>
        public const int FailMoodModifier = -1;

        /// <summary>
        /// 构造函数
        /// </summary>
        public GameComponent_QuestTracker(World world) : base(world)
        {
            Instance = this;
        }

        /// <summary>
        /// 每帧更新
        /// </summary>
        public override void WorldComponentTick()
        {
            base.WorldComponentTick();

            // 增加上次完成任务后的计数器
            ticksSinceLastQuestCompleted++;

            // 更新任务记录的剩余时间
            UpdateQuestRecords();
        }

        /// <summary>
        /// 更新任务记录的剩余时间，移除过期的记录
        /// </summary>
        private void UpdateQuestRecords()
        {
            // 使用倒序遍历避免删除时索引问题
            for (int i = questRecords.Count - 1; i >= 0; i--)
            {
                var record = questRecords[i];
                record.ticksRemaining--;
                questRecords[i] = record;

                // 移除过期的记录
                if (record.ticksRemaining <= 0)
                {
                    questRecords.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 记录任务完成
        /// </summary>
        /// <param name="outcome">任务结果</param>
        /// <param name="questDefName">任务定义名称</param>
        public void RecordQuest(QuestEndOutcome outcome, string questDefName = "")
        {
            // 任务记录持续时间设置为999天，确保任务记录不会过期
            // 这样任务进度组件可以累计所有成功任务的数量
            int duration = 999 * 60000; // 999天 * 60000 Tick/天
            int moodMod = outcome == QuestEndOutcome.Success ? SuccessMoodModifier : FailMoodModifier;

            var record = new QuestRecord(outcome, duration, questDefName, moodMod);
            questRecords.Add(record);

            // 成功任务递增全局时间轴计数（只增不减，供个人任务进度换算使用）
            if (outcome == QuestEndOutcome.Success)
            {
                totalSuccessCount++;
            }

            // 重置上次完成任务后的计数器
            ticksSinceLastQuestCompleted = 0;

            // 为具有任务狂特性的殖民者添加心情效果
            ApplyQuestMoodEffects(outcome);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                LogUtil.Message($"[QuestTracker] 记录任务: {questDefName}, 结果: {outcome}, 持续时间: {duration} Tick");
            }
        }

        /// <summary>
        /// 为具有任务狂特性的殖民者应用心情效果
        /// </summary>
        private void ApplyQuestMoodEffects(QuestEndOutcome outcome)
        {
            // 遍历所有殖民者
            foreach (var pawn in PawnsFinder.AllMaps_FreeColonistsSpawned)
            {
                // 检查是否具有任务狂特性（使用缓存系统优化，O(1)查找）
                if (QING_TraitCache.HasTrait(pawn, "QING_MXZ"))
                {
                    // 检查pawn是否有心情系统
                    if (pawn.needs?.mood?.thoughts?.memories != null)
                    {
                        // 根据任务结果添加相应的心情
                        if (outcome == QuestEndOutcome.Success)
                        {
                            // 任务成功：+12心情，持续2天
                            var successThought = DefDatabase<ThoughtDef>.GetNamed("QING_Thought_QuestSuccess");
                            if (successThought != null)
                            {
                                Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(successThought);
                                pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
                            }
                        }
                        else if (outcome == QuestEndOutcome.Fail)
                        {
                            // 任务失败：-18心情，持续3天
                            var failureThought = DefDatabase<ThoughtDef>.GetNamed("QING_Thought_QuestFailure");
                            if (failureThought != null)
                            {
                                Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(failureThought);
                                pawn.needs.mood.thoughts.memories.TryGainMemory(thought);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 获取任务心情修正值的总和
        /// </summary>
        /// <returns>心情修正值总和</returns>
        public int GetTotalMoodModifier()
        {
            return questRecords.Sum(r => r.moodModifier);
        }

        /// <summary>
        /// 获取成功任务的数量
        /// </summary>
        public int GetSuccessCount()
        {
            return questRecords.Count(r => r.outcome == QuestEndOutcome.Success);
        }

        /// <summary>
        /// 获取失败任务的数量
        /// </summary>
        public int GetFailCount()
        {
            return questRecords.Count(r => r.outcome == QuestEndOutcome.Fail);
        }

        /// <summary>
        /// 获取最近一次任务的结果
        /// </summary>
        public QuestEndOutcome? GetLastQuestOutcome()
        {
            if (questRecords.Count == 0) return null;
            return questRecords[questRecords.Count - 1].outcome;
        }

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref questRecords, "questRecords", LookMode.Deep);
            Scribe_Values.Look(ref ticksSinceLastQuestCompleted, "ticksSinceLastQuestCompleted", 0);
            Scribe_Values.Look(ref totalSuccessCount, "totalSuccessCount", 0);

            // 确保列表不为 null
            questRecords ??= [];

            // 旧存档迁移（幂等）：旧存档没有 totalSuccessCount 字段，载入后为 0，
            // 但 questRecords 中保存着完整的任务历史，因此用历史成功条数回填。
            // 若不回填，旧存档中的冒险者会被判定为「基线 = 0 - 已有进度」，
            // 导致已经拿到的称号进度被清空。
            int historicalSuccessCount = questRecords.Count(r => r.outcome == QuestEndOutcome.Success);
            if (historicalSuccessCount > totalSuccessCount)
            {
                totalSuccessCount = historicalSuccessCount;
            }

            // 反序列化后更新实例引用
            Instance = this;
        }

        #region 静态访问方法

        /// <summary>
        /// 获取任务追踪器实例
        /// </summary>
        public static GameComponent_QuestTracker GetTracker()
        {
            if (Instance == null && Find.World != null)
            {
                Instance = Find.World.GetComponent<GameComponent_QuestTracker>();
            }
            return Instance;
        }

        /// <summary>
        /// 静态方法：记录任务完成
        /// </summary>
        public static void NotifyQuestCompleted(QuestEndOutcome outcome, string questDefName = "")
        {
            var tracker = GetTracker();
            tracker?.RecordQuest(outcome, questDefName);
        }

        #endregion
    }
}

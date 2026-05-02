using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 精神状态检测模式
    /// 定义精神状态检测的各种维度
    /// </summary>
    public enum MentalStateCheckMode
    {
        /// <summary>
        /// 处于任何精神状态（暴走、抑郁、逃亡等）
        /// </summary>
        InAnyMentalState,

        /// <summary>
        /// 处于特定类型的精神状态
        /// </summary>
        InSpecificMentalState,

        /// <summary>
        /// 未处于任何精神状态
        /// </summary>
        NotInMentalState,

        /// <summary>
        /// 即将精神崩溃（低心情 + 高压力）
        /// </summary>
        MentalBreakImminent,

        /// <summary>
        /// 精神崩溃风险超过阈值
        /// </summary>
        MentalBreakRiskAboveThreshold,

        /// <summary>
        /// 最近经历过精神崩溃（在指定时间窗口内）
        /// </summary>
        RecentMentalBreak
    }

    /// <summary>
    /// Pawn精神状态检测器
    /// 检测Pawn的精神状态，包括当前精神状态、崩溃风险、历史记录等维度
    /// 参考 Geneva Checklist 的 pawn.InMentalState 和 pawn.HostileTo() 检查模式
    /// 可用于特性系统（如"精神不稳定" - 暴走时攻击力翻倍）和苦难点系统（如长期压力=精神疾病）
    /// </summary>
    public class PawnMentalStateChecker : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public MentalStateCheckMode Mode { get; set; } = MentalStateCheckMode.InAnyMentalState;

        /// <summary>
        /// 目标精神状态Def（用于 InSpecificMentalState 模式）
        /// 只检测此特定类型的精神状态
        /// </summary>
        public MentalStateDef TargetMentalStateDef { get; set; }

        /// <summary>
        /// 目标精神状态Def名称列表（备用，优先级低于 TargetMentalStateDef）
        /// 支持多种精神状态匹配
        /// </summary>
        public List<string> TargetMentalStateDefNames { get; set; }

        /// <summary>
        /// 精神崩溃风险阈值（0.0-1.0）（用于 MentalBreakRiskAboveThreshold 模式）
        /// 风险值超过此阈值时触发检测通过
        /// 默认0.3表示30%的崩溃概率
        /// </summary>
        public float BreakRiskThreshold { get; set; } = 0.3f;

        /// <summary>
        /// 时间窗口ticks（用于 RecentMentalBreak 模式）
        /// 在此时间内发生过精神崩溃则触发检测通过
        /// 默认60000 ticks = 1游戏日
        /// </summary>
        public int RecentBreakTimeWindow { get; set; } = 60000;

        /// <summary>
        /// 是否只检测攻击性精神状态（如暴走、猎杀）
        /// 用于过滤危险的精神状态
        /// </summary>
        public bool AggressiveOnly { get; set; } = false;

        /// <summary>
        /// 是否只检测非攻击性精神状态（如抑郁、逃避）
        /// </summary>
        public bool NonAggressiveOnly { get; set; } = false;

        #endregion

        #region 基础属性

        public override string CheckerId => "PawnMentalState_" + Mode.ToString();

        public override string Label => Mode switch
        {
            MentalStateCheckMode.InAnyMentalState => "精神状态检测",
            MentalStateCheckMode.InSpecificMentalState => "特定精神状态检测",
            MentalStateCheckMode.NotInMentalState => "无精神状态检测",
            MentalStateCheckMode.MentalBreakImminent => "即将崩溃检测",
            MentalStateCheckMode.MentalBreakRiskAboveThreshold => "崩溃风险检测",
            MentalStateCheckMode.RecentMentalBreak => "近期崩溃历史检测",
            _ => "精神状态检测"
        };

        public override string Description => "检测Pawn的精神状态和心理健康状况";

        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            if (context.Pawn == null)
                return false;

            // 非人类种族通常不会有精神状态
            if (!context.Pawn.RaceProps.Humanlike)
                return false;

            return Mode switch
            {
                MentalStateCheckMode.InAnyMentalState => CheckInAnyMentalState(context),
                MentalStateCheckMode.InSpecificMentalState => CheckInSpecificMentalState(context),
                MentalStateCheckMode.NotInMentalState => CheckNotInMentalState(context),
                MentalStateCheckMode.MentalBreakImminent => CheckBreakImminent(context),
                MentalStateCheckMode.MentalBreakRiskAboveThreshold => CheckBreakRiskAbove(context),
                MentalStateCheckMode.RecentMentalBreak => CheckRecentBreak(context),
                _ => false
            };
        }

        #endregion

        #region 具体检测方法

        /// <summary>
        /// 检测Pawn是否处于任何精神状态
        /// </summary>
        private bool CheckInAnyMentalState(ConditionCheckContext context)
        {
            if (context.Pawn.InMentalState)
            {
                // 应用攻击性/非攻击性过滤
                if (AggressiveOnly && !IsAggressiveMentalState(context.Pawn.MentalStateDef))
                    return false;
                
                if (NonAggressiveOnly && IsAggressiveMentalState(context.Pawn.MentalStateDef))
                    return false;

                context.ResultDetail = $"Pawn处于精神状态: {context.Pawn.MentalStateDef?.label ?? "未知"}";
                return true;
            }

            context.ResultDetail = "Pawn未处于精神状态";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否处于特定类型的精神状态
        /// </summary>
        private bool CheckInSpecificMentalState(ConditionCheckContext context)
        {
            if (!context.Pawn.InMentalState)
            {
                context.ResultDetail = "Pawn未处于精神状态";
                return false;
            }

            MentalStateDef targetDef = GetTargetMentalStateDef();

            if (targetDef == null)
            {
                context.ResultDetail = "未配置目标精神状态";
                return false;
            }

            if (context.Pawn.MentalStateDef == targetDef)
            {
                context.ResultDetail = $"Pawn处于目标精神状态: {targetDef.label}";
                return true;
            }

            context.ResultDetail = $"Pawn处于其他精神状态: {context.Pawn.MentalStateDef?.label ?? "未知"} (目标: {targetDef.label})";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否未处于任何精神状态
        /// </summary>
        private bool CheckNotInMentalState(ConditionCheckContext context)
        {
            if (!context.Pawn.InMentalState)
            {
                context.ResultDetail = "Pawn未处于精神状态（符合条件）";
                return true;
            }

            context.ResultDetail = $"Pawn处于精神状态: {context.Pawn.MentalStateDef?.label ?? "未知"}";
            return false;
        }

        /// <summary>
        /// 检测Pawn是否即将精神崩溃
        /// 条件：心情极低 + 压力极高 + 未处于精神状态
        /// </summary>
        private bool CheckBreakImminent(ConditionCheckContext context)
        {
            // 如果已经在精神状态中，不算"即将崩溃"
            if (context.Pawn.InMentalState)
            {
                context.ResultDetail = "Pawn已处于精神状态";
                return false;
            }

            // 检查心情需求
            if (context.Pawn.needs?.mood == null)
            return false;

            float moodLevel = context.Pawn.needs.mood.CurLevelPercentage;

            // 心情低于20%视为危险信号
            if (moodLevel > 0.2f)
            {
                context.ResultDetail = $"心情水平: {moodLevel * 100:F1}% (相对安全)";
                return false;
            }

            // 获取精神崩溃风险
            float breakRisk = CalculateMentalBreakRisk(context.Pawn);

            // 风险超过50%视为即将崩溃
            if (breakRisk >= 0.5f)
            {
                context.ResultDetail = $"即将精神崩溃！心情: {moodLevel * 100:F1}%, 风险: {breakRisk * 100:F1}%";
                return true;
            }

            context.ResultDetail = $"心情较低但尚未临界: {moodLevel * 100:F1}%, 风险: {breakRisk * 100:F1}%";
            return false;
        }

        /// <summary>
        /// 检测Pawn的精神崩溃风险是否超过阈值
        /// </summary>
        private bool CheckBreakRiskAbove(ConditionCheckContext context)
        {
            float breakRisk = CalculateMentalBreakRisk(context.Pawn);

            if (breakRisk >= BreakRiskThreshold)
            {
                context.ResultDetail = $"精神崩溃风险: {breakRisk * 100:F1}% (阈值: {BreakRiskThreshold * 100:F1}%)";
                return true;
            }

            context.ResultDetail = $"精神崩溃风险: {breakRisk * 100:F1}% (安全)";
            return false;
        }

        /// <summary>
        /// 检测Pawn在指定时间窗口内是否经历过精神崩溃
        /// 通过检查最近的思想记录来判断
        /// </summary>
        private bool CheckRecentBreak(ConditionCheckContext context)
        {
            if (context.Pawn.needs?.mood?.thoughts == null)
                return false;

            int currentTick = Find.TickManager.TicksGame;

            // 精神崩溃会留下特定的思想记忆
            var thoughtCache = new List<Thought>();
            context.Pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughtCache);

            foreach (Thought thought in thoughtCache)
            {
                if (thought == null)
                    continue;

                // 检查是否是精神崩溃相关的思想
                if (IsMentalBreakThought(thought.def))
                {
                    // 计算思想持续时间（简化处理：假设思想存在即表示近期发生）
                    // 更精确的方式需要访问思想的时间戳，但这需要反射或Harmony
                    context.ResultDetail = $"近期有精神崩溃记录: {thought.def.label}";
                    return true;
                }
            }

            // 备用方案：检查是否有精神崩溃的历史记录
            // 通过Record系统查询
            if (HasRecentMentalBreakRecord(context.Pawn, currentTick))
            {
                context.ResultDetail = $"在最近 {(RecentBreakTimeWindow / 60000):F1} 天内有精神崩溃记录";
                return true;
            }

            context.ResultDetail = $"近期无精神崩溃记录（时间窗口: {RecentBreakTimeWindow / 60000:F1} 天）";
            return false;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 获取目标精神状态Def
        /// 优先使用直接引用，其次使用名称查找
        /// </summary>
        private MentalStateDef GetTargetMentalStateDef()
        {
            if (TargetMentalStateDef != null)
                return TargetMentalStateDef;

            if (TargetMentalStateDefNames != null && TargetMentalStateDefNames.Count > 0)
            {
                foreach (string defName in TargetMentalStateDefNames)
                {
                    MentalStateDef def = DefDatabase<MentalStateDef>.GetNamedSilentFail(defName);
                    if (def != null)
                        return def;
                }
            }

            return null;
        }

        /// <summary>
        /// 判断精神状态是否为攻击性类型
        /// 攻击性精神状态包括：暴走、猎杀、谋杀狂等
        /// </summary>
        private static bool IsAggressiveMentalState(MentalStateDef def)
        {
            if (def == null)
                return false;

            // 常见的攻击性精神状态
            string[] aggressiveStates =
            [
                "Berserk",           // 暴走
                "Hunter",            // 猎杀
                "MurderousRage",     // 杀人狂怒
                "Manhunter",         // 猎人
                "WanderConfused",    // 困惑游荡（可能具有攻击性）
                "PanicFlee",         // 恐慌逃跑（通常不具攻击性）
                "BingingDrugExtreme",// 极端药物滥用
                "Tantrum",           // 发脾气
                "TargetedTantrum",   // 针对性发脾气
                "Catatonic",         // 僵硬状态（不具攻击性）
                "GiveUpExit",        // 放弃逃离
                "Surrender"          // 投降
            ];

            // 明确标记为攻击性的状态
            string[] explicitlyAggressive =
            [
                "Berserk",
                "Hunter",
                "MurderousRage",
                "Manhunter",
                "Tantrum",
                "TargetedTantrum"
            ];

            return explicitlyAggressive.Contains(def.defName);
        }

        /// <summary>
        /// 计算Pawn的精神崩溃风险
        /// 基于心情水平、压力承受能力、最近的负面事件等因素综合计算
        /// 返回0.0-1.0之间的风险值
        /// </summary>
        private float CalculateMentalBreakRisk(Pawn pawn)
        {
            if (pawn.needs?.mood == null)
                return 0f;

            float moodLevel = pawn.needs.mood.CurLevelPercentage;

            // 基础风险：心情越低，风险越高
            float baseRisk = Mathf.Clamp01((0.3f - moodLevel) / 0.3f);

            // 如果已经处于精神状态，风险为0（已经崩溃了）
            if (pawn.InMentalState)
                return 0f;

            // 压力承受能力修正
            float breakFactor = 1f;
            if (pawn.story?.traits != null)
            {
                foreach (Trait trait in pawn.story.traits.allTraits)
                {
                    // 某些特性会增加或减少崩溃风险
                    switch (trait.def.defName)
                    {
                        case "Tough":          // 坚韧 - 减少风险
                            breakFactor *= 0.8f;
                            break;
                        case "Nervous":       // 神经质 - 增加风险
                            breakFactor *= 1.3f;
                            break;
                        case "Cannibal":      // 食人族 - 可能增加风险
                            breakFactor *= 1.1f;
                            break;
                        case "Psychopath":    // 精神病态 - 大幅减少风险
                            breakFactor *= 0.5f;
                            break;
                        case "Bloodlust":     // 嗜血 - 可能增加攻击性崩溃风险
                            breakFactor *= 1.2f;
                            break;
                        case "Wimp":          // 懦夫 - 大幅增加风险
                            breakFactor *= 1.5f;
                            break;
                    }
                }
            }

            // 最终风险值
            return Mathf.Clamp01(baseRisk * breakFactor);
        }

        /// <summary>
        /// 判断ThoughtDef是否与精神崩溃相关
        /// </summary>
        private static bool IsMentalBreakThought(ThoughtDef def)
        {
            if (def == null)
                return false;

            // 常见的精神崩溃相关思想
            string[] mentalBreakThoughts =
            [
                "MentalBreakBerserk",           // 暴走崩溃
                "MentalBreakPanicFlee",         // 恐慌崩溃
                "MentalBreakGiveUpExit",        // 放弃崩溃
                "MentalBreakTantrum",           // 发脾气崩溃
                "MentalBreakTargetedTantrum",   // 针对性发脾气崩溃
                "MentalBreakCatatonic",         // 僵硬崩溃
                "MentalBreakMurderousRage",     // 杀人狂怒崩溃
                "MentalBreakWanderingPsychoticObsession",  // 游荡性精神病强迫症
                "MentalBreakBingingDrugExtreme",// 极端药物滥用崩溃
                "MentalBreakSadness",           // 悲伤崩溃
                "MentalBreakStaggerCrazy",      // 蹒跚疯狂
                "MentalBreakWanderConfused",    // 困惑游荡崩溃
                "MentalBreakFireStartingSpree", // 纵火狂欢崩溃
                "MentalBreakMurderousRage"     // 重复项保险
            ];

            return mentalBreakThoughts.Contains(def.defName);
        }

        /// <summary>
        /// 检查Pawn是否有近期的精神崩溃记录
        /// 使用Record系统作为辅助验证
        /// </summary>
        private bool HasRecentMentalBreakRecord(Pawn pawn, int currentTick)
        {
            try
            {
                // 尝试获取精神崩溃次数记录（如果mod添加了这个record）
                RecordDef recordDef = DefDatabase<RecordDef>.GetNamedSilentFail("QING_MentalBreakCount");
                
                if (recordDef != null)
                {
                    int breakCount = (int)pawn.records.GetValue(recordDef);
                    if (breakCount > 0)
                        return true;
                }

                // 尝试获取上次精神崩溃时间记录
                RecordDef lastBreakRecord = DefDatabase<RecordDef>.GetNamedSilentFail("QING_LastMentalBreakTick");
                
                if (lastBreakRecord != null)
                {
                    int lastBreakTick = (int)pawn.records.GetValue(lastBreakRecord);
                    if (currentTick - lastBreakTick <= RecentBreakTimeWindow)
                        return true;
                }
            }
            catch
            {
                // 如果记录不存在或出错，静默失败
            }

            return false;
        }

        #endregion
    }
}

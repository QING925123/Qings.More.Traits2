using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器基类
    /// 提供通用的检测逻辑和过滤条件
    /// 所有条件检测器都应继承此类
    /// </summary>
    public abstract class ConditionCheckerBase : IConditionChecker
    {
        /// <summary>
        /// 检测器唯一标识符
        /// </summary>
        public abstract string CheckerId { get; }

        /// <summary>
        /// 检测器显示名称
        /// </summary>
        public virtual string Label => CheckerId;

        /// <summary>
        /// 检测器描述
        /// </summary>
        public virtual string Description => "";

        /// <summary>
        /// 检测频率
        /// </summary>
        public virtual CheckFrequency Frequency => CheckFrequency.Daily;

        /// <summary>
        /// 自定义检测间隔（仅当Frequency为Custom时有效）
        /// </summary>
        public virtual int CustomInterval => 60000;

        /// <summary>
        /// 是否启用此检测器
        /// </summary>
        public virtual bool IsEnabled { get; set; } = true;

        /// <summary>
        /// 冷却时间（ticks）
        /// 默认为1游戏日
        /// </summary>
        public virtual int CooldownTicks => 60000;

        #region 过滤条件

        /// <summary>
        /// 是否只检测殖民者
        /// </summary>
        public virtual bool OnlyColonists => false;

        /// <summary>
        /// 是否只检测囚犯
        /// </summary>
        public virtual bool OnlyPrisoners => false;

        /// <summary>
        /// 是否只检测敌人
        /// </summary>
        public virtual bool OnlyEnemies => false;

        /// <summary>
        /// 是否只检测人类
        /// </summary>
        public virtual bool OnlyHumanlike => true;

        /// <summary>
        /// 要求的派系类型（null表示不限制）
        /// </summary>
        public virtual FactionDef RequiredFactionDef => null;

        /// <summary>
        /// 要求的特性列表（Pawn必须拥有其中之一）
        /// </summary>
        public virtual List<TraitDef> RequiredTraits => null;

        /// <summary>
        /// 禁止的特性列表（Pawn不能拥有任何一个）
        /// </summary>
        public virtual List<TraitDef> ForbiddenTraits => null;

        /// <summary>
        /// 要求的种族列表（null表示不限制）
        /// </summary>
        public virtual List<ThingDef> RequiredRaces => null;

        /// <summary>
        /// 最小生物年龄
        /// </summary>
        public virtual int MinBiologicalAge => 0;

        /// <summary>
        /// 最大生物年龄
        /// </summary>
        public virtual int MaxBiologicalAge => int.MaxValue;

        #endregion

        #region 冷却时间管理

        /// <summary>
        /// 冷却记录：Pawn ID -> 最后触发时间
        /// </summary>
        protected static readonly Dictionary<string, Dictionary<int, int>> cooldownRecords = new();

        /// <summary>
        /// 检查是否在冷却中
        /// </summary>
        protected bool IsInCooldown(Pawn pawn)
        {
            if (pawn == null || CooldownTicks <= 0)
                return false;

            if (!cooldownRecords.TryGetValue(CheckerId, out var pawnRecords))
                return false;

            if (!pawnRecords.TryGetValue(pawn.thingIDNumber, out int lastTriggerTick))
                return false;

            int currentTick = Find.TickManager.TicksGame;
            return currentTick - lastTriggerTick < CooldownTicks;
        }

        /// <summary>
        /// 记录触发时间
        /// </summary>
        protected void RecordTrigger(Pawn pawn)
        {
            if (pawn == null)
                return;

            if (!cooldownRecords.TryGetValue(CheckerId, out var pawnRecords))
            {
                pawnRecords = new Dictionary<int, int>();
                cooldownRecords[CheckerId] = pawnRecords;
            }

            pawnRecords[pawn.thingIDNumber] = Find.TickManager.TicksGame;
        }

        /// <summary>
        /// 清理过期的冷却记录
        /// </summary>
        public static void CleanupCooldownRecords()
        {
            int currentTick = Find.TickManager.TicksGame;
            int maxCooldown = 3600000; // 最大冷却时间：1游戏年

            foreach (var checkerId in cooldownRecords.Keys.ToList())
            {
                var pawnRecords = cooldownRecords[checkerId];
                var expiredPawns = pawnRecords
                    .Where(kv => currentTick - kv.Value > maxCooldown)
                    .Select(kv => kv.Key)
                    .ToList();

                foreach (var pawnId in expiredPawns)
                {
                    pawnRecords.Remove(pawnId);
                }
            }
        }

        #endregion

        #region 过滤逻辑

        /// <summary>
        /// 检查Pawn是否符合过滤条件
        /// </summary>
        public virtual bool PassesFilter(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed)
                return false;

            // 检查是否是人类
            if (OnlyHumanlike && !pawn.RaceProps.Humanlike)
                return false;

            // 检查派系类型
            if (RequiredFactionDef != null && pawn.Faction?.def != RequiredFactionDef)
                return false;

            // 检查殖民者
            if (OnlyColonists && !pawn.IsColonist)
                return false;

            // 检查囚犯
            if (OnlyPrisoners && !pawn.IsPrisoner)
                return false;

            // 检查敌人
            if (OnlyEnemies && !pawn.HostileTo(Faction.OfPlayer))
                return false;

            // 检查年龄
            int age = pawn.ageTracker?.AgeBiologicalYears ?? 0;
            if (age < MinBiologicalAge || age > MaxBiologicalAge)
                return false;

            // 检查特性
            if (RequiredTraits != null && RequiredTraits.Count > 0)
            {
                if (pawn.story?.traits == null)
                    return false;

                bool hasRequiredTrait = RequiredTraits.Any(t => pawn.story.traits.HasTrait(t));
                if (!hasRequiredTrait)
                    return false;
            }

            // 检查禁止的特性
            if (ForbiddenTraits != null && ForbiddenTraits.Count > 0)
            {
                if (pawn.story?.traits != null)
                {
                    bool hasForbiddenTrait = ForbiddenTraits.Any(t => pawn.story.traits.HasTrait(t));
                    if (hasForbiddenTrait)
                        return false;
                }
            }

            // 检查种族
            if (RequiredRaces != null && RequiredRaces.Count > 0)
            {
                if (!RequiredRaces.Contains(pawn.def))
                    return false;
            }

            return true;
        }

        #endregion

        #region 核心检测逻辑

        /// <summary>
        /// 执行条件检测（核心方法）
        /// 包含冷却检查、过滤检查和实际检测
        /// </summary>
        public bool Check(ConditionCheckContext context)
        {
            if (!IsEnabled)
                return false;

            if (context?.Pawn == null)
                return false;

            // 检查冷却
            if (IsInCooldown(context.Pawn))
                return false;

            // 检查过滤条件
            if (!PassesFilter(context.Pawn))
                return false;

            // 执行实际检测
            bool result = DoCheck(context);
            context.IsConditionMet = result;

            return result;
        }

        /// <summary>
        /// 实际的条件检测逻辑（子类实现）
        /// </summary>
        protected abstract bool DoCheck(ConditionCheckContext context);

        /// <summary>
        /// 条件满足时的回调
        /// </summary>
        public virtual void OnConditionMet(ConditionCheckContext context)
        {
            // 记录触发时间
            RecordTrigger(context.Pawn);
        }

        /// <summary>
        /// 条件不满足时的回调（默认空实现）
        /// </summary>
        public virtual void OnConditionNotMet(ConditionCheckContext context)
        {
            // 默认不做任何事
        }

        /// <summary>
        /// 获取所有需要检测的Pawn
        /// </summary>
        public virtual IEnumerable<Pawn> GetTargetPawns()
        {
            if (Current.Game == null || Find.Maps == null)
                return Enumerable.Empty<Pawn>();

            IEnumerable<Pawn> pawns;

            // 根据过滤条件选择Pawn来源
            if (OnlyColonists)
            {
                pawns = PawnsFinder.AllMaps_FreeColonists;
            }
            else if (OnlyPrisoners)
            {
                pawns = PawnsFinder.AllMaps_PrisonersOfColony;
            }
            else
            {
                // 所有地图上的Pawn
                pawns = Find.Maps.SelectMany(m => m.mapPawns.AllPawns);
            }

            // 应用过滤条件
            return pawns.Where(PassesFilter);
        }

        #endregion

        #region 工具方法

        /// <summary>
        /// 获取Pawn所在的房间
        /// </summary>
        protected Room GetPawnRoom(Pawn pawn)
        {
            return pawn?.GetRoom();
        }

        /// <summary>
        /// 检查Pawn是否有指定的Hediff
        /// </summary>
        protected bool HasHediff(Pawn pawn, HediffDef hediffDef)
        {
            return pawn?.health?.hediffSet?.HasHediff(hediffDef) ?? false;
        }

        /// <summary>
        /// 检查Pawn是否有指定的Thought
        /// </summary>
        protected bool HasThought(Pawn pawn, ThoughtDef thoughtDef)
        {
            if (pawn?.needs?.mood?.thoughts == null)
                return false;

            var thoughts = new List<Thought>();
            pawn.needs.mood.thoughts.GetAllMoodThoughts(thoughts);
            return thoughts.Any(t => t.def == thoughtDef);
        }

        /// <summary>
        /// 获取Pawn的需求等级
        /// </summary>
        protected float GetNeedLevel(Pawn pawn, NeedDef needDef)
        {
            return pawn?.needs?.TryGetNeed(needDef)?.CurLevel ?? 0f;
        }

        /// <summary>
        /// 检查温度是否在舒适范围内
        /// </summary>
        protected bool IsComfortableTemperature(Pawn pawn, float temperature)
        {
            return pawn?.ComfortableTemperatureRange().Includes(temperature) ?? false;
        }

        /// <summary>
        /// 获取房间属性值
        /// </summary>
        protected float GetRoomStat(Room room, RoomStatDef statDef)
        {
            return room?.GetStat(statDef) ?? 0f;
        }

        #endregion
    }
}

using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using HarmonyLib;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 苦难点事件监听器
    /// 负责监听各类游戏事件并计算苦难点获取
    /// </summary>
    public class SufferingPointEventListener
    {
        public Dictionary<Pawn, int> lastInjuryTicks = new Dictionary<Pawn, int>();
        public Dictionary<Pawn, int> lastSickTicks = new Dictionary<Pawn, int>();
        public Dictionary<Pawn, int> lastAddictionTicks = new Dictionary<Pawn, int>();
        public int lastRaidTick = 0;
        public int lastMechClusterTick = 0;
        public int lastPrisonerEscapeTick = 0;
        public int lastAirstrikeTick = 0;

        public const int INJURY_COOLDOWN_TICKS = 600;
        public const int SICK_COOLDOWN_TICKS = 60000;
        public const int RAID_COOLDOWN_TICKS = 60000;
        public const int MECH_CLUSTER_COOLDOWN_TICKS = 60000;
        public const int PRISONER_ESCAPE_COOLDOWN_TICKS = 60000;
        public const int AIRSTRIKE_COOLDOWN_TICKS = 60000;

        public SufferingPointEventListener()
        {
        }

        public void Initialize()
        {
            // 只在使用青茗叙述者时注册补丁
            if (Current.Game?.storyteller?.def?.defName == "QING_Storyteller_QingMing")
            {
                RegisterHarmonyPatches();
            }
        }

        private void RegisterHarmonyPatches()
        {
            try
            {
                Harmony harmony = new Harmony("QING_Traits.SufferingPointListener");

                Log.Message("[QING_Traits] 苦难点事件监听器注册成功");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 苦难点事件监听器注册失败: {ex}");
            }
        }

        public void AddSufferingPoints(int amount, string reasonKey, Pawn relatedPawn = null, SufferingRecordType recordType = SufferingRecordType.Raid, string detailedReason = null)
        {
            try
            {
                if (GameComponent_QingMing.Instance == null)
                    return;

                // 只有在使用青茗叙事者时才添加苦难值
                if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                    return;

                string reason = reasonKey.Translate();
                if (detailedReason != null)
                {
                    reason += $" ({detailedReason})";
                }

                GameComponent_QingMing.Instance.AddSufferingPoints(amount, reason, relatedPawn, recordType, detailedReason);
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] AddSufferingPoints 异常: {ex}");
            }
        }

        public void OnRaidTriggered()
        {
            // 只在使用青茗叙述者时处理事件
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastRaidTick < RAID_COOLDOWN_TICKS)
                return;

            lastRaidTick = currentTick;
            AddSufferingPoints(30, "QING_Suffering_Raid", null, SufferingRecordType.Raid);
        }

        public void OnMechClusterTriggered()
        {
            // 只在使用青茗叙述者时处理事件
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastMechClusterTick < MECH_CLUSTER_COOLDOWN_TICKS)
                return;

            lastMechClusterTick = currentTick;
            AddSufferingPoints(50, "QING_Suffering_MechCluster", null, SufferingRecordType.MechCluster);
        }

        public void OnAirstrikeTriggered()
        {
            // 只在使用青茗叙述者时处理事件
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            int currentTick = Find.TickManager.TicksGame;
            if (currentTick - lastAirstrikeTick < AIRSTRIKE_COOLDOWN_TICKS)
                return;

            lastAirstrikeTick = currentTick;
            AddSufferingPoints(50, "QING_Suffering_Airstrike", null, SufferingRecordType.Airstrike);
        }

        public void OnThreatLevelIncreased(int oldLevel, int newLevel)
        {
            // 只在使用青茗叙述者时处理事件
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            int sufferingIncrease = (newLevel - oldLevel) * 100;
            AddSufferingPoints(sufferingIncrease, "QING_Suffering_ThreatLevelIncrease", null, SufferingRecordType.ThreatLevelIncrease, $"{oldLevel} -> {newLevel}");
        }

        public void OnRiskyGambleFailed()
        {
            // 只在使用青茗叙述者时处理事件
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            AddSufferingPoints(50, "QING_Suffering_RiskyGambleFailed", null, SufferingRecordType.RiskyGamble);
        }

        public void OnRewardRefused()
        {
            // 只在使用青茗叙述者时处理事件
            if (Current.Game?.storyteller?.def?.defName != "QING_Storyteller_QingMing")
                return;

            AddSufferingPoints(50, "QING_Suffering_RewardRefused", null, SufferingRecordType.RewardRefused);
        }

        public void ExposeData()
        {
            // 处理 lastInjuryTicks 字典
            List<Pawn> injuryKeys = new List<Pawn>();
            List<int> injuryValues = new List<int>();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                injuryKeys.AddRange(lastInjuryTicks.Keys);
                injuryValues.AddRange(lastInjuryTicks.Values);
            }
            Scribe_Collections.Look(ref injuryKeys, "lastInjuryTicks_Keys", LookMode.Reference);
            Scribe_Collections.Look(ref injuryValues, "lastInjuryTicks_Values", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                lastInjuryTicks.Clear();
                int count = System.Math.Min(injuryKeys.Count, injuryValues.Count);
                for (int i = 0; i < count; i++)
                {
                    Pawn pawn = injuryKeys[i];
                    if (pawn != null && !pawn.Destroyed)
                        lastInjuryTicks[pawn] = injuryValues[i];
                }
            }

            // 处理 lastSickTicks 字典
            List<Pawn> sickKeys = new List<Pawn>();
            List<int> sickValues = new List<int>();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                sickKeys.AddRange(lastSickTicks.Keys);
                sickValues.AddRange(lastSickTicks.Values);
            }
            Scribe_Collections.Look(ref sickKeys, "lastSickTicks_Keys", LookMode.Reference);
            Scribe_Collections.Look(ref sickValues, "lastSickTicks_Values", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                lastSickTicks.Clear();
                int count = System.Math.Min(sickKeys.Count, sickValues.Count);
                for (int i = 0; i < count; i++)
                {
                    Pawn pawn = sickKeys[i];
                    if (pawn != null && !pawn.Destroyed)
                        lastSickTicks[pawn] = sickValues[i];
                }
            }

            // 处理 lastAddictionTicks 字典
            List<Pawn> addictionKeys = new List<Pawn>();
            List<int> addictionValues = new List<int>();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                addictionKeys.AddRange(lastAddictionTicks.Keys);
                addictionValues.AddRange(lastAddictionTicks.Values);
            }
            Scribe_Collections.Look(ref addictionKeys, "lastAddictionTicks_Keys", LookMode.Reference);
            Scribe_Collections.Look(ref addictionValues, "lastAddictionTicks_Values", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                lastAddictionTicks.Clear();
                int count = System.Math.Min(addictionKeys.Count, addictionValues.Count);
                for (int i = 0; i < count; i++)
                {
                    Pawn pawn = addictionKeys[i];
                    if (pawn != null && !pawn.Destroyed)
                        lastAddictionTicks[pawn] = addictionValues[i];
                }
            }

            // 处理其他字段
            Scribe_Values.Look(ref lastRaidTick, "lastRaidTick", 0);
            Scribe_Values.Look(ref lastMechClusterTick, "lastMechClusterTick", 0);
            Scribe_Values.Look(ref lastPrisonerEscapeTick, "lastPrisonerEscapeTick", 0);
            Scribe_Values.Look(ref lastAirstrikeTick, "lastAirstrikeTick", 0);
        }
    }
}

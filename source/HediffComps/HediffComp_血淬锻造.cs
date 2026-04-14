using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    // 血淬锻造健康状态组件
    // 架构说明：击杀监控通过补丁管理中心的统一 Pawn.Kill Postfix 触发
    // 本类提供 TryProcessKill() 公共静态方法供补丁中心调用
    // 缓存系统（bloodforgePawnIds）用于快速预检，避免每次击杀都遍历健康状态
    public class HediffComp_Bloodforge : HediffComp
    {
        private int killCount = 0;
        private const int KillsPerLevel = 75;
        private const QualityCategory MaxQuality = QualityCategory.Legendary;
        private HashSet<int> processedPawnIds = []; // 跟踪已处理的Pawn ID

        public HediffCompProperties_Bloodforge Props =>
            (HediffCompProperties_Bloodforge)props;

        // 在标题中显示当前进度 (如"血淬锻造 - 45/75")
        public override string CompLabelInBracketsExtra =>
            $"{killCount}/{KillsPerLevel}";

        #region 组件生命周期 - 注册/注销缓存

        public override void CompPostMake()
        {
            base.CompPostMake();
            RegisterBloodforgePawn(parent.pawn);
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            RegisterBloodforgePawn(parent.pawn);
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            UnregisterBloodforgePawn(parent.pawn);
        }

        #endregion

        #region 击杀处理

        public void Notify_Killed(Pawn victim)
        {
            if (victim == null) return;

            int victimId = victim.thingIDNumber;
            if (processedPawnIds.Contains(victimId))
                return;

            if (!IsValidKillTarget(victim)) return;

            processedPawnIds.Add(victimId);

            if (processedPawnIds.Count > 1000)
                processedPawnIds.Clear();

            ProcessKillCount();
        }

        private bool IsValidKillTarget(Pawn victim)
        {
            if (victim == null) return false;

            if (victim.RaceProps.Animal && !victim.RaceProps.IsMechanoid)
                return false;

            return true;
        }

        private void ProcessKillCount()
        {
            killCount++;
            parent.Severity = (float)killCount / KillsPerLevel;

            string progressMsg = "QING_Bloodforge_Progress".Translate(killCount, KillsPerLevel);
            Messages.Message(progressMsg, parent.pawn, MessageTypeDefOf.NeutralEvent);

            if (killCount >= KillsPerLevel)
            {
                TryUpgradeWeapon();
                killCount = 0;
                parent.Severity = 0f;
                processedPawnIds.Clear();
            }
        }

        private void TryUpgradeWeapon()
        {
            Pawn pawn = parent.pawn;
            if (pawn?.equipment?.Primary == null)
            {
                Messages.Message("QING_Bloodforge_NoWeapon".Translate(pawn?.LabelShort ?? "QING_Placeholder_PawnNameDef".Translate()),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            ThingWithComps weapon = pawn.equipment.Primary;
            CompQuality qualityComp = weapon.TryGetComp<CompQuality>();
            if (qualityComp == null)
            {
                Messages.Message("QING_Bloodforge_CannotImprove".Translate(weapon.LabelCap),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            if (qualityComp.Quality >= MaxQuality)
            {
                Messages.Message("QING_Bloodforge_MaxQuality".Translate(weapon.LabelCap, qualityComp.Quality.GetLabel()),
                    MessageTypeDefOf.NeutralEvent);
                return;
            }

            QualityCategory newQuality = qualityComp.Quality + 1;
            qualityComp.SetQuality(newQuality, ArtGenerationContext.Colony);

            Messages.Message("QING_Bloodforge_Success".Translate(pawn.LabelShort, weapon.LabelCap, newQuality.GetLabel()),
                MessageTypeDefOf.PositiveEvent);
        }

        #endregion

        #region 存档支持

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref killCount, "bloodforgeKillCount", 0);
            Scribe_Collections.Look(ref processedPawnIds, "bloodforgeProcessedPawns", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                parent.Severity = (float)killCount / KillsPerLevel;
                processedPawnIds ??= [];
                RegisterBloodforgePawn(parent.pawn);
            }
        }

        #endregion

        #region 静态缓存系统 - 供补丁管理中心调用

        private static readonly HashSet<int> bloodforgePawnIds = [];

        public static void RegisterBloodforgePawn(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed) return;

            lock (bloodforgePawnIds)
            {
                int id = pawn.thingIDNumber;
                if (!bloodforgePawnIds.Contains(id))
                    bloodforgePawnIds.Add(id);
            }
        }

        public static void UnregisterBloodforgePawn(Pawn pawn)
        {
            if (pawn == null) return;

            lock (bloodforgePawnIds)
            {
                bloodforgePawnIds.Remove(pawn.thingIDNumber);
            }
        }

        public static void ClearCache()
        {
            lock (bloodforgePawnIds)
            {
                bloodforgePawnIds.Clear();
            }
        }

        /// <summary>
        /// 尝试处理血淬锻造击杀 - 由补丁管理中心的 Pawn.Kill Postfix 统一调用
        /// 使用"缓存优先 + 回退验证"双模式，兼顾性能与可靠性
        /// </summary>
        public static void TryProcessKill(Pawn killer, Pawn victim)
        {
            if (killer == null || victim == null) return;
            if (killer.Dead || killer.Destroyed || killer.health == null) return;

            if (victim.RaceProps != null && victim.RaceProps.Animal && !victim.RaceProps.IsMechanoid)
                return;

            bool inCache = false;
            lock (bloodforgePawnIds)
            {
                inCache = bloodforgePawnIds.Contains(killer.thingIDNumber);
            }

            if (inCache)
                ProcessKillFastPath(killer, victim);
            else
                ProcessKillWithValidation(killer, victim);
        }

        private static void ProcessKillFastPath(Pawn killer, Pawn victim)
        {
            if (killer.health.hediffSet == null)
            {
                UnregisterBloodforgePawn(killer);
                return;
            }

            try
            {
                if (killer.health.hediffSet.GetFirstHediffOfDef(QING_TraitsDefOf.Bloodforge) is not HediffWithComps hediff)
                {
                    UnregisterBloodforgePawn(killer);
                    return;
                }

                var comp = hediff.TryGetComp<HediffComp_Bloodforge>();
                comp?.Notify_Killed(victim);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[血淬锻造] 快速路径异常: {ex.Message}");
            }
        }

        private static void ProcessKillWithValidation(Pawn killer, Pawn victim)
        {
            if (killer.health.hediffSet == null) return;

            try
            {
                if (killer.health.hediffSet.GetFirstHediffOfDef(QING_TraitsDefOf.Bloodforge) is not HediffWithComps hediff) return;

                RegisterBloodforgePawn(killer);

                var comp = hediff.TryGetComp<HediffComp_Bloodforge>();
                comp?.Notify_Killed(victim);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[血淬锻造] 完整验证路径异常: {ex.Message}");
            }
        }

        #endregion
    }
}

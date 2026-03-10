using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    // 血淬锻造健康状态组件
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

        // 击杀敌人时调用 - 现在接收Pawn参数
        public void Notify_Killed(Pawn victim)
        {
            if (victim == null) return;

            // 防止重复计数：检查是否已经处理过这个Pawn
            int victimId = victim.thingIDNumber;
            if (processedPawnIds.Contains(victimId))
            {
                LogUtil.Warning($"血淬锻造: 重复检测到Pawn {victim.LabelShort} 的击杀，已跳过");
                return;
            }

            // 验证击杀目标是否符合条件
            if (!IsValidKillTarget(victim)) return;

            // 记录已处理的Pawn
            processedPawnIds.Add(victimId);

            // 定期清理，防止内存泄漏
            if (processedPawnIds.Count > 1000)
            {
                processedPawnIds.Clear();
            }

            ProcessKillCount();
        }

        // 验证击杀目标是否符合条件
        private bool IsValidKillTarget(Pawn victim)
        {
            if (victim == null) return false;

            // 排除普通动物（允许机械族）
            if (victim.RaceProps.Animal && !victim.RaceProps.IsMechanoid)
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"血淬锻造: 跳过动物目标 {victim.LabelShort}");
                return false;
            }

            // 可以在这里添加更多过滤条件
            // 比如只允许人类敌人，或者只允许机械族等

            if (Qing_Mod.Settings.ShowDebugLog)
                LogUtil.Message($"血淬锻造: 接受目标 {victim.LabelShort} (种族:{victim.RaceProps.FleshType})");

            return true;
        }

        // 处理击杀计数逻辑
        private void ProcessKillCount()
        {
            killCount++;

            // 更新进度显示
            parent.Severity = (float)killCount / KillsPerLevel;

            // 显示击杀信息提示
            string progressMsg = "QING_Bloodforge_Progress".Translate(killCount, KillsPerLevel);
            Messages.Message(progressMsg, parent.pawn, MessageTypeDefOf.NeutralEvent);

            if (Qing_Mod.Settings.ShowDebugLog)
                LogUtil.Message($"血淬锻造: {parent.pawn.LabelShort} 击杀计数 {killCount}/{KillsPerLevel}");

            // 检查是否达到升级条件
            if (killCount >= KillsPerLevel)
            {
                TryUpgradeWeapon();
                killCount = 0; // 重置计数
                parent.Severity = 0f; // 重置进度条
                processedPawnIds.Clear(); // 清理已处理记录
            }
        }

        // 尝试升级武器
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

            // 检查当前品质
            if (qualityComp.Quality >= MaxQuality)
            {
                Messages.Message("QING_Bloodforge_MaxQuality".Translate(weapon.LabelCap, qualityComp.Quality.GetLabel()),
                    MessageTypeDefOf.NeutralEvent);
                return;
            }

            // 提升品质
            QualityCategory newQuality = qualityComp.Quality + 1;
            qualityComp.SetQuality(newQuality, ArtGenerationContext.Colony);

            Messages.Message("QING_Bloodforge_Success".Translate(pawn.LabelShort, weapon.LabelCap, newQuality.GetLabel()),
                MessageTypeDefOf.PositiveEvent);

            if (Qing_Mod.Settings.ShowDebugLog)
                LogUtil.Message($"血淬锻造: {pawn.LabelShort} 武器升级到 {newQuality}");
        }

        // 存档支持
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref killCount, "bloodforgeKillCount", 0);

            // 保存/加载已处理的Pawn ID列表
            Scribe_Collections.Look(ref processedPawnIds, "bloodforgeProcessedPawns", LookMode.Value);

            // 读档后更新显示
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                parent.Severity = (float)killCount / KillsPerLevel;
                processedPawnIds ??= [];
            }
        }
    }

    // 击杀事件监控(Harmony补丁) - 修复版
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Pawn_Kill_Patch
    {
        // 使用后缀(Postfix)，确保Pawn已经被杀死后再处理
        private static void Postfix(Pawn __instance, DamageInfo? dinfo)
        {
            try
            {
                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[血淬锻造监听] Pawn.Kill() 被调用 - 目标: {__instance?.LabelShort ?? "null"}");

                // 获取击杀者
                if (dinfo?.Instigator is not Pawn killer)
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                        LogUtil.Message($"[血淬锻造监听] 没有击杀者或击杀者不是Pawn");
                    return;
                }

                // 排除动物击杀，但允许机械族
                if (__instance.RaceProps.Animal && !__instance.RaceProps.IsMechanoid)
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                        LogUtil.Message($"[血淬锻造监听] 跳过动物目标: {__instance.LabelShort}");
                    return;
                }

                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[血淬锻造监听] 检查击杀者 {killer.LabelShort} 是否有血淬锻造");

                // 检查是否有血淬锻造特性
                if (killer.health?.hediffSet.GetFirstHediffOfDef(QING_TraitsDefOf.Bloodforge) is not HediffWithComps hediff)
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                        LogUtil.Message($"[血淬锻造监听] {killer.LabelShort} 没有血淬锻造状态");
                    return;
                }

                var comp = hediff.TryGetComp<HediffComp_Bloodforge>();
                if (comp == null)
                {
                    if (Qing_Mod.Settings.ShowDebugLog)
                        LogUtil.Message($"[血淬锻造监听] 血淬锻造状态没有组件");
                    return;
                }

                if (Qing_Mod.Settings.ShowDebugLog)
                    LogUtil.Message($"[血淬锻造监听] 通知血淬锻造组件 - 击杀者: {killer.LabelShort}, 目标: {__instance.LabelShort}");

                // 传递victim参数给组件
                comp.Notify_Killed(__instance);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"血淬锻造击杀追踪错误: {ex}");
            }
        }
    }
}
using System;
using System.Collections.Generic;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>
    /// SR 特性「震地者」的落地地震波。
    ///
    /// 距离加成完全由 TraitDef 的 statFactors 驱动既有链路：
    /// · 装备跳跃读原版 JumpRange 上的 StatPart；
    /// · 基因/技能跳跃由 Patch_跳跃射程_基因技能 的 Postfix 读取同一对属性。
    ///
    /// 本文件只负责「实际完成一次跳跃并落地」后的唯一一次爆发：
    /// 对落点周围 3 格内除跳跃者外的所有 Pawn 造成其当前生命值 5% 的无视护甲钝击伤害
    /// （按原版健康百分比折算：满血 100%、满血伤害 5 点；不用 1.7 部位耐久相加的绝对点数），
    /// 并在目标没有倒地时追加 120 tick 眩晕；同时播放一次纯 XML 组合的地震波特效。
    /// 眩晕沿用原版 StunHandler（已有更长眩晕不会被缩短，倒地目标仍按原版规则立即清眩晕）。
    /// </summary>
    internal static class ZhenDiZheUtility
    {
        private const string EffecterDefName = "QING_Effecter_ZhenDiZheQuake";

        internal const float QuakeRadius = 3f;
        private const float QuakeRadiusSquared = QuakeRadius * QuakeRadius;
        internal const float DamageFraction = 0.05f;
        internal const int StunTicks = 120;
        private const int EffecterLifetimeTicks = 90;

        // WarningOnce 的去重 key：本 Mod 内任意常量均可，只需不要与其它 Once 冲突。
        private const int EffecterMissingWarningKey = 0x5A17;

        /// <summary>
        /// 落点触发入口。所有外部依赖都做存在性检查，任何环节出错都只写日志，不打断原版落地流程。
        /// </summary>
        internal static void Trigger(Pawn jumper)
        {
            if (jumper == null || jumper.Dead || jumper.Destroyed || !jumper.Spawned) return;
            if (jumper.story?.traits == null) return;

            TraitDef traitDef = QING_TraitsDefOf.QING_ZDZ;
            if (traitDef == null || !jumper.story.traits.HasTrait(traitDef)) return;

            Map map = jumper.Map;
            if (map == null) return;
            IntVec3 center = jumper.Position;

            // 先播特效：即使后续伤害结算出现异常，落地瞬间的震波也必须看得见。
            try
            {
                PlayQuakeVisual(map, center);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"震地者落地特效播放失败: {ex}");
            }

            try
            {
                AffectCreatures(jumper, map, center);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"震地者地震波结算失败: {ex}");
            }
        }

        private static void PlayQuakeVisual(Map map, IntVec3 center)
        {
            EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamedSilentFail(EffecterDefName);
            if (effecterDef == null)
            {
                LogUtil.WarningOnce($"震地者特效定义缺失: {EffecterDefName}", EffecterMissingWarningKey);
                return;
            }

            Effecter effecter = effecterDef.Spawn();
            TargetInfo target = new TargetInfo(center, map);
            effecter.Trigger(target, target);
            map.effecterMaintainer.AddEffecterToMaintain(effecter, center, EffecterLifetimeTicks);
        }

        private static void AffectCreatures(Pawn jumper, Map map, IntVec3 center)
        {
            // 先快照目标：TakeDamage 可能击杀或使目标倒地，甚至触发额外生成/清理逻辑，不能边遍历原集合边结算。
            List<Pawn> targets = new List<Pawn>();
            foreach (Pawn candidate in map.mapPawns.AllPawnsSpawned)
            {
                if (candidate == null || ReferenceEquals(candidate, jumper)) continue;
                if (candidate.Dead || candidate.Destroyed || !candidate.Spawned) continue;
                if ((candidate.Position - center).LengthHorizontalSquared > QuakeRadiusSquared) continue;
                targets.Add(candidate);
            }

            for (int i = 0; i < targets.Count; i++)
            {
                Pawn target = targets[i];
                // 前一个目标的死亡可能连带清理了后面的某个目标，结算前逐项复核。
                if (target == null || target.Dead || target.Destroyed || !target.Spawned || target.Map != map) continue;

                try
                {
                    AffectTarget(jumper, target);
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"震地者地震波结算目标[{target.LabelShort}]时出错: {ex}");
                }
            }
        }

        private static void AffectTarget(Pawn instigator, Pawn target)
        {
            // 按目标此刻的原版健康百分比独立计算，逐个结算。
            // 不用 1.7 的内部部位耐久点数：同一套「当前生命值」在界面上是百分比，而人类所有部位
            // 耐久相加在 1000 点上下，直接乘 5% 会打出 50+，远高于玩家感知的「5% 生命值」。
            float healthPercent = target.health?.summaryHealth?.SummaryHealthPercent ?? 0f;
            float amount = 100f * healthPercent * DamageFraction;
            if (amount <= 0f) return;

            DamageInfo damage = new DamageInfo(
                DamageDefOf.Blunt,
                amount,
                0f,
                -1f,
                instigator,
                null,
                null,
                DamageInfo.SourceCategory.ThingOrUnknown,
                null,
                instigatorGuilty: true,
                spawnFilth: true,
                QualityCategory.Normal,
                checkForJobOverride: true,
                preventCascade: false);
            damage.SetIgnoreArmor(true);
            target.TakeDamage(damage);

            // 原版规则：倒地 Pawn 的 StunHandler 会在下一 tick 主动清空眩晕，因此对已倒地目标不再附加。
            if (target.Dead || target.Destroyed || !target.Spawned || target.Downed) return;

            StunHandler stunner = target.stances?.stunner;
            if (stunner != null)
            {
                stunner.StunFor(StunTicks, instigator, addBattleLog: true, showMote: true);
            }
        }

    }

    /// <summary>
    /// 在跳跃者真正落地的那一刻触发震地者。
    /// Prefix 在 TryDrop 之前记下 innerContainer 里的 Pawn；Postfix 时 innerContainer 已空，不能再从 FlyingPawn 取。
    /// 非跳跃来源的 PawnFlyer（血肉兽等空降）同样会走这里，但只有带 QING_ZDZ 的 Pawn 才会真正触发。
    /// </summary>
    [HarmonyPatch(typeof(PawnFlyer), "RespawnPawn")]
    [QingPatchOwner("Trait")]
    internal static class Patch_PawnFlyer_RespawnPawn_ZhenDiZhe
    {
        [HarmonyPrefix]
        public static void CaptureFlyingPawn(PawnFlyer __instance, out Pawn __state)
        {
            __state = __instance?.FlyingPawn;
        }

        [HarmonyPostfix]
        public static void AfterRespawn(Pawn __state)
        {
            try
            {
                ZhenDiZheUtility.Trigger(__state);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"震地者落地触发异常: {ex}");
            }
        }
    }
}

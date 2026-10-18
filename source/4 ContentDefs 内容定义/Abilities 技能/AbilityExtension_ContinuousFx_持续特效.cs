using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 【三段式技能特效扩展】给任意 Ability 提供完整的施法周期视觉反馈：
    ///   ① 释放时（前摇开始）：交给 XML 的 warmupEffecter（原版 SubEffecter_SprayerTriggered 那一刻爆发）
    ///   ② 释放中（前摇持续）：本扩展按 intervalTicks 反复撒粒子，解决原版
    ///      SubEffecter_SprayerContinuous 在长前摇技能上不产粒子的问题
    ///   ③ 结束前（前摇末尾）：WarmupTicksLeft 走到 endTicks 时小爆发一次（"将要发生"的预告）
    ///   ④ 结束时（前摇走完、技能生效）：Casting 由 true 变 false 的那一帧，
    ///      播一次环形大爆发 + 音效（"落定"的明确标记）——灵潜这类 60 秒长前摇技能尤其需要
    ///
    /// 设计原则：
    ///   - 不继承 QING_AbilityExtension，避免被 QING_Ability.Activate 的 Apply 链误调；
    ///   - 所有字段都是 XML 直接可填的简单类型，无需改代码即可调参；
    ///   - 查找走手写 for 循环，不依赖 Def.GetModExtension 的扩展方法签名；
    ///   - 每 tick 只对「Casting == true」的技能做一次极轻量判断，不产生 GC。
    /// </summary>
    public class QING_AbilityExtension_ContinuousFx : DefModExtension
    {
        // ===== 释放中：持续粒子 =====

        /// <summary>主粒子（必填，为空则该扩展的持续段不起作用）。</summary>
        public FleckDef fleckDef;

        /// <summary>副粒子（可选，与主粒子交替出现，用于增加层次）。</summary>
        public FleckDef fleckDef2;

        /// <summary>每隔多少 tick 撒一次粒子。12 ≈ 每秒 5 次，30 ≈ 每秒 2 次。</summary>
        public int intervalTicks = 12;

        /// <summary>每次撒几个粒子。</summary>
        public int countPerBurst = 1;

        /// <summary>撒粒子的散布半径（格）。</summary>
        public float radius = 0.4f;

        /// <summary>粒子大小的随机区间。</summary>
        public FloatRange scaleRange = new FloatRange(0.5f, 0.9f);

        /// <summary>粒子飞散速度的随机区间。</summary>
        public FloatRange speedRange = new FloatRange(0.2f, 0.6f);

        /// <summary>粒子自旋速度的随机区间。</summary>
        public FloatRange rotationRateRange = new FloatRange(-60f, 60f);

        /// <summary>粒子飞行方向的随机区间（度）。360 表示全向。</summary>
        public FloatRange angleRange = new FloatRange(0f, 360f);

        /// <summary>相对目标格子的高度偏移（0.1 大约在脚踝高度）。</summary>
        public float altitudeOffset = 0.1f;

        // ===== 结束前：预告爆发 =====

        /// <summary>结束前爆发用的粒子（为空则不爆发）。</summary>
        public FleckDef endFleckDef;

        /// <summary>结束前爆发时播的音效（为空则不播）。</summary>
        public SoundDef endSoundDef;

        /// <summary>前摇剩余多少 tick 时触发结束前爆发（18 tick ≈ 0.3 秒）。</summary>
        public int endTicks = 18;

        /// <summary>结束前爆发撒几个粒子。</summary>
        public int endCount = 16;

        /// <summary>结束前爆发的粒子大小。</summary>
        public float endScale = 1.15f;

        /// <summary>结束前爆发的粒子飞散速度。</summary>
        public float endSpeed = 1.1f;

        // ===== 结束时：落定爆发 =====

        /// <summary>
        /// 落定粒子（为空则回退到 endFleckDef）。
        /// 建议填「环 / 波纹 / 光晕」这类能一眼看出"成了"的图形。
        /// </summary>
        public FleckDef finishFleckDef;

        /// <summary>落定音效（为空则回退到 endSoundDef）。</summary>
        public SoundDef finishSoundDef;

        /// <summary>落定爆发撒几个粒子（沿圆周均匀分布，默认 24）。</summary>
        public int finishCount = 24;

        /// <summary>落定粒子的大小。</summary>
        public float finishScale = 1.45f;

        /// <summary>落定粒子的飞散半径（格）。粒子从中心沿圆周向外抛。</summary>
        public float finishSpread = 1.15f;

        /// <summary>
        /// 落定时在中心额外放一个静止的大环（可选，为空则不放）。
        /// 这一颗不飞散，用于给出"啪一下定住"的视觉锚点。
        /// </summary>
        public FleckDef finishCoreFleckDef;

        /// <summary>中心大环的缩放。</summary>
        public float finishCoreScale = 2.2f;

        // ===== 运行时 =====

        /// <summary>
        /// 每 tick 调用一次（已由补丁保证只在 Casting == true 时进来）。
        /// 内部再做一次「到点」判断，避免每个 pawn 同帧生成。
        /// </summary>
        public void Tick(Ability ability)
        {
            if (fleckDef == null) return;

            Pawn pawn = ability?.pawn;
            if (pawn == null || !pawn.Spawned) return;

            Map map = pawn.Map;
            if (map == null) return;

            Verb verb = ability.verb;

            // ---- ③ 结束前爆发：前摇剩余 tick 精确命中 endTicks 那一帧 ----
            if (endTicks > 0 && verb != null && verb.WarmupTicksLeft == endTicks)
            {
                EmitEndBurst(pawn, map, verb);
            }

            // ---- ② 释放中：按 tick 取模撒粒子 ----
            // 用 def.shortHash 做相位偏移，避免同一 pawn 的多个技能同帧爆发。
            int interval = intervalTicks > 0 ? intervalTicks : 12;
            int phase = Mathf.Abs(ability.def?.shortHash ?? 0) % interval;
            if ((Find.TickManager.TicksGame + phase) % interval != 0) return;

            IntVec3 cell = ResolveTargetCell(pawn, verb);
            Vector3 center = cell.ToVector3Shifted();
            center.y += altitudeOffset;

            for (int i = 0; i < countPerBurst; i++)
            {
                // 主副粒子交替，增加层次感
                FleckDef pick = (fleckDef2 != null && (i & 1) == 1) ? fleckDef2 : fleckDef;
                SpawnFleck(map, center, pick, radius, scaleRange.RandomInRange,
                    angleRange.RandomInRange, speedRange.RandomInRange,
                    rotationRateRange.RandomInRange);
            }
        }

        /// <summary>结束前的大爆发：粒子 + 可选音效。</summary>
        private void EmitEndBurst(Pawn pawn, Map map, Verb verb)
        {
            IntVec3 cell = ResolveTargetCell(pawn, verb);
            Vector3 center = cell.ToVector3Shifted();
            center.y += altitudeOffset;

            if (endFleckDef != null && endCount > 0)
            {
                for (int i = 0; i < endCount; i++)
                {
                    SpawnFleck(map, center, endFleckDef, radius, endScale,
                        angleRange.RandomInRange, endSpeed, rotationRateRange.RandomInRange);
                }
            }

            if (endSoundDef != null)
            {
                endSoundDef.PlayOneShot(new TargetInfo(cell, map));
            }
        }

        /// <summary>
        /// ④ 施法结束（技能真正生效）时的落定爆发。
        /// 与「结束前爆发」的区别：这里是圆周均匀抛射 + 中心定住一颗大环，
        /// 视觉上是「砰一下定形」，而不是零散地溅。
        /// </summary>
        public void PlayFinishFx(Ability ability)
        {
            Pawn pawn = ability?.pawn;
            if (pawn == null || !pawn.Spawned) return;

            Map map = pawn.Map;
            if (map == null) return;

            Verb verb = ability.verb;
            IntVec3 cell = ResolveTargetCell(pawn, verb);
            Vector3 center = cell.ToVector3Shifted();
            center.y += altitudeOffset;

            FleckDef burst = finishFleckDef != null ? finishFleckDef : endFleckDef;
            int count = finishCount > 0 ? finishCount : 24;
            float speed = finishSpread * 1.6f;

            if (burst != null)
            {
                // 沿圆周均匀分布 + 每颗抖动一点角度和速度，避免机械式对齐
                for (int i = 0; i < count; i++)
                {
                    float angle = 360f * i / count + Rand.Range(-6f, 6f);
                    float spd = speed * Rand.Range(0.75f, 1.25f);
                    SpawnFleck(map, center, burst, 0f, finishScale, angle, spd,
                        rotationRateRange.RandomInRange);
                }
            }

            // 中心大环：这颗不飞散，直接定在原地
            if (finishCoreFleckDef != null)
            {
                SpawnFleck(map, center, finishCoreFleckDef, 0f, finishCoreScale,
                    Rand.Range(0f, 360f), 0f, Rand.Range(-8f, 8f));
            }

            SoundDef sound = finishSoundDef != null ? finishSoundDef : endSoundDef;
            if (sound != null)
            {
                sound.PlayOneShot(new TargetInfo(cell, map));
            }
        }

        /// <summary>目标格子：优先取当前施法目标，无效则退回施法者自身。</summary>
        private static IntVec3 ResolveTargetCell(Pawn pawn, Verb verb)
        {
            if (verb != null)
            {
                LocalTargetInfo tgt = verb.CurrentTarget;
                if (tgt.IsValid && tgt.Cell.IsValid) return tgt.Cell;
            }
            return pawn.Position;
        }

        /// <summary>在指定中心点周围撒一个粒子（位置带随机水平偏移）。</summary>
        private static void SpawnFleck(Map map, Vector3 center, FleckDef def, float spread,
            float scale, float angle, float speed, float rotationRate)
        {
            if (def == null) return;

            Vector3 pos = spread > 0.001f ? center + Gen.RandomHorizontalVector(spread) : center;

            map.flecks.CreateFleck(new FleckCreationData
            {
                def = def,
                spawnPosition = pos,
                scale = scale,
                rotation = Rand.Range(0f, 360f),
                rotationRate = rotationRate,
                velocityAngle = angle,
                velocitySpeed = speed,
                // -1 表示「从现在开始计龄」，否则会被当作已存在很久的粒子直接淡出
                ageTicksOverride = -1
            });
        }
    }

    /// <summary>
    /// 【补丁】对任意 Ability 的 AbilityTick 追加三段特效驱动。
    /// 之所以补基类而不只在 QING_Ability 里写：
    ///   项目里有 17 个技能用的是原生 &lt;AbilityDef&gt;，其实例是 RimWorld.Ability
    ///   而非 QING_Ability，只能在基类上打补丁才能全覆盖。
    ///
    /// Prefix + __state 的用法：
    ///   Ability.AbilityTick 的末尾会把 wasCastingOnPrevTick 更新成当前值，
    ///   所以在 Postfix 里已经读不到「上一帧是否在施法」。
    ///   用 Harmony 的 __state 在 Prefix 先把旧值存下来，Postfix 里对比，
    ///   才能捕获「施法刚结束」那一帧（每个 Ability 的调用各自独立，不会串）。
    ///
    /// 性能：Prefix 只读一个属性；Postfix 第一道判断绝大多 tick 直接 return。
    /// </summary>
    [HarmonyPatch(typeof(Ability), nameof(Ability.AbilityTick))]
    public static class Patch_Ability_ContinuousFx
    {
        /// <summary>补丁内部异常只记一次，避免刷屏拖慢游戏。</summary>
        private static bool loggedError;

        /// <summary>记录本次调用前的 Casting 状态。</summary>
        [HarmonyPrefix]
        public static void Prefix(Ability __instance, out bool __state)
        {
            __state = __instance != null && __instance.Casting;
        }

        [HarmonyPostfix]
        public static void Postfix(Ability __instance, bool __state)
        {
            try
            {
                if (__instance == null) return;

                bool now = __instance.Casting;

                QING_AbilityExtension_ContinuousFx ext = FindExtension(__instance.def);
                if (ext == null) return;

                // ---- ④ 施法刚结束 ----
                if (__state && !now)
                {
                    // 只有前摇正常走完（WarmupTicksLeft 归零）才算「施法成功」；
                    // 被玩家取消 / 目标死亡等中断情况下 WarmupTicksLeft 仍大于 0，
                    // 这时候不播落定音效，免得给出「成功了」的错误暗示。
                    Verb verb = __instance.verb;
                    if (verb == null || verb.WarmupTicksLeft <= 0)
                    {
                        ext.PlayFinishFx(__instance);
                    }
                    return;
                }

                // 不在施法中就什么都不做（绝大多数 tick 走这里）
                if (!now) return;

                ext.Tick(__instance);
            }
            catch (Exception e)
            {
                if (!loggedError)
                {
                    loggedError = true;
                    Log.Error("[QING] 持续特效驱动异常（后续同类异常将不再记录）：" + e);
                }
            }
        }

        /// <summary>
        /// 手写遍历 modExtensions 取扩展。
        /// 不用 LINQ、不用 Def.GetModExtension，避免装箱与签名风险；
        /// 扩展数量通常 1~3 个，且只在 Casting 期间才查，开销可忽略。
        /// </summary>
        private static QING_AbilityExtension_ContinuousFx FindExtension(AbilityDef def)
        {
            List<DefModExtension> list = def?.modExtensions;
            if (list == null) return null;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is QING_AbilityExtension_ContinuousFx ext) return ext;
            }
            return null;
        }
    }
}

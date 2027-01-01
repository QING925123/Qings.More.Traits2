using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    // Spawn/SpawnAttached 和 SetupWarmupEffecter 会连续调用 Trigger。
    // 标记属于单个 Effecter 实例，不同施法者、不同施法之间互不影响。
    public sealed class SubEffecter_QingCastSound(SubEffecterDef def, Effecter parent)
        : SubEffecter_SoundTriggered(def, parent)
    {
        private bool played;

        public override void SubTrigger(TargetInfo A, TargetInfo B, int overrideSpawnTick = -1, bool force = false)
        {
            if (played) return;
            played = true;
            base.SubTrigger(A, B, overrideSpawnTick, force);
        }
    }

    public enum QingFxMotion
    {
        Mark, Gather, Orbit, Rise, Fall, Split, Stream, Sweep, Trail, Fan, Grow, Drift
    }

    /// <summary>前摇中的一段动作。at/until 是前摇百分比，interval 是 tick，省略时只播一次。</summary>
    public sealed class QingCastCue
    {
        public FleckDef fleck;
        public FleckDef alternate;
        public QingFxMotion motion;
        public int at, interval, finalInterval;
        public int until = 100;
        public int count = 1;
        public bool caster;
        public float radius = 0.7f, scale = 1f, speed = 1f, spin, offset, angle;
        public float arc = 65f;
        public float hold = -1f; // 仅覆盖本粒子稳定段秒数，保留 Def 的淡入淡出。

        // 仅前摇使用曲线和按 tick 计算的粒子尺寸渐变。已生成粒子的透明度仍由 FleckDef 控制。
        public QingFxCurve curve;
        // 持续图形独立于粒子发射频率。半径和线宽以格计，spin 为度/秒，angle 从东向北递增。
        // 例：<visual>Ticks</visual><divisions>12</divisions><spin>90</spin>。
        // 释放图形未设 tailTicks 时默认显示 12 tick，不额外补发粒子。endTint 省略时沿用 tint。
        public QingFxVisual visual;
        /// <summary>可选短动作。前摇跟随 at 至 until，释放跟随 tailTicks，默认不占用角色动画通道。</summary>
        public AnimationDef animation;

        // 新模板只在高级特效开启时登记。旧的范围、连线和目标提示始终走原路径。
        internal bool TrackGraphic => visual != QingFxVisual.None &&
            (visual < QingFxVisual.Flash || AbilityFxQuality.Current.Advanced);
        internal bool TrackAnimation => animation != null && AbilityFxQuality.Current.Animations;
        public float width = 0.045f;
        public int divisions = 12;
        public Color tint = Color.white;
        public Color? endTint;
        public int fadeIn, fadeOut;
        // 前摇中断、成功释放后的额外发射时长，默认关闭。沿用 interval，最短间隔为一 tick。
        public int cancelTicks, tailTicks;

        internal void Play(Pawn pawn, LocalTargetInfo target, int beat, float progress)
            => Emit(pawn, target, beat, progress, 1f);

        internal void Emit(Pawn pawn, LocalTargetInfo target, int beat, float progress, float size)
        {
            if (fleck == null && alternate == null) return;
            Map map = pawn.Map;
            Thing anchor = caster || !target.IsValid ? pawn : target.Thing;
            if (anchor != null && (!anchor.Spawned || anchor.Map != map)) return;
            Vector3 center = anchor?.DrawPos ?? target.Cell.ToVector3Shifted();
            center.z += offset;
            FleckDef def = alternate != null && (beat & 1) != 0 ? alternate : fleck;
            if (def == null) return;

            for (int i = 0; i < count; i++)
            {
                float u = count == 1 ? 0.5f : (float)i / (count - 1);
                float degrees = angle + 360f * i / count + beat * 137.5f;
                Vector3 pos = center, velocity = default;
                float rotation = motion == QingFxMotion.Mark ? angle : 0f;
                float? flight = null;
                FleckAttachLink link = default;
                float orbit = 0f;
                switch (motion)
                {
                    case QingFxMotion.Gather:
                        Vector3 radial = Direction(degrees);
                        pos += radial * radius;
                        velocity = radial * -speed;
                        if (speed > 0f) flight = radius / speed;
                        break;
                    case QingFxMotion.Orbit:
                        if (anchor == null) return;
                        pos += Direction(degrees) * radius;
                        link = new FleckAttachLink(anchor);
                        orbit = speed * (1f + progress);
                        break;
                    case QingFxMotion.Rise:
                    case QingFxMotion.Fall:
                        pos.x += radius * MathF.Sin(degrees * MathF.PI / 180f);
                        velocity.z = motion == QingFxMotion.Rise ? speed : -speed;
                        break;
                    case QingFxMotion.Split:
                        float side = i % 2 == 0 ? -1f : 1f;
                        pos.x += side * radius;
                        velocity.x = side * speed;
                        rotation = side * angle;
                        break;
                    case QingFxMotion.Stream:
                        // 把粒子依次放在连线上，远距离也不会因寿命短而飞不到。
                        pos = Vector3.Lerp(pawn.DrawPos, center, speed < 0 ? 1f - progress : progress);
                        break;
                    case QingFxMotion.Sweep:
                        pos.x += (progress * 2f - 1f) * radius;
                        pos.z += (u - 0.5f) * radius;
                        break;
                    case QingFxMotion.Trail:
                        float facing = pawn.Rotation.AsAngle;
                        pos += Direction(facing + 90f) * ((u - 0.5f) * radius);
                        velocity = Direction(facing + 180f) * speed;
                        rotation = facing;
                        break;
                    case QingFxMotion.Fan:
                        velocity = Direction(angle + (u - 0.5f) * arc) * speed;
                        break;
                    case QingFxMotion.Grow:
                        pos += Direction(degrees) * (radius * progress);
                        break;
                    case QingFxMotion.Drift:
                        pos += Direction(degrees) * radius;
                        velocity = Direction(degrees + 60f) * speed;
                        break;
                }
                if (!pos.ToIntVec3().InBounds(map)) continue;
                map.flecks.CreateFleck(new FleckCreationData
                {
                    def = def, spawnPosition = pos, velocity = velocity, scale = scale * size,
                    rotation = rotation, rotationRate = spin, ageTicksOverride = -1,
                    solidTimeOverride = hold >= 0f ? hold : null,
                    airTimeLeft = flight, link = link, orbitSpeed = orbit, orbitSnapStrength = 0.5f
                });
            }
        }

        // 在实际结算点调用。特效异常不能阻断传送、治疗或生成分身。
        internal static void MarkAt(Pawn pawn, string name, float scale)
        {
            try
            {
                FleckDef def = DefDatabase<FleckDef>.GetNamedSilentFail(name);
                if (pawn?.Spawned == true && def != null)
                    pawn.Map.flecks.CreateFleck(new FleckCreationData
                    {
                        def = def, spawnPosition = pawn.DrawPos, scale = scale, ageTicksOverride = -1
                    });
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[QING] 目标特效异常：" + e, 1904553);
            }
        }

        internal static void PointToCaravan(Pawn caster, IntVec3 entry)
        {
            if (caster?.Spawned != true || !entry.InBounds(caster.Map) || entry == caster.Position) return;
            try
            {
                var compass = DefDatabase<FleckDef>.GetNamedSilentFail("QING_Fleck_CaravanRing");
                if (compass == null) return;
                caster.Map.flecks.CreateFleck(new FleckCreationData
                {
                    def = compass, spawnPosition = caster.DrawPos, scale = 0.8f,
                    rotation = (entry - caster.Position).ToVector3().AngleFlat() - 45f,
                    solidTimeOverride = 0.6f, ageTicksOverride = -1
                });
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[QING] 商队方位特效异常：" + e, 1904555);
            }
        }

        internal static void Treatment(Pawn caster, Pawn patient)
        {
            try
            {
                if (!patient.Spawned || caster.Map != patient.Map) return;
                FleckMaker.ThrowMetaIcon(patient.Position, patient.Map, FleckDefOf.HealingCross);
                if (caster == patient) return;
                FleckDef heart = DefDatabase<FleckDef>.GetNamedSilentFail("QING_Fleck_Heart");
                if (heart == null) return;
                patient.Map.flecks.CreateFleck(new FleckCreationData
                {
                    def = heart, spawnPosition = caster.DrawPos, scale = 0.52f,
                    velocity = (patient.DrawPos - caster.DrawPos) * 2f,
                    airTimeLeft = 0.5f, ageTicksOverride = -1
                });
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[QING] 治疗特效异常：" + e, 1904554);
            }
        }

        private static Vector3 Direction(float degrees)
        {
            float radians = degrees * MathF.PI / 180f;
            return new Vector3(MathF.Sin(radians), 0f, MathF.Cos(radians));
        }
    }

    public class QING_AbilityExtension_ContinuousFx : DefModExtension
    {
        public List<QingCastCue> warmup;
        public List<QingCastCue> finish;
        // 有些 Comp 即使没有成功处理任何对象，Ability.Activate 仍会返回 true。
        public bool confirmInComp;
        public SoundDef finishSoundDef;
        public float finishCameraShake;

        // 按前摇实例隔离并发施法。弱键允许姿态退出后连同时间轴一起回收。
        private readonly ConditionalWeakTable<Stance_Warmup, AbilityFxTimeline> timelines = new();

        internal void Tick(Ability ability, Stance_Warmup stance)
        {
            if (stance.ticksLeft <= 0 || ability.pawn?.Spawned != true || !QingAbilityFxAPI.Active(ability.def.defName)) return;
            bool enabled = QingAbilityFxAPI.Allows(ability.def, this, false);
            if (!enabled && travelFleckDef == null) return;
            if (!timelines.TryGetValue(stance, out var state))
            {
                int passed = Math.Max(0, Find.TickManager.TicksGame - stance.startedTick);
                state = new AbilityFxTimeline(stance.ticksLeft, passed, enabled ? warmup : null);
                timelines.Add(stance, state);
                if (passed <= 1 && travelFleckDef != null) PlayTravelFx(ability);
            }
            if (!enabled) return;
            var context = new AbilityFxContext(ability, ability.pawn, ability.pawn.Map, ability.verb.CurrentTarget);
            state.Advance(stance.ticksLeft, warmup, context, stance);
        }

        internal void PlayFinishFx(Ability ability, LocalTargetInfo target)
        {
            Pawn pawn = ability.pawn;
            if (pawn?.Spawned != true) return;
            var visuals = pawn.Map.GetComponent<TraitDraftVisualDrawer>();
            visuals?.AbilityEffects?.Confirm(ability);
            if (QingAbilityFxAPI.Allows(ability.def, this, true))
            {
                var context = new AbilityFxContext(ability, pawn, pawn.Map, target);
                foreach (QingCastCue cue in finish)
                {
                    cue.Play(pawn, target, 0, 1f);
                    if (cue.tailTicks > 0 || cue.TrackGraphic || cue.TrackAnimation) visuals?.EnsureAbilityEffects().Tail(context, cue);
                }
            }
            if (finishSoundDef != null)
                finishSoundDef.PlayOneShot(new TargetInfo(target.IsValid && target.Cell.InBounds(pawn.Map)
                    ? target.Cell : pawn.Position, pawn.Map));
            if (finishCameraShake > 0f && Find.CameraDriver != null && QingAbilityFxAPI.Active(ability.def.defName))
                Find.CameraDriver.shaker.DoShake(finishCameraShake);
        }

        /// <summary>
        /// 施法刚起手时，从施法者位置抛向目标的一颗飞行 fleck（为空则不飞）。
        /// 用途：病娇执念的「爱心从使用者飞向被使用者」。
        /// 为什么必须放 C#：SubEffecterDef.spawnLocType 只有 OnSource / OnTarget /
        /// BetweenPositions 三档，没有「从 A 直线飞向 B」的能力；
        /// 只有 FleckCreationData.velocity + airTimeLeft 才能表达真正的飞行。
        /// </summary>
        public FleckDef travelFleckDef;

        /// <summary>飞行速度（格/秒）。到目标的飞行时长 = 距离 / 速度，自动算。</summary>
        public float travelSpeed = 9f;

        /// <summary>飞行 fleck 的缩放。</summary>
        public float travelScale = 1f;

        /// <summary>飞行 fleck 的自转角速度（度/秒）。0 = 不转。</summary>
        public float travelRotationRate;

        /// <summary>
        /// 起手瞬间从施法者抛出一颗飞行 fleck，让它自己飞到目标身上。
        /// 调用时机：Patch_Ability_ContinuousFx 首次看到本次前摇 的那一帧。
        /// 
        /// 实现要点：
        ///   1. velocity 用水平单位向量 × 速度，飞行时长用「距离 / 速度」，
        ///      这样 fleck 到达目标时 airTimeLeft 刚好归零、停在目标身上淡出；
        ///   2. 弧线不自己算，交给 FleckDef.archHeight + archCurve（引擎的 FleckThrown 内置）；
        ///   3. 目标移动不管：飞行通常不到 1 秒，漂移可以忽略；穿墙也不管（纯视觉）。
        /// </summary>
        public void PlayTravelFx(Ability ability)
        {
            if (travelFleckDef == null || ability == null || !QingAbilityFxAPI.Active(ability.def.defName)) return;

            Pawn pawn = ability.pawn;
            if (pawn == null || !pawn.Spawned) return;

            Map map = pawn.MapHeld;
            if (map == null) return;

            // 目标可能已经丢了（玩家中途取消），这种情况不飞
            Verb verb = ability.verb;
            LocalTargetInfo target = verb != null ? verb.CurrentTarget : LocalTargetInfo.Invalid;
            if (!target.IsValid) return;

            Vector3 from = pawn.DrawPos;
            Vector3 to = target.HasThing ? target.Thing.DrawPos : target.Cell.ToVector3Shifted();
            Vector3 delta = to - from;
            float dist = delta.MagnitudeHorizontal();

            // 贴脸施法没什么好飞的，直接跳过，免得颗粒卡在原点抖动
            if (dist < 0.5f) return;

            float speed = travelSpeed > 0.1f ? travelSpeed : 9f;
            float flightSeconds = Mathf.Clamp(dist / speed, 0.12f, 3f);

            Vector3 dir = new Vector3(delta.x / dist, 0f, delta.z / dist);

            FleckDef def = travelFleckDef;
            float scale = travelScale > 0.01f ? travelScale : 1f;

            // 抛物线完全由 FleckDef 自己的 archHeight（FloatRange）决定，这里只负责方向和时长；
            // 发现 Def 忘了配弧线就提醒一次，但不改 Def —— Def 是全局共享对象，改了会污染同类粒子。
            if (def.archHeight.max <= 0f)
            {
                // Def 里忘了写 archHeight 时不强行改 def（Def 是共享对象），只提醒一次
                if (!warnedTravelArch)
                {
                    warnedTravelArch = true;
                    LogUtil.Warning("飞行 fleck「" + def.defName + "」没有 archHeight，爱心会走直线。");
                }
            }

            map.flecks.CreateFleck(new FleckCreationData
            {
                def = def,
                spawnPosition = from,
                scale = scale,
                // 心形贴图本身是正立的；飞行发生在水平面上，随机 rotation 只会让它歪着飞。
                // 这里固定 0，让爱心保持正立穿过半空。
                rotation = 0f,
                rotationRate = travelRotationRate,
                velocity = dir * speed,
                airTimeLeft = flightSeconds,
                ageTicksOverride = -1,
            });
        }

        /// <summary>archHeight 缺失的警告只打一次，避免每个技能每次施法刷屏。</summary>
        private static bool warnedTravelArch;

    }

    [PatchSystem.QingPatchOwner("Content")]
    [HarmonyPatch(typeof(Ability), nameof(Ability.AbilityTick))]
    internal static class Patch_Ability_ContinuousFx
    {
        [HarmonyPostfix]
        public static void Postfix(Ability __instance)
        {
            if (__instance?.def?.modExtensions == null || __instance.pawn?.Spawned != true) return;
            try
            {
                if (__instance.pawn.stances?.curStance is Stance_Warmup stance &&
                    stance.verb == __instance.verb)
                {
                    __instance.def.GetModExtension<QING_AbilityExtension_ContinuousFx>()?.Tick(__instance, stance);
                    AbilityAudio.Tick(__instance, stance);
                }
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[QING] 前摇特效异常：" + e, 1904551);
            }
        }
    }

    // 取消或失去目标也会清掉 WarmupStance，只有实际出手返回 true 才能播落定。
    [PatchSystem.QingPatchOwner("Content")]
    [HarmonyPatch(typeof(Verb_CastAbility), "TryCastShot")]
    internal static class Patch_Ability_FinishFx
    {
        [HarmonyPostfix]
        public static void Postfix(Verb_CastAbility __instance, bool __result)
        {
            if (__result) Confirm(__instance.ability, __instance.CurrentTarget, false);
        }

        internal static void Confirm(Ability ability, LocalTargetInfo target, bool fromComp = true)
        {
            try
            {
                var fx = ability?.def?.GetModExtension<QING_AbilityExtension_ContinuousFx>();
                if (fx != null && fx.confirmInComp == fromComp)
                {
                    AbilityAudio.Play(ability, target, manual: false);
                    fx.PlayFinishFx(ability, target);
                }
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[QING] 收尾特效异常：" + e, 1904552);
            }
        }
    }
}

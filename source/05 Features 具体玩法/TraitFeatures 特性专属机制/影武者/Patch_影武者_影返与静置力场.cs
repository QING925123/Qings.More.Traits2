using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits.Patches
{
    /// <summary>影武者的运行时逻辑：技能校验、返回传送、静置力场吸收判定。</summary>
    internal static class YWZUtility
    {
        public const string FailNoTrait = "QING_YWZ_Fail_NoTrait";
        public const string FailNoShadow = "QING_YWZ_Fail_NoShadow";
        public const string FailDowned = "QING_YWZ_Fail_Downed";
        public const string FailUnavailable = "QING_YWZ_Fail_Unavailable";
        public const string FailNoLanding = "QING_YWZ_Fail_NoLanding";

        public static bool HasTrait(Pawn pawn)
        {
            if (pawn == null) return false;
            TraitDef traitDef = QING_TraitsDefOf.QING_YWZ;
            return traitDef != null && pawn.story?.traits != null && pawn.story.traits.HasTrait(traitDef);
        }

        private static bool IsValidLandingCell(IntVec3 cell, Map map)
        {
            return cell.InBounds(map) && cell.Standable(map) && cell.GetFirstPawn(map) == null;
        }

        /// <summary>
        /// 只检查可返回性与落点，不改动任何状态。Gizmo 刷新和实际发动共用这一套规则。
        /// 返回原虚影格；被占/不可站立时按 GenRadial 由近到远找 3 格内最近合法格。
        /// </summary>
        public static bool TryFindReturnDestination(Pawn pawn, out IntVec3 dest, out string failKey)
        {
            dest = IntVec3.Invalid;
            failKey = null;
            if (pawn == null || !HasTrait(pawn))
            {
                failKey = FailNoTrait;
                return false;
            }
            if (pawn.Dead || !pawn.Spawned || pawn.Map == null)
            {
                failKey = FailUnavailable;
                return false;
            }
            if (pawn.Downed)
            {
                failKey = FailDowned;
                return false;
            }

            GameComponent_QING_YWZManager manager = GameComponent_QING_YWZManager.Instance;
            YWZShadowData data = manager?.GetState(pawn);
            int now = GenTicks.TicksGame;
            Map map = pawn.Map;
            if (data == null || !data.hasShadow || now >= data.shadowExpireTick || data.shadowMapId != map.uniqueID)
            {
                failKey = FailNoShadow;
                return false;
            }

            IntVec3 origin = data.ShadowCell;
            if (!origin.InBounds(map))
            {
                failKey = FailNoShadow;
                return false;
            }
            if (IsValidLandingCell(origin, map))
            {
                dest = origin;
                return true;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(origin, 3f, true))
            {
                if (cell == origin) continue;
                if (IsValidLandingCell(cell, map))
                {
                    dest = cell;
                    return true;
                }
            }

            failKey = FailNoLanding;
            return false;
        }

        /// <summary>
        /// 「影返」：消耗虚影直接传回，并在落点开启 5 秒静置力场。
        /// 不走 PawnFlyer，因此不会再次触发落地类效果（例如震地者地震波）。
        /// </summary>
        public static bool TryUseReturn(Pawn pawn, out string failKey)
        {
            if (!TryFindReturnDestination(pawn, out IntVec3 dest, out failKey)) return false;

            GameComponent_QING_YWZManager manager = GameComponent_QING_YWZManager.Instance;
            YWZShadowData data = manager?.GetState(pawn);
            Map map = pawn?.Map;
            if (manager == null || data == null || map == null)
            {
                failKey = FailUnavailable;
                return false;
            }

            int now = GenTicks.TicksGame;
            IntVec3 oldPos = pawn.Position;

            try
            {
                YWZVisuals.PlayReturnDeparture(map, oldPos);
                pawn.jobs?.StopAll();
                pawn.pather?.StopDead();
                pawn.Position = dest;
                pawn.Notify_Teleported(false, true);

                data.hasShadow = false;
                data.shadowFlickerOn = false;
                data.fieldActive = true;
                data.fieldMapId = map.uniqueID;
                data.SetFieldCell(dest);
                data.fieldExpireTick = now + GameComponent_QING_YWZManager.FieldDurationTicks;
                data.fieldStunGranted = false;
                data.fieldStunPriorExpireTick = 0;
                data.nextFieldFxTick = now;

                // 先让原版应用力场眩晕，再开启对其他来源的记录。
                StunHandler stunner = pawn.stances?.stunner;
                if (stunner != null)
                {
                    int priorStunTicks = Mathf.Max(0, stunner.StunTicksLeft);
                    data.fieldStunPriorExpireTick = now + priorStunTicks;
                    stunner.StunFor(GameComponent_QING_YWZManager.FieldDurationTicks, pawn,
                        addBattleLog: false, showMote: true);
                    data.fieldStunGranted = stunner.StunTicksLeft > priorStunTicks;
                }

                YWZVisuals.PlayReturnArrival(map, dest);
                YWZVisuals.PlayFieldStart(map, dest);
                MapComponent_QING_YWZCountdownDrawer.GetOrCreate(map);
            }
            catch (Exception ex)
            {
                LogUtil.Error("影武者", "影返传送过程中出现异常：" + ex);
            }
            return true;
        }

        /// <summary>
        /// 静置力场伤害吸收：必须仍站在落点格。离开后立刻永久解除，即便走回来也不再恢复。
        /// 调用方负责把 dinfo 归零、置 absorbed 并跳过后续伤害流程。
        /// </summary>
        public static bool TryAbsorbWithField(Pawn pawn, DamageInfo dinfo)
        {
            if (pawn == null || pawn.Dead || dinfo.Amount <= 0f) return false;
            GameComponent_QING_YWZManager manager = GameComponent_QING_YWZManager.Instance;
            YWZShadowData data = manager?.GetState(pawn);
            if (data == null || !data.fieldActive) return false;

            int now = GenTicks.TicksGame;
            bool valid = HasTrait(pawn) && pawn.Spawned && pawn.Map != null
                && pawn.Map.uniqueID == data.fieldMapId
                && pawn.Position == data.FieldCell
                && now < data.fieldExpireTick;
            if (!valid)
            {
                Map oldFieldMap = pawn.Map != null && pawn.Map.uniqueID == data.fieldMapId ? pawn.Map : null;
                manager.BreakField(data, oldFieldMap, pawn);
                return false;
            }

            YWZVisuals.PlayFieldHit(pawn.Map, pawn.Position);
            return true;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.Position), MethodType.Setter)]
    [QingPatchOwner("Trait")]
    internal static class Patch_Thing_Position_YWZ
    {
        [HarmonyPostfix]
        private static void Postfix(Thing __instance)
        {
            if (__instance is Pawn { Spawned: true } pawn && pawn.story != null)
                GameComponent_QING_YWZManager.Existing?.NotifyPositionChanged(pawn);
        }
    }

    [HarmonyPatch(typeof(StunHandler), nameof(StunHandler.StunFor))]
    [QingPatchOwner("Trait")]
    internal static class Patch_StunHandler_StunFor_YWZ
    {
        [HarmonyPostfix]
        private static void Postfix(StunHandler __instance, int ticks, bool __runOriginal)
        {
            if (__runOriginal && ticks > 0 && __instance.parent is Pawn { story: not null })
                GameComponent_QING_YWZManager.Existing?.NotifyExternalStun(__instance, ticks);
        }
    }

    /// <summary>影武者的所有 Fleck / Effecter 播放入口。Def 缺失时静默跳过，不影响机制生效。</summary>
    internal static class YWZVisuals
    {
        private const string ShadowMarkEffecter = "QING_Effecter_YWZ_ShadowMark";
        private const string ReturnEffecter = "QING_Effecter_YWZ_Return";
        private const string FieldStartEffecter = "QING_Effecter_YWZ_FieldStart";
        private const string FieldHitEffecter = "QING_Effecter_YWZ_FieldHit";
        private const string FieldBreakEffecter = "QING_Effecter_YWZ_FieldBreak";

        private const string ShadowFigureFleck = "QING_Fleck_YWZ_ShadowFigure";
        private const string ShadowFlickerFleck = "QING_Fleck_YWZ_ShadowFlicker";
        private const string ShadowRingFleck = "QING_Fleck_YWZ_ShadowRing";
        private const string FieldAuraFleck = "QING_Fleck_YWZ_FieldAura";
        private const string FieldOrbFleck = "QING_Fleck_YWZ_FieldOrb";
        private const string FieldHitFleck = "QING_Fleck_YWZ_FieldHit";

        private static void PlayEffecter(string effecterName, Map map, IntVec3 cell, int maintainTicks)
        {
            if (map == null || !cell.InBounds(map)) return;
            EffecterDef def = DefDatabase<EffecterDef>.GetNamedSilentFail(effecterName);
            if (def == null) return;
            try
            {
                Effecter effecter = def.Spawn();
                TargetInfo target = new TargetInfo(cell, map);
                effecter.Trigger(target, target);
                map.effecterMaintainer.AddEffecterToMaintain(effecter, cell, maintainTicks);
            }
            catch (Exception ex)
            {
                LogUtil.Error("影武者", "播放特效 " + effecterName + " 失败：" + ex);
            }
        }

        private static void SpawnFleck(string fleckName, Vector3 loc, Map map, float scale = 1f)
        {
            if (map == null) return;
            FleckDef def = DefDatabase<FleckDef>.GetNamedSilentFail(fleckName);
            if (def == null) return;
            try
            {
                FleckMaker.Static(loc, map, def, scale);
            }
            catch (Exception ex)
            {
                LogUtil.Error("影武者", "生成粒子 " + fleckName + " 失败：" + ex);
            }
        }

        /// <summary>跳跃落地：在起跳点炸开暗影标记，并立刻铺第一层虚影。之后由管理器每 15 tick 续播。</summary>
        public static void PlayShadowMarked(Map map, IntVec3 cell)
        {
            PlayEffecter(ShadowMarkEffecter, map, cell, 75);
            SpawnShadowPulse(map, cell, false);
        }

        /// <summary>
        /// 虚影的短周期叠加帧（只活约 0.5 秒）。这样虚影被影返消耗、被新跳跃覆盖或过期后，
        /// 最后一帧很快淡掉，不会留下一个还亮着的“假虚影”。
        /// </summary>
        public static void SpawnShadowPulse(Map map, IntVec3 cell, bool flickering)
        {
            if (map == null || !cell.InBounds(map)) return;
            SpawnFleck(flickering ? ShadowFlickerFleck : ShadowFigureFleck, cell.ToVector3Shifted(), map);
            if (!flickering)
            {
                SpawnFleck(ShadowRingFleck, cell.ToVector3(), map);
            }
        }

        public static void PlayShadowDissipate(Map map, IntVec3 cell)
        {
            PlayEffecter(ReturnEffecter, map, cell, 70);
        }

        public static void PlayReturnDeparture(Map map, IntVec3 cell)
        {
            PlayEffecter(ReturnEffecter, map, cell, 70);
        }

        public static void PlayReturnArrival(Map map, IntVec3 cell)
        {
            PlayEffecter(ReturnEffecter, map, cell, 70);
        }

        public static void SpawnFieldAura(Map map, IntVec3 cell)
        {
            if (map == null || !cell.InBounds(map)) return;
            SpawnFleck(FieldAuraFleck, cell.ToVector3Shifted(), map);
            SpawnFleck(FieldOrbFleck, cell.ToVector3Shifted(), map);
        }

        public static void PlayFieldStart(Map map, IntVec3 cell)
        {
            PlayEffecter(FieldStartEffecter, map, cell, 45);
            SpawnFieldAura(map, cell);
        }

        public static void PlayFieldHit(Map map, IntVec3 cell)
        {
            PlayEffecter(FieldHitEffecter, map, cell, 30);
            SpawnFleck(FieldHitFleck, cell.ToVector3Shifted(), map);
        }

        public static void PlayFieldBreak(Map map, IntVec3 cell)
        {
            PlayEffecter(FieldBreakEffecter, map, cell, 45);
        }
    }

    /// <summary>
    /// 跳跃落地留影。和震地者的 Postfix 各管各的，互不依赖执行先后。
    /// 起跳格取自 PawnFlyer.startVec（飞行期间 Pawn 已 Despawn，不能只靠当前 Pawn.Position）。
    /// </summary>
    [HarmonyPatch(typeof(PawnFlyer), "RespawnPawn")]
    [QingPatchOwner("Trait")]
    internal static class Patch_PawnFlyer_RespawnPawn_YWZ
    {
        private static readonly FieldInfo StartVecField = AccessTools.Field(typeof(PawnFlyer), "startVec");

        private sealed class YWZRespawnState
        {
            public Pawn Pawn;
            public Vector3 StartVec;
        }

        [HarmonyPrefix]
        private static void CaptureFlyingPawn(PawnFlyer __instance, out YWZRespawnState __state)
        {
            __state = null;
            if (__instance == null || StartVecField == null) return;
            try
            {
                Pawn pawn = __instance.FlyingPawn;
                if (pawn == null || !YWZUtility.HasTrait(pawn)) return;
                object raw = StartVecField.GetValue(__instance);
                if (raw is Vector3 startVec)
                {
                    __state = new YWZRespawnState { Pawn = pawn, StartVec = startVec };
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error("影武者", "捕获跳跃起跳点时出现异常：" + ex);
            }
        }

        [HarmonyPostfix]
        private static void AfterRespawn(PawnFlyer __instance, YWZRespawnState __state)
        {
            if (__state?.Pawn == null) return;
            Pawn pawn = __state.Pawn;
            try
            {
                if (pawn.Dead || !pawn.Spawned || pawn.Map == null || !YWZUtility.HasTrait(pawn)) return;
                GameComponent_QING_YWZManager.Instance?.NotifyJumpLanded(pawn, __state.StartVec.ToIntVec3(), GenTicks.TicksGame);
            }
            catch (Exception ex)
            {
                LogUtil.Error("影武者", "落地留下虚影时出现异常：" + ex);
            }
        }
    }

    /// <summary>
    /// 静置力场：在伤害流程最前端整次吸收，不靠护甲/减伤堆叠，因此爆炸、友伤、真实伤害同样有效。
    /// 优先级放在 First + 200，先于护盾/限伤/记仇等补丁；吸收后返回 false 让它们看不到这次伤害，
    /// 连击退、记仇之类的受伤后效也不会触发。
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    [QingPatchOwner("Trait")]
    internal static class Patch_Pawn_PreApplyDamage_YWZ
    {
        [HarmonyPriority(Priority.First + 200)]
        [HarmonyPrefix]
        private static bool Prefix(Pawn __instance, ref DamageInfo dinfo, ref bool absorbed)
        {
            try
            {
                if (YWZUtility.TryAbsorbWithField(__instance, dinfo))
                {
                    dinfo.SetAmount(0f);
                    absorbed = true;
                    return false;
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error("影武者", "静置力场吸收伤害时出现异常：" + ex);
            }
            return true;
        }
    }

    /// <summary>
    /// 「影返」按钮：只在玩家可控的殖民者身上追加，不占原版技能槽、不吃冷却。
    /// 无虚影或不可用时保留按钮并置灰给出原因；剩余秒数实时刷新。
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    [QingPatchOwner("Trait")]
    internal static class Patch_Pawn_GetGizmos_YWZ
    {
        private static readonly ConditionalWeakTable<Pawn, YWZGizmoEntry> gizmoCache = new ConditionalWeakTable<Pawn, YWZGizmoEntry>();

        [HarmonyPostfix]
        private static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance == null || __result == null || __instance.Dead) return;
            if (!__instance.IsColonistPlayerControlled) return;
            if (!YWZUtility.HasTrait(__instance)) return;

            if (!gizmoCache.TryGetValue(__instance, out YWZGizmoEntry entry))
            {
                entry = new YWZGizmoEntry(CreateGizmo(__instance));
                gizmoCache.Remove(__instance);
                gizmoCache.Add(__instance, entry);
            }
            entry.Refresh(__instance);
            __result = __result.Concat(entry.SingleGizmoArray);
        }

        private static Command_Action CreateGizmo(Pawn pawn)
        {
            Texture2D icon = ContentFinder<Texture2D>.Get("UI/Icons/QING_YWZ_Return", false);
            return new Command_Action
            {
                icon = icon ?? TexButton.Info,
                defaultLabel = "QING_YWZ_Gizmo_Label_Disabled".Translate().ToString(),
                defaultDesc = "QING_YWZ_Gizmo_Desc".Translate().ToString(),
                action = delegate
                {
                    if (pawn == null || pawn.Dead) return;
                    if (!YWZUtility.TryUseReturn(pawn, out string failKey) && !string.IsNullOrEmpty(failKey))
                    {
                        Messages.Message(failKey.Translate().ToString(), MessageTypeDefOf.RejectInput, false);
                    }
                }
            };
        }

        private sealed class YWZGizmoEntry
        {
            internal readonly Command_Action Gizmo;
            internal readonly Gizmo[] SingleGizmoArray;

            internal YWZGizmoEntry(Command_Action gizmo)
            {
                Gizmo = gizmo;
                SingleGizmoArray = new Gizmo[] { gizmo };
            }

            internal void Refresh(Pawn pawn)
            {
                Gizmo.defaultDesc = "QING_YWZ_Gizmo_Desc".Translate().ToString();
                bool canUse = YWZUtility.TryFindReturnDestination(pawn, out _, out string failKey);
                if (canUse)
                {
                    YWZShadowData data = GameComponent_QING_YWZManager.Instance?.GetState(pawn);
                    int remainingTicks = data != null ? Math.Max(0, data.shadowExpireTick - GenTicks.TicksGame) : 0;
                    int seconds = (remainingTicks + 59) / 60;
                    Gizmo.defaultLabel = "QING_YWZ_Gizmo_Label".Translate(seconds).ToString();
                    Gizmo.Disabled = false;
                    Gizmo.disabledReason = null;
                }
                else
                {
                    Gizmo.defaultLabel = "QING_YWZ_Gizmo_Label_Disabled".Translate().ToString();
                    Gizmo.Disabled = true;
                    Gizmo.disabledReason = (failKey ?? YWZUtility.FailUnavailable).Translate().ToString();
                }
            }
        }
    }
}

using System.Collections.Generic;
using QING_Traits.Patches;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「影武者」的随存档状态：一个 Pawn 同时只有一个虚影与一个静置力场。
    /// 坐标拆成三个 int 保存，避免依赖 Unity 结构体的 Scribe 支持。
    /// </summary>
    public class YWZShadowData : IExposable
    {
        public bool hasShadow;
        public int shadowMapId = -1;
        public int shadowCellX;
        public int shadowCellY;
        public int shadowCellZ;
        public int shadowExpireTick;
        public int nextShadowFxTick;
        public bool shadowFlickerOn;

        public bool fieldActive;
        public int fieldMapId = -1;
        public int fieldCellX;
        public int fieldCellY;
        public int fieldCellZ;
        public int fieldExpireTick;
        public int nextFieldFxTick;
        public bool fieldStunGranted;
        public int fieldStunPriorExpireTick;

        public IntVec3 ShadowCell => new IntVec3(shadowCellX, shadowCellY, shadowCellZ);

        public IntVec3 FieldCell => new IntVec3(fieldCellX, fieldCellY, fieldCellZ);

        public void SetShadowCell(IntVec3 cell)
        {
            shadowCellX = cell.x;
            shadowCellY = cell.y;
            shadowCellZ = cell.z;
        }

        public void SetFieldCell(IntVec3 cell)
        {
            fieldCellX = cell.x;
            fieldCellY = cell.y;
            fieldCellZ = cell.z;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref hasShadow, "hasShadow", false);
            Scribe_Values.Look(ref shadowMapId, "shadowMapId", -1);
            Scribe_Values.Look(ref shadowCellX, "shadowCellX", 0);
            Scribe_Values.Look(ref shadowCellY, "shadowCellY", 0);
            Scribe_Values.Look(ref shadowCellZ, "shadowCellZ", 0);
            Scribe_Values.Look(ref shadowExpireTick, "shadowExpireTick", 0);
            Scribe_Values.Look(ref nextShadowFxTick, "nextShadowFxTick", 0);
            Scribe_Values.Look(ref shadowFlickerOn, "shadowFlickerOn", false);
            Scribe_Values.Look(ref fieldActive, "fieldActive", false);
            Scribe_Values.Look(ref fieldMapId, "fieldMapId", -1);
            Scribe_Values.Look(ref fieldCellX, "fieldCellX", 0);
            Scribe_Values.Look(ref fieldCellY, "fieldCellY", 0);
            Scribe_Values.Look(ref fieldCellZ, "fieldCellZ", 0);
            Scribe_Values.Look(ref fieldExpireTick, "fieldExpireTick", 0);
            Scribe_Values.Look(ref nextFieldFxTick, "nextFieldFxTick", 0);
            Scribe_Values.Look(ref fieldStunGranted, "fieldStunGranted", false);
            Scribe_Values.Look(ref fieldStunPriorExpireTick, "fieldStunPriorExpireTick", 0);
        }
    }

    /// <summary>
    /// 「影武者」的运行时状态管理器。不继承 Tick，由统一 Tick 调度器驱动（15 tick 一次）：
    /// 清理过期 / 离图 / 死亡 / 被替换的虚影，维持力场，并负责虚影最后 10 秒的闪烁与力场光环。
    /// </summary>
    public class GameComponent_QING_YWZManager : GameComponent
    {
        internal const int ShadowDurationTicks = 3600;
        internal const int FieldDurationTicks = 300;
        internal const int FlickerWindowTicks = 600;
        internal const int TickInterval = 15;
        private const int FieldFxIntervalTicks = 30;

        private Dictionary<Pawn, YWZShadowData> states = new Dictionary<Pawn, YWZShadowData>();
        private List<Pawn> keysWorkingList = new List<Pawn>();
        private List<YWZShadowData> valuesWorkingList = new List<YWZShadowData>();
        private readonly List<Pawn> removeBuffer = new List<Pawn>();

        private static readonly HarmonyLib.AccessTools.FieldRef<StunHandler, int> StunTicksLeftRef =
            HarmonyLib.AccessTools.FieldRefAccess<StunHandler, int>("stunTicksLeft");

        public GameComponent_QING_YWZManager()
        {
        }

        // 1.7 的 GameComponent 基类不再暴露 game 字段，也不接收带参构造；
        // 自举方式与 CLPT 管理器一致：查不到就 new 后塞进 game.components。
        public GameComponent_QING_YWZManager(Game game) : this()
        {
        }

        public static GameComponent_QING_YWZManager Instance
        {
            get
            {
                Game game = Current.Game;
                if (game == null) return null;
                GameComponent_QING_YWZManager comp = game.GetComponent<GameComponent_QING_YWZManager>();
                if (comp == null)
                {
                    comp = new GameComponent_QING_YWZManager(game);
                    game.components.Add(comp);
                }
                return comp;
            }
        }

        public YWZShadowData GetState(Pawn pawn)
        {
            if (pawn == null || states == null) return null;
            states.TryGetValue(pawn, out YWZShadowData data);
            return data;
        }

        internal static GameComponent_QING_YWZManager Existing =>
            Current.Game?.GetComponent<GameComponent_QING_YWZManager>();

        internal void NotifyPositionChanged(Pawn pawn)
        {
            if (GetState(pawn) is not { fieldActive: true } data || pawn.Position == data.FieldCell) return;
            BreakField(data, pawn.Map, pawn);
        }

        internal void NotifyDespawned(Pawn pawn)
        {
            if (GetState(pawn) is { fieldActive: true } data)
                BreakField(data, null, pawn);
        }

        internal void NotifyExternalStun(StunHandler stunner, int ticks)
        {
            if (stunner.parent is not Pawn pawn || !ReferenceEquals(stunner, pawn.stances?.stunner)) return;
            if (GetState(pawn) is not { fieldActive: true, fieldStunGranted: true } data) return;

            int expireTick = GenTicks.TicksGame + System.Math.Min(ticks, stunner.StunTicksLeft);
            data.fieldStunPriorExpireTick = System.Math.Max(data.fieldStunPriorExpireTick, expireTick);
        }

        public YWZShadowData GetOrCreateState(Pawn pawn)
        {
            if (pawn == null) return null;
            states ??= new Dictionary<Pawn, YWZShadowData>();
            if (!states.TryGetValue(pawn, out YWZShadowData data) || data == null)
            {
                data = new YWZShadowData();
                states[pawn] = data;
            }
            return data;
        }

        /// <summary>调度器入口：不持有实例引用，场景切换后自动重新归属当前 Game。</summary>
        public static void DoTick()
        {
            Instance?.TickAll(GenTicks.TicksGame);
        }

        /// <summary>跳跃落地时调用：抹掉旧虚影，在起跳格留下新的 60 秒虚影。</summary>
        public void NotifyJumpLanded(Pawn pawn, IntVec3 origin, int now)
        {
            if (pawn == null || !pawn.Spawned || pawn.Map == null) return;
            if (!origin.InBounds(pawn.Map)) return;

            YWZShadowData data = GetOrCreateState(pawn);
            if (data == null) return;

            if (data.fieldActive)
            {
                BreakField(data, pawn.Map, pawn);
            }

            if (data.hasShadow && data.shadowMapId == pawn.Map.uniqueID)
            {
                YWZVisuals.PlayShadowDissipate(pawn.Map, data.ShadowCell);
            }

            data.hasShadow = true;
            data.shadowMapId = pawn.Map.uniqueID;
            data.SetShadowCell(origin);
            data.shadowExpireTick = now + ShadowDurationTicks;
            data.nextShadowFxTick = now + TickInterval;
            data.shadowFlickerOn = false;
            YWZVisuals.PlayShadowMarked(pawn.Map, origin);
            MapComponent_QING_YWZCountdownDrawer.GetOrCreate(pawn.Map);
        }

        /// <summary>
        /// 力场被提前打破（离开落点/受击判定发现位置已变）时调用。
        /// 收回力场贡献的眩晕时长，保留其他来源以及原版眩晕的显示和 EMP 状态。
        /// </summary>
        public void BreakField(YWZShadowData data, Map map, Pawn pawn = null)
        {
            if (data == null || !data.fieldActive) return;
            data.fieldActive = false;
            if (data.fieldStunGranted && pawn != null && !pawn.Dead)
            {
                StunHandler stunner = pawn.stances?.stunner;
                if (stunner != null)
                {
                    int now = GenTicks.TicksGame;
                    int fieldRemaining = System.Math.Max(0, data.fieldExpireTick - now);
                    int otherRemaining = System.Math.Max(0, data.fieldStunPriorExpireTick - now);
                    // 旧存档可能有未记录来源的延长。允许角色 Tick 与力场时钟有一刻的先后差。
                    if (stunner.StunTicksLeft <= fieldRemaining + 1)
                        StunTicksLeftRef(stunner) = System.Math.Min(stunner.StunTicksLeft, otherRemaining);
                }
            }
            data.fieldStunGranted = false;
            data.fieldStunPriorExpireTick = 0;
            if (map != null && map.uniqueID == data.fieldMapId)
            {
                YWZVisuals.PlayFieldBreak(map, data.FieldCell);
            }
        }

        /// <summary>给当前地图的倒计时绘制器提供只读快照：虚影格与静置力场格各自的剩余 tick。</summary>
        internal void CollectCountdowns(Map map, int now, List<YWZCountdownEntry> buffer)
        {
            if (map == null || buffer == null || states == null || states.Count == 0) return;
            foreach (KeyValuePair<Pawn, YWZShadowData> pair in states)
            {
                Pawn pawn = pair.Key;
                YWZShadowData data = pair.Value;
                if (pawn == null || data == null || pawn.Dead || !pawn.Spawned || pawn.Map != map) continue;
                if (!YWZUtility.HasTrait(pawn)) continue;

                if (data.hasShadow && data.shadowMapId == map.uniqueID && now < data.shadowExpireTick)
                {
                    buffer.Add(new YWZCountdownEntry
                    {
                        Cell = data.ShadowCell,
                        RemainingTicks = data.shadowExpireTick - now,
                        Kind = YWZCountdownKind.Shadow
                    });
                }
                if (data.fieldActive && data.fieldMapId == map.uniqueID && pawn.Position == data.FieldCell
                    && now < data.fieldExpireTick)
                {
                    buffer.Add(new YWZCountdownEntry
                    {
                        Cell = data.FieldCell,
                        RemainingTicks = data.fieldExpireTick - now,
                        Kind = YWZCountdownKind.Field
                    });
                }
            }
        }

        private void TickAll(int now)
        {
            if (states == null) states = new Dictionary<Pawn, YWZShadowData>();
            if (states.Count == 0) return;

            removeBuffer.Clear();
            foreach (KeyValuePair<Pawn, YWZShadowData> pair in states)
            {
                Pawn pawn = pair.Key;
                YWZShadowData data = pair.Value;
                if (pawn == null || data == null)
                {
                    removeBuffer.Add(pawn);
                    continue;
                }

                bool hasTrait = YWZUtility.HasTrait(pawn);
                bool spawned = pawn.Spawned && pawn.Map != null;

                if (data.fieldActive)
                {
                    Map fieldMap = spawned && pawn.Map.uniqueID == data.fieldMapId ? pawn.Map : null;
                    bool fieldConditionsMet = hasTrait && !pawn.Dead && fieldMap != null
                        && pawn.Position == data.FieldCell;
                    if (!fieldConditionsMet)
                    {
                        BreakField(data, fieldMap, pawn);
                    }
                    else if (now >= data.fieldExpireTick)
                    {
                        // 站满 5 秒：不播放碎裂特效，停止续播让最后一层光环自然淡出。
                        data.fieldActive = false;
                        data.fieldStunGranted = false;
                        data.fieldStunPriorExpireTick = 0;
                    }
                    else
                    {
                        MapComponent_QING_YWZCountdownDrawer.GetOrCreate(fieldMap);
                        if (now >= data.nextFieldFxTick)
                        {
                            YWZVisuals.SpawnFieldAura(fieldMap, data.FieldCell);
                            data.nextFieldFxTick = now + FieldFxIntervalTicks;
                        }
                    }
                }

                if (data.hasShadow)
                {
                    Map shadowMap = spawned && pawn.Map.uniqueID == data.shadowMapId ? pawn.Map : null;
                    bool shadowValid = hasTrait && !pawn.Dead && shadowMap != null
                        && now < data.shadowExpireTick;
                    if (!shadowValid)
                    {
                        if (shadowMap != null)
                        {
                            YWZVisuals.PlayShadowDissipate(shadowMap, data.ShadowCell);
                        }
                        data.hasShadow = false;
                    }
                    else
                    {
                        MapComponent_QING_YWZCountdownDrawer.GetOrCreate(shadowMap);
                        if (now >= data.nextShadowFxTick)
                        {
                            bool flickering = now >= data.shadowExpireTick - FlickerWindowTicks;
                            if (flickering)
                            {
                                data.shadowFlickerOn = !data.shadowFlickerOn;
                                if (data.shadowFlickerOn)
                                {
                                    YWZVisuals.SpawnShadowPulse(shadowMap, data.ShadowCell, true);
                                }
                            }
                            else
                            {
                                YWZVisuals.SpawnShadowPulse(shadowMap, data.ShadowCell, false);
                            }
                            data.nextShadowFxTick = now + TickInterval;
                        }
                    }
                }

                if (!data.fieldActive && !data.hasShadow)
                {
                    removeBuffer.Add(pawn);
                }
            }

            for (int i = 0; i < removeBuffer.Count; i++)
            {
                states.Remove(removeBuffer[i]);
            }
            removeBuffer.Clear();
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            states ??= new Dictionary<Pawn, YWZShadowData>();
            removeBuffer.Clear();
            foreach (KeyValuePair<Pawn, YWZShadowData> pair in states)
            {
                if (pair.Key == null || pair.Value == null) removeBuffer.Add(pair.Key);
            }
            for (int i = 0; i < removeBuffer.Count; i++)
            {
                states.Remove(removeBuffer[i]);
            }
            removeBuffer.Clear();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref states, "QING_YWZStates",
                LookMode.Reference, LookMode.Deep,
                ref keysWorkingList, ref valuesWorkingList);
            states ??= new Dictionary<Pawn, YWZShadowData>();
        }
    }
}

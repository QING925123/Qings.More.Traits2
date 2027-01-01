using HarmonyLib;
using RimWorld;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 护盾渲染补丁：在地图动态绘制结束后仅遍历已登记持盾者
    /// </summary>
    [StaticConstructorOnStartup]
    [HarmonyPatch(typeof(DynamicDrawManager), nameof(DynamicDrawManager.DrawDynamicThings))]
    [QingPatchOwner("Shield")]
    internal static class ShieldRendererPatch
    {
        /// <summary>
        /// 护盾材质缓存（Key = 贴图路径）
        ///
        /// 三条设计约束（勿随手改）：
        ///   1. 键是贴图路径，数量 = 护盾贴图种类数，天然有限，不会无界增长；
        ///   2. 材质来自 MaterialPool.MatFrom —— 那是**原版对象池**，同一路径的材质
        ///      可能被原版其它绘制代码共用，所以绝不能在这里 Destroy，
        ///      销毁池中材质会让其它使用者的贴图变粉 / 报错；
        ///   3. 因此它不接入缓存注册中心清理：它是纯资源索引、不持有游戏状态，
        ///      跨存档复用同一份池材质正是 MaterialPool 的设计意图。
        /// </summary>
        private static readonly Dictionary<string, Material[]> ShieldMaterials = [];

        // 连续绘制同贴图时跳过字符串散列。只缓存档位数组，仍按当前能量选档并检查材质有效性。
        private static string lastPath;
        private static Material[] lastLevels;

        /// <summary>护盾渲染距离阈值（平方）</summary>
        private const float RenderDistanceSquared = 2500f;

        /// <summary>动画参数上次计算的游戏刻（同刻只算一次，N 个护盾共享）</summary>
        private static int lastAnimationTick = -1;

        /// <summary>缓存的动画参数</summary>
        private static float cachedPulse;
        private static Quaternion cachedRotation;

        [HarmonyPostfix]
        public static void Postfix(Map ___map)
        {
            using var gate = PerfMonitor.Measure(PerfModule.ShieldGate);
            if (!DebugViewSettings.drawThingsDynamic || ___map == null || ___map.Disposed) return;
            if (!ShieldRenderCache.HasRegisteredShields)
            {
                if (PerfMonitor.Enabled) PerfMonitor.Add(PerfCounter.ShieldMapSkipped);
                return;
            }
            CrystalFx.Begin();
            DrawMap(___map);
            CrystalFx.End();
        }

        private static void DrawMap(Map map)
        {
            int tick = GenTicks.TicksGame;
            var state = ShieldRenderCache.ForMap(map, tick);
            if (state == null || state.Owners.Count == 0)
            {
                PerfMonitor.Add(PerfCounter.ShieldMapSkipped);
                return;
            }

            bool reuse = state.VisibleTick == tick && !Find.TickManager.Paused;
            if (reuse) PerfMonitor.Add(PerfCounter.ShieldReuse);

            if (state.Single != null)
            {
                DrawSingle(map, state, tick, reuse);
                return;
            }

            DrawMany(map, state, tick, reuse);
        }

        private static void DrawMany(Map map, ShieldRenderCache.MapState state, int tick, bool reuse)
        {
            // 刚完成筛选且只有一名可见持有者时，复用本次取得的组件属性，不跨帧持有角色。
            HediffCompProperties_Shield singleProps = null;
            var single = reuse ? null : VisibleFor(map, state, tick, out singleProps);
            var items = state.Items;
            if (items.Count == 0) return;
            var view = ViewRect(map);
            Vector3? cameraPosition = null;
            if (single != null)
            {
                if (TryPosition(map, single.pawn, view, ref cameraPosition, out var pos))
                    Render(single, singleProps, pos, tick);
                return;
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (!items[i].TryGetTarget(out var shield)) { PerfMonitor.Add(PerfCounter.ShieldMiss); continue; }
                var pawn = shield.pawn;
                if (pawn is not { Spawned: true, Dead: false } || pawn.Map != map) continue;
                if (!(shield.Energy > 0f) || shield.IsShieldInCooldown) continue;
                if (TryPosition(map, pawn, view, ref cameraPosition, out var pos))
                    Render(shield, shield.Props, pos, tick);
            }
        }

        // 单持有者不经过字典枚举和中间列表，和多持有者保持相同的失效时机。
        private static void DrawSingle(Map map, ShieldRenderCache.MapState state, int tick, bool reuse)
        {
            if (reuse)
            {
                if (!state.SingleVisible) return;
            }
            else
            {
                // 与多持有者清空 Items 一致。失效、死亡、离图也要记录本刻的空结果。
                state.SingleVisible = false;
                state.VisibleTick = tick;
            }
            if (!state.Single.TryGetTarget(out var shield)) { PerfMonitor.Add(PerfCounter.ShieldMiss); return; }
            var owner = shield.pawn;
            if (owner is not { Spawned: true, Dead: false } || owner.Map != map) return;
            HediffCompProperties_Shield props = null;
            if (!reuse)
            {
                using var eligibility = PerfMonitor.Measure(PerfModule.ShieldEligibility);
                props = shield.Props;
                if (!Eligible(owner, shield, props)) return;
                state.SingleVisible = true;
            }
            else if (!(shield.Energy > 0f) || shield.IsShieldInCooldown) return;

            var rect = ViewRect(map);
            Vector3? camera = null;
            if (TryPosition(map, owner, rect, ref camera, out var pos))
                Render(shield, reuse ? shield.Props : props, pos, tick);
        }

        private static CellRect ViewRect(Map map)
        {
            var view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
            if (WorldComponent_GravshipController.GravshipRenderInProgess)
                view = view.Encapsulate(WorldComponent_GravshipController.GravshipRenderBounds);
            view.ClipInsideMap(map);
            return view;
        }

        // 位置、相机、雾区、积雪和心理隐形随帧变化，不进入显示资格缓存。
        private static bool TryPosition(Map map, Pawn pawn, CellRect view, ref Vector3? camera, out Vector3 pos)
        {
            pos = default;
            var def = pawn.def;
            if (!def.drawOffscreen && !view.Overlaps(pawn.OccupiedDrawRect()))
            {
                PerfMonitor.Add(PerfCounter.ShieldOffView);
                return false;
            }
            camera ??= Find.Camera.transform.position;
            if ((pawn.Position.ToVector3() - camera.Value).MagnitudeHorizontalSquared() > RenderDistanceSquared)
            {
                PerfMonitor.Add(PerfCounter.ShieldFar);
                return false;
            }
            pos = pawn.DrawPos;
            var cell = pos.ToIntVec3();
            if (!cell.InBounds(map) || (!def.seeThroughFog && cell.Fogged(map)) ||
                (def.hideAtSnowOrSandDepth < 1f && map.snowGrid.GetDepth(cell) > def.hideAtSnowOrSandDepth))
            {
                PerfMonitor.Add(PerfCounter.ShieldOccluded);
                return false;
            }
            if (!pawn.IsPsychologicallyInvisible()) return true;
            PerfMonitor.Add(PerfCounter.ShieldInvisible);
            return false;
        }

        private static Hediff_Shield VisibleFor(Map map, ShieldRenderCache.MapState state, int tick,
            out HediffCompProperties_Shield singleProps)
        {
            using var eligibility = PerfMonitor.Measure(PerfModule.ShieldEligibility);
            state.Items.Clear();
            var candidates = state.Candidates;
            Hediff_Shield last = null;
            singleProps = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                var weak = candidates[i];
                if (!weak.TryGetTarget(out var shield) || shield.pawn is not { Spawned: true, Dead: false } owner || owner.Map != map) continue;
                var props = shield.Props;
                if (!Eligible(owner, shield, props)) continue;
                state.Items.Add(weak);
                last = shield;
                singleProps = props;
            }
            state.VisibleTick = tick;
            return state.Items.Count == 1 ? last : null;
        }

        private static bool Eligible(Pawn pawn, Hediff_Shield shield, HediffCompProperties_Shield props)
        {
            if (TraitSilence.Suppresses(shield) || !ShouldShowShieldBubble(pawn, props))
                PerfMonitor.Add(PerfCounter.ShieldHidden);
            else if (!(shield.Energy > 0f)) PerfMonitor.Add(PerfCounter.ShieldDepleted);
            else if (shield.IsShieldInCooldown) PerfMonitor.Add(PerfCounter.ShieldCooling);
            else return true;
            return false;
        }

        private static bool MissingRelation(Faction faction, Faction player) =>
            faction != null && faction != player && faction.RelationWith(player, allowNull: true) == null;

        private static bool ShouldShowShieldBubble(Pawn pawn, HediffCompProperties_Shield props)
        {
            if (props?.showOnlyWhenDrafted != true || pawn.Drafted) return true;
            var player = Faction.OfPlayer;
            if (player == null) return false;
            // 关系尚未建立时原版会记录错误并返回中立关系。避免每帧触发错误，
            // 正常阵营、囚犯、精神状态等仍交给原版的角色敌对判断。
            if (MissingRelation(pawn.HostFaction, player) || MissingRelation(pawn.Faction, player))
                return pawn.MentalState?.ForceHostileTo(player) == true;
            return pawn.HostileTo(player);
        }

        /// <summary>
        /// 更新动画参数：按游戏刻计算，同一刻内无论有多少个护盾只算一次三角函数
        /// </summary>
        private static void UpdateAnimationParameters(int tick)
        {
            if (tick == lastAnimationTick)
            {
                return;
            }
            lastAnimationTick = tick;
            float time = tick * 0.005f; // 降低动画速度
            cachedPulse = 1f + Mathf.Sin(time) * 0.08f; // 减小脉动幅度
            cachedRotation = Quaternion.Euler(0f, time * 3f, 0f); // 降低旋转速度
        }

        private static void Render(Hediff_Shield shield, HediffCompProperties_Shield props, Vector3 drawLoc, int tick)
        {
            using var sample = PerfMonitor.Measure(PerfModule.ShieldRender);
            if (props == null || string.IsNullOrEmpty(props.shieldGraphicPath))
            {
                PerfMonitor.Add(PerfCounter.ShieldGraphic);
                return;
            }

            // 获取或创建护盾材质
            float energyPercentage;
            using (PerfMonitor.Measure(PerfModule.ShieldEnergy))
                energyPercentage = shield.RenderEnergyPercentage(props, tick);
            if (props.useCrystalShader && CrystalFx.TryQueue(shield, drawLoc, tick, energyPercentage, props.shieldGraphicPath))
                return;
            RenderOriginal(props.shieldGraphicPath, drawLoc, tick, energyPercentage);
        }

        internal static void RenderOriginal(string path, Vector3 drawLoc, int tick, float energyPercentage)
        {
            Material shieldMat;
            using (PerfMonitor.Measure(PerfModule.ShieldMaterial))
                shieldMat = GetShieldMaterial(path, energyPercentage);
            if (shieldMat == null)
            {
                PerfMonitor.Add(PerfCounter.ShieldGraphic);
                return;
            }

            // 更新动画参数（按需更新）
            UpdateAnimationParameters(tick);

            // 计算护盾泡泡的位置
            Vector3 position = drawLoc + new Vector3(0f, 0.2f, 0f);

            // 根据护盾值计算缩放比例


            // 使用缓存的动画参数
            float scale = (1.2f + energyPercentage * 0.3f) * cachedPulse;
            Quaternion quaternion = cachedRotation;

            using var submit = PerfMonitor.Measure(PerfModule.ShieldSubmit);
            Matrix4x4 matrix = Matrix4x4.TRS(position, quaternion, new Vector3(scale, 1f, scale));
            Graphics.DrawMesh(MeshPool.plane10, matrix, shieldMat, 0);
            PerfMonitor.Add(PerfCounter.ShieldDraw);
        }

        // 每路径按需获得最多 16 个透明度档位，避免反复修改原版共享材质。
        private static Material GetShieldMaterial(string path, float energy)
        {
            var levels = lastLevels;
            if (!ReferenceEquals(lastPath, path))
            {
                if (!ShieldMaterials.TryGetValue(path, out levels))
                    ShieldMaterials[path] = levels = new Material[16];
                lastPath = path;
                lastLevels = levels;
            }
            int level = Mathf.RoundToInt(Mathf.Clamp01(energy) * 15f);
            if (levels[level] == null)
                levels[level] = MaterialPool.MatFrom(path, ShaderDatabase.TransparentPostLight,
                    new Color(1f, 1f, 1f, 0.6f + level * 0.02f));
            return levels[level];
        }
    }

    // 只索引已登记的护盾，按地图和角色引用隔离，不扫描无盾角色的健康列表。
    internal static class ShieldRenderCache
    {
        // 不持有跨存档的强引用。增删、读档和进出地图立即使地图结论失效。
        private static readonly List<System.WeakReference<Hediff_Shield>> registered = [];
        private static readonly ConditionalWeakTable<Map, MapState> maps = new();
        // 仅保留弱地图引用；MapState 内也是护盾弱引用。
        private static System.WeakReference<Map> lastMap;
        private static MapState lastState;
        private static int revision;
        internal sealed class MapState
        {
            internal HashSet<Pawn> Members;
            internal int VisibleTick = -1;
            internal System.WeakReference<Hediff_Shield> Single;
            internal bool SingleVisible;
            internal readonly List<System.WeakReference<Hediff_Shield>> Items = [];
            internal readonly List<System.WeakReference<Hediff_Shield>> Candidates = [];
            internal int Revision = -1;
            internal int Tick = -1;
            internal readonly Dictionary<int, System.WeakReference<Hediff_Shield>> Owners = new();
        }

        // Thing.Map 通过当前游戏的地图序号解析，旧档里的角色也可能解析到同序号的新地图。
        // 切档时先丢弃旧登记，再接受新档 PostLoadInit 注册。不能等 GC 回收旧角色。
        private static System.WeakReference<Game> registeredGame;
        private static bool EnsureGame()
        {
            Game game = Current.Game;
            if (game == null) return false;
            if (registeredGame != null && registeredGame.TryGetTarget(out var prior) && ReferenceEquals(prior, game))
                return true;

            registered.Clear();
            maps.Clear();
            lastMap = null;
            lastState = null;
            revision++;
            if (registeredGame == null) registeredGame = new System.WeakReference<Game>(game);
            else registeredGame.SetTarget(game);
            return true;
        }

        internal static bool HasRegisteredShields => registered.Count != 0;
        internal static void RosterChanged() => revision++;

        internal static void Track(Hediff_Shield shield, bool added)
        {
            if (!EnsureGame()) return;
            revision++;
            for (int i = registered.Count - 1; i >= 0; i--)
            {
                if (!registered[i].TryGetTarget(out var old) || ReferenceEquals(old, shield))
                    registered.RemoveAt(i);
            }
            if (added) registered.Add(new System.WeakReference<Hediff_Shield>(shield));
        }

        // 仅在名单变更或周期重建时检查，不在逐帧绘制中遍历全图角色。
        private static bool IsMember(IReadOnlyList<Pawn> spawned, Pawn owner)
        {
            for (int i = 0; i < spawned.Count; i++)
                if (ReferenceEquals(spawned[i], owner)) return true;
            return false;
        }

        internal static MapState ForMap(Map map, int tick)
        {
            if (map == null || !EnsureGame() || registered.Count == 0) return null;
            var state = lastState;
            if (lastMap == null || !lastMap.TryGetTarget(out var previous) || !ReferenceEquals(previous, map))
            {
                state = maps.GetValue(map, static _ => new MapState());
                if (lastMap == null) lastMap = new System.WeakReference<Map>(map);
                else lastMap.SetTarget(map);
                lastState = state;
            }
            if (state.Revision != revision || (uint)(tick - state.Tick) >= 60u)
            {
                var spawned = map.mapPawns?.AllPawnsSpawned;
                if (spawned == null) return null;
                state.VisibleTick = -1;
                state.Items.Clear();
                state.Owners.Clear();
                // 小地图或本图盾主很少时直接查找。只按本图有效候选计数，避免其他地图触发建表。
                HashSet<Pawn> members = null;
                int candidates = 0;
                try
                {
                    for (int i = registered.Count - 1; i >= 0; i--)
                    {
                        var weak = registered[i];
                        if (!weak.TryGetTarget(out var shield))
                        {
                            registered.RemoveAt(i);
                            continue;
                        }
                        if (shield.pawn is not { Spawned: true, Dead: false } owner || owner.Map != map)
                            continue;

                        if (spawned.Count >= 32 && ++candidates == 5)
                        {
                            members = state.Members ??= new HashSet<Pawn>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
                            for (int j = 0; j < spawned.Count; j++)
                                members.Add(spawned[j]);
                        }
                        if (members != null ? members.Contains(owner) : IsMember(spawned, owner))
                            state.Owners[owner.thingIDNumber] = weak;
                    }
                }
                finally
                {
                    // 复用容量，跨帧只保留弱引用。
                    members?.Clear();
                }
                // 只在名单变更时展开字典。保留去重后的原顺序，日常筛选不再扫描字典空槽。
                state.Candidates.Clear();
                state.Single = null;
                if (state.Owners.Count == 1)
                {
                    foreach (var pair in state.Owners) state.Single = pair.Value;
                }
                else
                {
                    foreach (var pair in state.Owners) state.Candidates.Add(pair.Value);
                }
                state.SingleVisible = false;
                state.Revision = revision;
                state.Tick = tick;
            }
            return state;
        }
    }
}

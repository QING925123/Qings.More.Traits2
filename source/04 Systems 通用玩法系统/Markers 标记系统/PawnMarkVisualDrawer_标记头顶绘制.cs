using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 手动星标与特性标记共用一行。手动星标独立于特性开关及阵营过滤。
    /// </summary>
    [StaticConstructorOnStartup]
    public class PawnMarkVisualDrawer(Map map) : MapComponent(map)
    {
        #region 绘制参数

        /// <summary>标记图标边长（屏幕像素）。图标源文件是 512×512，等比缩放到这个小方块内绘制</summary>
        private const float MarkSize = 22f;

        /// <summary>标记图标相对姓名标签基线的垂直偏移（负值向上）</summary>
        private const float MarkOffsetY = -26f;

        /// <summary>离屏剔除的边界余量（像素），防止图标刚好压在屏幕边缘时被误剔除</summary>
        private const float ScreenCullMargin = 32f;

        /// <summary>脉冲周期（秒）</summary>
        private const float PulsePeriodSeconds = 1.6f;

        /// <summary>脉冲最低不透明度，保证不闪到看不清</summary>
        private const float PulseMinAlpha = 0.55f;

        /// <summary>错误日志节流间隔（真实秒），避免绘制栈异常刷屏</summary>
        private const float ErrorLogThrottleSeconds = 5f;

        /// <summary>
        /// 标记星形图标。
        /// 用 [StaticConstructorOnStartup] 在主线程静态加载，避免在 OnGUI 里反复走 ContentFinder 的路径解析。
        /// 第二个参数传 false：纹理缺失时返回 null 而不是抛异常，绘制端会退化为不显示（不会红字刷屏）。
        /// </summary>
        private static readonly Texture2D StarIcon = ContentFinder<Texture2D>.Get("UI/Icons/Star", false);

        /// <summary>上次记录错误的时间（真实秒），仅该字段可写</summary>
        private static float lastErrorLogTime = -100f;

        /// <summary>复用的查询缓冲，避免每帧分配 List</summary>
        private readonly List<Pawn> markBuffer = [];

        private readonly TraitMarkerRegistry.Candidates candidates = new();
        private readonly List<TraitMarkerRegistry.Marker> visible = [];

        #endregion

        #region 每帧绘制

        /// <summary>
        /// 每帧绘制入口 —— 必须走 MapComponentOnGUI，**不能用 MapComponentUpdate**。
        ///
        /// 实测教训（原版源码依据）：
        /// - `MapComponentUpdate()` 由 `Root_Play.Update()` → `Game.UpdatePlay()` → `Map.MapUpdate()`
        ///   调用，处于 **Update 阶段**，此时调用 `GUI.DrawTexture` 会直接抛
        ///   `ArgumentException: You can only call GUI functions from inside OnGUI.`；
        /// - `MapComponentOnGUI()` 由 `MapInterface.OnGUI()` → `MapComponentUtility.MapComponentOnGUI(Find.CurrentMap)`
        ///   调用（Source/RimWorld/MapInterface.cs:39、Source/Verse/MapComponentUtility.cs:40），
        ///   处于真正的 OnGUI 阶段，且原版已把它限定在 Find.CurrentMap 上。
        ///
        /// 因此本类只重写 MapComponentOnGUI；MapComponentUpdate 保持基类空实现不再占用。
        /// 整体包 try/catch —— 本方法运行在 GUI 绘制栈内，任何异常逃逸都会让 IMGUI 状态失衡并逐帧刷屏。
        /// </summary>
        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();

            // 只在当前查看的地图上绘制（原版只在 CurrentMap 上回调，这里再确认一次，防其它调用路径）
            if (map == null || map != Find.CurrentMap)
            {
                return;
            }

            // 非游戏进行中（读档过渡、剧本编辑等）不绘制
            if (Current.ProgramState != ProgramState.Playing || Find.Camera == null)
            {
                return;
            }

            if (Event.current.type != EventType.Repaint) return;
            var manager = GameComponent_PawnMark.Get();
            var settings = Qing_Mod.Settings;
            bool automatic = settings?.ShowTraitMarkers == true && TraitMarkerRegistry.Entries.Count > 0;
            if (!automatic && (manager == null || manager.Count == 0)) return;

            try
            {
                float now = Time.realtimeSinceStartup;
                var holders = automatic ? candidates.Get(map, now) : null;
                int manualCount = manager?.GetAll(markBuffer) ?? 0;
                if (manualCount == 0 && (holders == null || holders.Count == 0)) return;

                float pulse = Mathf.Lerp(PulseMinAlpha, 1f,
                    (Mathf.Sin(now * Mathf.PI * 2f / PulsePeriodSeconds) + 1f) * 0.5f);
                for (int i = 0; i < manualCount; i++)
                    DrawRow(markBuffer[i], true, automatic ? settings : null, pulse);
                if (holders != null)
                    foreach (var pawn in holders)
                        if (manualCount == 0 || !manager.IsMarked(pawn))
                            DrawRow(pawn, false, settings, pulse);
            }
            catch (System.Exception ex)
            {
                // 绘制栈兜底：节流记录，绝不把异常抛回 Unity 的 GUI 循环
                if (Time.realtimeSinceStartup - lastErrorLogTime >= ErrorLogThrottleSeconds)
                {
                    lastErrorLogTime = Time.realtimeSinceStartup;
                    LogUtil.Error($"角色标记绘制异常已拦截：{ex}");
                }
            }
        }

        private void DrawRow(Pawn pawn, bool manual, Qing_ModSettings settings, float pulse)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned || pawn.Map != map ||
                map.fogGrid.IsFogged(pawn.Position) || pawn.IsHiddenFromPlayer()) return;

            Vector2 pos = GenMapUI.LabelDrawPosFor(pawn, -0.4f);
            if (pos.x < -ScreenCullMargin || pos.x > UI.screenWidth + ScreenCullMargin ||
                pos.y < -ScreenCullMargin || pos.y > UI.screenHeight + ScreenCullMargin) return;

            visible.Clear();
            if (settings != null && pawn.story?.traits is { } traits &&
                (IsPlayerSide(pawn) ? settings.MarkPlayerPawns :
                    pawn.HostileTo(Faction.OfPlayer) ? settings.MarkHostiles : settings.MarkNeutrals))
            {
                TraitMarkerRegistry.Collect(traits, settings, visible);
            }

            const float gap = 2f;
            bool star = manual && StarIcon != null;
            if (!star && visible.Count == 0) return;
            float size = settings?.TraitMarkerSize ?? MarkSize;
            float width = (star ? MarkSize + gap : 0f) + visible.Count * (size + gap) - gap;
            float x = pos.x - width / 2f;
            float bottom = pos.y + MarkOffsetY + MarkSize;
            Color previous = GUI.color;
            try
            {
                if (star)
                {
                    GUI.color = new Color(1f, 1f, 1f, pulse);
                    GUI.DrawTexture(new Rect(x, bottom - MarkSize, MarkSize, MarkSize), StarIcon);
                    x += MarkSize + gap;
                }
                foreach (var entry in visible)
                {
                    GUI.color = new Color(1f, 1f, 1f, entry.Rule.pulse ? pulse : 1f);
                    entry.Icon.Draw(new Rect(x, bottom - size, size, size));
                    x += size + gap;
                }
            }
            finally
            {
                GUI.color = previous;
            }
        }

        /// <summary>
        /// 是否属于「玩家一侧」：殖民者 / 奴隶 / 囚犯 / 玩家派系角色。
        /// 仅特性标记按阵营过滤。
        /// Faction.OfPlayer 在部分场景（观战、剧本编辑）可能为 null，此处已做防御。
        /// </summary>
        private static bool IsPlayerSide(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            if (pawn.IsFreeColonist || pawn.IsSlaveOfColony || pawn.IsPrisonerOfColony)
            {
                return true;
            }

            Faction playerFaction = Faction.OfPlayer;
            return playerFaction != null && pawn.Faction == playerFaction;
        }

        #endregion

        #region 获取入口

        /// <summary>
        /// 获取或创建地图上的绘制组件。
        /// 地图初始化时由 Map.FillComponents 自动创建，
        /// 保留本方法便于其它入口复用同一套「取不到就建」的逻辑。
        /// </summary>
        public static PawnMarkVisualDrawer GetOrCreate(Map targetMap)
        {
            if (targetMap == null)
            {
                return null;
            }

            PawnMarkVisualDrawer drawer = targetMap.GetComponent<PawnMarkVisualDrawer>();
            if (drawer == null)
            {
                drawer = new PawnMarkVisualDrawer(targetMap);
                targetMap.components.Add(drawer);
            }

            return drawer;
        }

        #endregion
    }
}

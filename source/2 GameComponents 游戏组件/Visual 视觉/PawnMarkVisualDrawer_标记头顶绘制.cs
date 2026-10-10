using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 已标记角色的头顶标记绘制器（地图组件）。
    ///
    /// 设计意图：
    /// 1. 只做「已标记角色」的头顶图标，不触碰 PawnRenderer 渲染树 ——
    ///    位置一律由原版 GenMapUI.LabelDrawPosFor 换算成屏幕坐标，与姓名标签共用同一套定位逻辑，
    ///    因此不会随 1.6 渲染树变动而失效，也不会与其它模组的渲染补丁抢执行时机。
    /// 2. 图标使用本模组自带贴图 `UI/Icons/Star`（MoreTraits/Textures/UI/Icons/Star.png，512×512），
    ///    在主线程静态加载一次后复用，等比缩放到头顶绘制。
    /// 3. 阵营无关：标记是玩家的主动行为，标了谁就显示谁 —— 殖民者、访客、敌人一视同仁。
    ///    （早期版本只画玩家派系，导致「标记敌人后头顶什么都没有」，属于设计失误，已移除该过滤。）
    ///
    /// 性能约定：
    /// - 每帧遍历的是「已标记集合」（通常个位数），不遍历全图；
    /// - 仅当前地图绘制，切到其它地图立刻返回；
    /// - 离屏角色（屏幕坐标超出视野）直接跳过，不做任何绘制调用。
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

            GameComponent_PawnMark manager = GameComponent_PawnMark.Get();
            if (manager == null || manager.Count == 0)
            {
                return;
            }

            try
            {
                // 复用缓冲：GetAll 内部已自行 Clear，不产生新集合
                if (manager.GetAll(markBuffer) == 0)
                {
                    return;
                }

                // 屏幕高度用于视图外剔除；y 轴在 GenMapUI 的口径里是「从上往下」增长
                float screenHeight = UI.screenHeight;
                float screenWidth = UI.screenWidth;

                // 脉冲：用真实时间驱动，暂停时依然轻微呼吸，便于在密集人群中一眼看到
                float pulse = Mathf.Lerp(PulseMinAlpha, 1f,
                    (Mathf.Sin(Time.realtimeSinceStartup * Mathf.PI * 2f / PulsePeriodSeconds) + 1f) * 0.5f);

                for (int i = 0; i < markBuffer.Count; i++)
                {
                    Pawn pawn = markBuffer[i];

                    // 防御：缓存中的角色可能已销毁 / 已死亡 / 已离开地图
                    if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned || pawn.Map != map)
                    {
                        continue;
                    }

                    // 不再按阵营过滤：标记是玩家主动行为，标了谁就该看见谁。
                    // （早期版本在这里跳过非玩家派系，导致标记敌人后头顶不显示图标，属于设计失误。）
                    // 若日后需要区分敌我，这里读 pawn.HostileTo(Faction.OfPlayer) 去切换 DrawMarkBlock 的调色即可。

                    // 与姓名标签共用同一套定位（worldOffsetZ = -0.4 即原版标签基准位置）
                    Vector2 labelPos = GenMapUI.LabelDrawPosFor(pawn, -0.4f);

                    // 离屏剔除：视野外的角色不做任何绘制调用
                    if (labelPos.x < -ScreenCullMargin || labelPos.x > screenWidth + ScreenCullMargin
                        || labelPos.y < -ScreenCullMargin || labelPos.y > screenHeight + ScreenCullMargin)
                    {
                        continue;
                    }

                    DrawMarkBlock(labelPos, GameComponent_PawnMark.MarkColorOf(manager.GetData(pawn)?.colorIndex ?? 0), pulse);
                }
            }
            catch (System.Exception ex)
            {
                // 绘制栈兜底：节流记录，绝不把异常抛回 Unity 的 GUI 循环
                if (Time.realtimeSinceStartup - lastErrorLogTime >= ErrorLogThrottleSeconds)
                {
                    lastErrorLogTime = Time.realtimeSinceStartup;
                    LogUtil.Error($"[QING_Traits] 角色标记绘制异常已拦截：{ex}");
                }
            }
        }

        /// <summary>
        /// 绘制单个标记图标：把 Star.png 等比缩放到 MarkSize 的方块里居中绘制。
        /// 颜色只用来驱动脉冲透明度（GUI.color 的 RGB 保持白色，让贴图保持自己的配色）。
        /// </summary>
        private static void DrawMarkBlock(Vector2 labelPos, Color markColor, float alpha)
        {
            // 图标缺失（贴图未随包分发等）时静默跳过，不红字、不影响其它绘制
            if (StarIcon == null)
            {
                return;
            }

            Rect iconRect = new(
                labelPos.x - MarkSize * 0.5f,
                labelPos.y + MarkOffsetY,
                MarkSize,
                MarkSize);

            Color prevColor = GUI.color;
            try
            {
                // 贴图自带配色，这里只用 alpha 做脉冲；RGB 固定白色避免把星形染色成奇怪的颜色。
                // 若日后想按标记色染色，把下一行换成 markColor 并去掉 alpha 相乘即可。
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTexture(iconRect, StarIcon);
            }
            finally
            {
                GUI.color = prevColor;
            }
        }

        /// <summary>
        /// 是否属于「玩家一侧」：殖民者 / 奴隶 / 囚犯 / 玩家派系角色。
        /// 当前绘制逻辑已不按阵营过滤（标记谁就显示谁），此方法保留供日后「区分敌我配色」等功能复用。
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
        /// 当前实现下组件由调用方按需挂载（见 Window_TraitMonitorConsole 的 EnsureVisualDrawer），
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

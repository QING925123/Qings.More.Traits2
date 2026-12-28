using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【平滑滚动视图 · P1】
    ///
    /// 原版 Widgets.BeginScrollView 的行为是"滚一格跳一格"，生硬且没有惯性。
    /// 本类在它外面套一层：接管 ScrollWheel 事件 → 写入目标位置 → 每帧指数插值逼近。
    ///
    /// 为什么这么做可行（已核对 1.7 实现）：Widgets.BeginScrollView 内部只做
    ///   mouseOverScrollViewStack.Push / SteamDeck.HandleTouchScreenScrollViewScroll /
    ///   GUI.BeginScrollView / UnityGUIBugsFixer.Notify_BeginScrollView
    /// 它自己并不消费 ScrollWheel —— 滚轮是由内部的 GUI.BeginScrollView 处理的。
    /// 所以只要我们先 Event.current.Use() 吃掉滚轮，内部就拿不到，滚轮完全归我们调度。
    ///
    /// 使用方式：
    ///     QingUIScroll.Begin(inRect, ref scrollPositionGeneral, viewRect, ScrollIdGeneral);
    ///     ... 绘制内容 ...
    ///     QingUIScroll.End();
    /// </summary>
    internal static class QingUIScroll
    {
        /// <summary>滚轮一格的像素位移（原版约等于一个标准行高的一半，这里取 24 更跟手）</summary>
        public const float WheelStep = 24f;

        /// <summary>插值收敛速度：越大越"脆"，越小越"飘"。20 在 60fps 下手感接近原生滚轮。</summary>
        private const float SmoothSpeed = 20f;

        /// <summary>判定"位置被外部改动"的阈值，避免浮点抖动导致 target 被反复重置</summary>
        private const float SyncEpsilon = 0.01f;

        /// <summary>每个滚动视图当前正在逼近的目标位置（key = 调用方给的 id）</summary>
        private static readonly Dictionary<int, float> targets = new(8);

        /// <summary>上一帧结束时 GUI 实际停留的位置，用来识别滚动条拖动</summary>
        private static readonly Dictionary<int, float> lastPositions = new(8);

        /// <summary>
        /// 全局开关。P4 动画层接入设置项后，由「减少动态效果」统一控制；
        /// 关闭时退化为原版瞬时滚动。
        /// </summary>
        public static bool Enabled = true;

        /// <summary>
        /// 开始一个平滑滚动视图。
        /// </summary>
        /// <param name="outRect">可视区域</param>
        /// <param name="pos">滚动位置（调用方字段）</param>
        /// <param name="viewRect">内容总区域，其 height 决定最大滚动量</param>
        /// <param name="id">视图标识，同一窗口内不同页面请用不同 id</param>
        /// <param name="smooth">本次是否走平滑（例如拖动滑块时可传 false）</param>
        public static void Begin(Rect outRect, ref Vector2 pos, Rect viewRect, int id, bool smooth = true)
        {
            // 最大可滚动距离：内容比视口矮时为 0
            float maxScroll = Mathf.Max(0f, viewRect.height - outRect.height);

            float target = targets.TryGetValue(id, out float t) ? t : pos.y;

            // ── ① 识别「位置被 GUI 自己改过」（拖动滚动条、触摸屏惯性）
            // 只有在上一次记录存在时才判定，且必须在插值之前
            if (lastPositions.TryGetValue(id, out float last) &&
                Mathf.Abs(pos.y - last) > SyncEpsilon)
            {
                // 位置不是我们插值出来的 → 是用户拖滚动条，立刻认账，别往回弹
                target = pos.y;
                targets[id] = target;
            }

            // ── ② 处理滚轮
            Event ev = Event.current;
            if (ev != null && ev.type == EventType.ScrollWheel && Mouse.IsOver(outRect))
            {
                // Unity 的 delta.y 向下滚为正，正好对应 pos.y 增大
                target += ev.delta.y * WheelStep;
                ev.Use();
            }

            target = Mathf.Clamp(target, 0f, maxScroll);

            // ── ③ 插值推进
            // 只在 Repaint 推进：IMGUI 一帧会先后走 Layout 与 Repaint，
            // 两处都推进会让速度翻倍，看起来"滑过头"。
            bool canAdvance = ev == null || ev.type == EventType.Repaint;

            if (smooth && Enabled && canAdvance)
            {
                float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                // 指数收敛：k 与帧率无关，60fps / 144fps 手感一致
                float k = 1f - Mathf.Exp(-SmoothSpeed * dt);
                pos.y = Mathf.Lerp(pos.y, target, k);

                // 足够接近就直接吸附，别让滚动条永远差 0.3 像素
                if (Mathf.Abs(pos.y - target) < 0.5f) pos.y = target;
            }
            else
            {
                pos.y = target;
            }

            targets[id] = target;

            // ── ④ 交给原版
            Vector2 beforeGui = pos;
            Widgets.BeginScrollView(outRect, ref pos, viewRect);

            // GUI 内部若又调了位置（典型是拖动滚动条），把目标同步过去
            if (Mathf.Abs(pos.y - beforeGui.y) > SyncEpsilon)
            {
                targets[id] = pos.y;
            }

            lastPositions[id] = pos.y;
        }

        /// <summary>结束滚动视图（与 Begin 成对）</summary>
        public static void End()
        {
            Widgets.EndScrollView();
        }

        /// <summary>
        /// 丢弃某个视图的滚动缓存。
        /// 切页 / 内容高度骤变（如概率系统开关）时调用，避免残留目标值把界面弹回去。
        /// </summary>
        public static void Reset(int id)
        {
            targets.Remove(id);
            lastPositions.Remove(id);
        }

        /// <summary>丢弃所有缓存（窗口关闭时调用）</summary>
        public static void ClearAll()
        {
            targets.Clear();
            lastPositions.Clear();
        }

        // ═══════════════════════════════════════════════════════════
        // 视图标识（集中登记，避免不同页面撞 id）
        // ═══════════════════════════════════════════════════════════

        public const int IdGeneral = 1001;
        public const int IdTraits = 1002;
        public const int IdEvents = 1003;
        public const int IdDisplay = 1010;
        public const int IdVisualFx = 1011;
        public const int IdSkillAudio = 1012;
        public const int IdOther = 1004;
        public const int IdAuthorNote = 1005;
        public const int IdTasks = 1006;
        public const int IdGameEvents = 1007;

        /// <summary>
        /// 公告页签的滚动视图。
        /// 1008 已被 <c>Window_NoticeBoard</c> 的列表占用（那是窗口内部私有常量），
        /// 所以页签从 1009 起编号 —— 两个视图可能同时存在（公告页签开着设置窗、
        /// 同时从主菜单弹出公告板），共用 id 会让两边互相把对方的滚动位置拽走。
        /// </summary>
        public const int IdNotice = 1009;
    }
}

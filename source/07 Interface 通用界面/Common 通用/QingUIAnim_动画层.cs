using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【动画层 · P4】
    ///
    /// 提供设置窗口能用的三种动效原语，全部集中在<b>绘制期</b>计算，不持有任何游戏状态：
    ///   1. <see cref="Approach"/> / <see cref="ToggleProgress"/> —— 数值缓动（开关拇指滑行）
    ///   2. <see cref="ScanLine"/> / <see cref="Breath"/> —— 装饰性循环动效（扫描线、呼吸光）
    ///   3. <see cref="MarkPulse"/> / <see cref="PulseAlpha"/> —— 一次性脉冲（数值跳动高亮）
    ///
    /// 【三条硬规则】
    ///   · 只在 <c>EventType.Repaint</c> 推进状态。IMGUI 一帧会走 Layout 和 Repaint 两次，
    ///     若两遍都推进，缓存值会以两倍速逼近目标，视觉上是"动画快了一倍"，
    ///     更糟的是 Layout 期算出的拇指位置与 Repaint 期不一致，会出现 1px 抖动。
    ///   · <see cref="Enabled"/> 为 false 时全部函数退化为"直接返回目标值"，
    ///     不查表、不插值、不读时钟 —— 关掉动画后开销为零，不是"跑了但看不见"。
    ///   · 时间源用 <c>Time.realtimeSinceStartup</c>，不用 <c>RealTime.UnpausedRealTime</c>：
    ///     设置窗口打开时游戏通常是暂停的，后者在暂停时不推进，动画会整体卡死。
    ///
    /// 【为什么默认关】
    /// 动画在这套 IMGUI 界面上是纯装饰，不是功能。默认关可以保证：
    /// 低配机、晕动症玩家、以及"只想快速改个设置"的玩家不被拖着等。
    /// 由设置项 <c>Settings.EnableUIAnimations</c> 驱动（见 Other 页 UI 显示设置）。
    /// </summary>
    internal static class QingUIAnim
    {
        /// <summary>
        /// 动画总开关。由设置项每帧写入（见 <c>Qing_ModSettings.EnableUIAnimations</c>）。
        /// 关闭时所有缓动函数直接返回目标值。
        /// </summary>
        public static bool Enabled = false;

        /// <summary>缓动状态表：key = 控件标识，value = 当前插值结果</summary>
        private static readonly Dictionary<int, float> approachState = new(32);

        /// <summary>脉冲起始时刻表：key = 脉冲标识，value = 触发时的 realtimeSinceStartup</summary>
        private static readonly Dictionary<int, float> pulseStart = new(16);

        /// <summary>当前时间（自游戏启动的真实秒数，不受 timeScale 与暂停影响）</summary>
        private static float Now => Time.realtimeSinceStartup;

        /// <summary>
        /// 是否处于"可以推进动画状态"的绘制阶段。
        /// Event.current 为 null 表示当前不在 GUI 事件中（例如被外部代码直接调用），
        /// 这种情况按可以推进处理，否则动画会永远停在初始值。
        /// </summary>
        private static bool CanAdvance
        {
            get
            {
                Event ev = Event.current;
                return ev == null || ev.type == EventType.Repaint;
            }
        }

        // ═══════════════════════════════════════════════════════════
        // 1. 数值缓动
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 把 <paramref name="id"/> 对应的当前值向 <paramref name="target"/> 指数逼近，返回逼近后的值。
        ///
        /// 用「1 - exp(-speed·dt)」而不是固定步长，是因为它天然与帧率无关：
        /// 30fps 和 144fps 下的收敛时间一致，不会出现"高刷屏上动画飞快"。
        ///
        /// 某个 id 第一次出现时直接落在目标值，不做从 0 滑到目标的动画 ——
        /// 否则每次打开设置窗口，所有开关都会集体从左侧滑到右侧，像界面刚抽了一下风。
        /// </summary>
        /// <param name="id">控件标识（同一帧内必须稳定）</param>
        /// <param name="target">目标值</param>
        /// <param name="speed">收敛速度，越大越快；22 约等于 100ms 到位</param>
        public static float Approach(int id, float target, float speed = 22f)
        {
            if (!Enabled)
            {
                // 关掉动画时不写表：承诺"关闭后开销为零"就得真的零，
                // 每帧往 Dictionary 里塞同一个值虽然不分配，但也没必要。
                return target;
            }

            if (!approachState.TryGetValue(id, out float current))
            {
                approachState[id] = target;
                return target;
            }

            if (current == target) return target;

            if (CanAdvance)
            {
                float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                current = Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * dt));

                // 贴到目标时强制吸附，避免无限趋近导致每帧都要重绘
                if (Mathf.Abs(current - target) < 0.002f)
                {
                    current = target;
                }
                approachState[id] = current;
            }

            return current;
        }

        /// <summary>
        /// 开关拇指的滑行进度：0 = 停左，1 = 停右。
        /// 动画关闭时直接返回 0 或 1（硬切），不做任何插值。
        /// </summary>
        public static float ToggleProgress(int id, bool value)
        {
            return Approach(id, value ? 1f : 0f, 26f);
        }

        // ═══════════════════════════════════════════════════════════
        // 2. 装饰性循环动效
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 呼吸光的当前 alpha 值。
        /// 正弦在 [min, max] 之间来回，周期 <paramref name="period"/> 秒。
        /// 公式与 <c>PawnMarkVisualDrawer</c> 里那套头顶图标脉冲保持一致，视觉上属于同一族。
        /// </summary>
        public static float Breath(float period = 2.4f, float min = 0.35f, float max = 0.6f)
        {
            if (!Enabled) return max;
            if (period <= 0.01f) return max;

            float t = Mathf.Sin(Now * Mathf.PI * 2f / period);
            return Mathf.Lerp(min, max, (t + 1f) * 0.5f);
        }

        /// <summary>
        /// 在 <paramref name="area"/> 内画一条缓慢下移的横向扫描光带。
        ///
        /// 两端用 sin 淡入淡出，所以它在顶部和底部会自然消失，不会出现"光带硬生生撞到边框"。
        /// 只在 <paramref name="area"/> 内裁剪，不会溢出到别的区域。
        /// </summary>
        /// <param name="area">扫描范围</param>
        /// <param name="color">光带颜色（通常传 AccentCyan）</param>
        /// <param name="period">扫完一遍的秒数</param>
        /// <param name="thickness">光带厚度</param>
        /// <param name="maxAlpha">最亮时的 alpha</param>
        public static void ScanLine(Rect area, Color color, float period = 3f,
            float thickness = 2f, float maxAlpha = 0.15f)
        {
            if (!Enabled || area.width <= 0f || area.height <= 0f || period <= 0.01f) return;

            // 只在 Repaint 画。IMGUI 每帧还会走 Layout 与若干次 mouseMove，
            // 这些时候 GUI.DrawTexture 要么被丢弃要么白跑一次状态切换，没必要。
            if (!CanAdvance) return;

            float phase = (Now % period) / period;

            // 用 0..1 的进度直接当"波段位置"，两端各自留半个厚度避免半截露在外面
            float y = Mathf.Lerp(area.y, area.yMax - thickness, phase);

            // sin(π·phase)：在 phase=0 和 phase=1 时都是 0，中段最亮
            float alpha = maxAlpha * Mathf.Sin(phase * Mathf.PI);
            if (alpha <= 0.002f) return;

            Widgets.DrawBoxSolid(new Rect(area.x, y, area.width, thickness),
                QingUI.Alpha(color, alpha));
        }

        // ═══════════════════════════════════════════════════════════
        // 3. 一次性脉冲
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 标记某处发生了一次"值得闪一下"的变化（例如数值跳动）。
        /// 同一 id 连续调用会重置计时，所以快速连拖时表现为持续常亮，不会闪成一团。
        /// </summary>
        public static void MarkPulse(int id)
        {
            // 关掉动画时不记录：否则字典会随每次拖动增长，而 PulseAlpha 永远返回 0，
            // 记录纯属白占内存。
            if (!Enabled) return;
            pulseStart[id] = Now;
        }

        /// <summary>
        /// 取脉冲的当前强度：刚触发时 1，线性衰减到 0。
        /// 已过期则移除记录并返回 0，不会让字典无限增长。
        /// </summary>
        public static float PulseAlpha(int id, float duration = 0.15f)
        {
            if (!Enabled || duration <= 0.001f) return 0f;
            if (!pulseStart.TryGetValue(id, out float start)) return 0f;

            float t = (Now - start) / duration;
            if (t >= 1f)
            {
                pulseStart.Remove(id);
                return 0f;
            }

            return 1f - t;
        }

        // ═══════════════════════════════════════════════════════════
        // 4. 状态清理
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// 丢弃全部缓动与脉冲状态。
        /// 切页、关窗时调用：不清的话，离屏期间插值停在半途，
        /// 再回来时开关拇指会从上次的位置继续爬，看起来像"自己动了一下"。
        /// </summary>
        public static void ResetAll()
        {
            approachState.Clear();
            pulseStart.Clear();
        }
    }
}

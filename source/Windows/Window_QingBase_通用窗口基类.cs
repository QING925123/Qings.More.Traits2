using System;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_Traits 轻量窗口基类 — v4.0 重构版
    /// 
    /// 设计目标：
    /// 1. 统一所有窗口的默认行为配置（拖拽、缩放、暂停等），消除重复代码
    /// 2. 提供通用的辅助绘制方法池（分组标题、数据行、按钮样式等）
    /// 3. 内置滚动支持字段，子类直接使用
    /// 4. 不强制布局模板 — 子类完全自由控制 DoWindowContents 的布局逻辑
    /// 
    /// 默认特性（构造函数自动设置）：
    /// - 可拖拽（draggable = true）
    /// - 可调整大小（resizeable = true）
    /// - 打开时暂停游戏（forcePause = true）
    /// - 显示关闭按钮（doCloseX = true, doCloseButton = true）
    /// 
    /// 使用方式：
    /// 1. 继承 Window_QingBase（替代原来的 : Window）
    /// 2. 构造函数中只需设置该窗口特有的属性（如 absorbInputAroundWindow）
    /// 3. 按需使用基类的辅助方法绘制UI
    /// 4. 可选重写 WindowTitle 属性（不影响布局）
    /// 
    /// 适用场景：
    /// - 所有需要标准窗口行为的 Dialog / Window 类
    /// - 贸易站、选择对话框、颜色拾取器等各类窗口
    /// 
    /// 与 v3.0 的区别：
    /// - 删除了 DoWindowContents 中的固定三段式布局模板
    /// - 不再强制调用 DrawToolbar() / DrawContent()
    /// - WindowTitle 改为 virtual 可选重写
    /// - 子类完全自主控制 UI 布局
    /// </summary>
    public class Window_QingBase : Window
    {
        #region 状态字段

        protected Vector2 scrollPosition = Vector2.zero;

        #endregion

        #region 构造与配置

        protected Window_QingBase()
        {
            this.doCloseX = true;
            this.forcePause = true;
            this.resizeable = true;
            this.draggable = true;
            this.doCloseButton = true;
        }

        #endregion

        #region 子类可选重写的属性和方法

        /// <summary>
        /// 【可选重写】窗口标题文字
        /// 默认返回空字符串。子类可重写用于显示标题。
        /// 注意：此属性仅作为数据提供，不会自动绑定到任何固定布局位置。
        /// 如果需要在UI中显示标题，请在 DoWindowContents 中自行调用此属性并绘制。
        /// </summary>
        public virtual string WindowTitle => "";

        /// <summary>
        /// 【可选重写】窗口初始大小
        /// 默认值：550 x 650 像素
        /// 子类可根据内容量调整此值
        /// </summary>
        public override Vector2 InitialSize => new(550f, 650f);

        /// <summary>
        /// 【必须重写】窗口主内容绘制入口
        /// 继承自 Window 的抽象方法，此处提供默认空实现
        /// 子类应重写此方法以定义自己的UI布局
        /// 轻量基类不强制任何布局模板，子类完全自由控制绘制逻辑
        /// </summary>
        public override void DoWindowContents(Rect inRect) { }

        #endregion

        #region 辅助绘制方法

        /// <summary>
        /// 绘制空状态提示信息
        /// 当列表无内容时调用，居中显示提示文字
        /// </summary>
        /// <param name="rect">显示区域</param>
        /// <param name="message">提示消息文本</param>
        protected void DrawEmptyState(Rect rect, string message)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, message);
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>
        /// 绘制分组标题行
        /// 带高亮背景和可自定义颜色的标题文字
        /// 通常用于数据分组的头部（如按Mod名称分组）
        /// </summary>
        /// <param name="rect">标题行矩形</param>
        /// <param name="title">标题文字</param>
        /// <param name="textColor">文字颜色（默认青色）</param>
        protected static void DrawGroupHeader(Rect rect, string title, Color? textColor = null)
        {
            Widgets.DrawHighlight(rect);
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = textColor ?? Color.cyan;
            Widgets.Label(new Rect(10f, rect.y, rect.width - 10f, rect.height), title);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>
        /// 绘制带交互效果的数据行
        /// 自动应用隔行变色和鼠标悬停高亮
        /// </summary>
        /// <param name="rect">行的矩形区域</param>
        /// <param name="index">当前索引（用于隔行变色判断）</param>
        /// <param name="drawContent">绘制行内容的回调委托</param>
        protected static void DrawDataRow(Rect rect, int index, Action<Rect> drawContent)
        {
            if (index % 2 == 0) Widgets.DrawLightHighlight(rect);
            if (Mouse.IsOver(rect)) Widgets.DrawHighlight(rect);
            drawContent(rect);
        }

        /// <summary>
        /// 绘制标准的物品图标+标签行
        /// 常用于库存列表、产物列表等场景
        /// </summary>
        /// <param name="rect">行矩形</param>
        /// <param name="iconSize">图标大小（正方形边长）</param>
        /// <param name="thing">要显示的物品</param>
        /// <param name="label">自定义标签（为null则使用thing.Label）</param>
        /// <param name="stackCount">堆叠数量（<=1则不显示数量）</param>
        protected static void DrawThingRow(Rect rect, int iconSize, Thing thing, string label = null, int stackCount = 0)
        {
            float iconX = rect.x + 5f;
            float iconY = rect.y + (rect.height - iconSize) / 2f;

            Widgets.ThingIcon(new Rect(iconX, iconY, iconSize, iconSize), thing);

            float labelX = iconX + iconSize + 8f;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(labelX, rect.y, rect.width - labelX - 60f, rect.height), label ?? thing.Label);

            if (stackCount > 1)
            {
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(rect.width - 50f, rect.y, 45f, rect.height), $"x{stackCount}");
            }

            Text.Anchor = TextAnchor.UpperLeft;
        }

        /// <summary>
        /// 创建一个带确认样式的按钮
        /// 使用绿色主题色，适合"确定"、"保存"等正面操作
        /// </summary>
        /// <param name="rect">按钮矩形</param>
        /// <param name="label">按钮文字</param>
        /// <returns>是否被点击</returns>
        protected static bool DrawConfirmButton(Rect rect, string label)
        {
            bool hover = Mouse.IsOver(rect);
            GUI.color = hover ? new Color(0.5f, 1f, 0.5f) : new Color(0.4f, 0.8f, 0.4f);
            bool clicked = Widgets.ButtonText(rect, label);
            GUI.color = Color.white;
            return clicked;
        }

        /// <summary>
        /// 创建一个带警告样式的按钮
        /// 使用红色主题色，适合"删除"、"清除"等危险操作
        /// </summary>
        /// <param name="rect">按钮矩形</param>
        /// <param name="label">按钮文字</param>
        /// <returns>是否被点击</returns>
        protected static bool DrawDangerButton(Rect rect, string label)
        {
            bool hover = Mouse.IsOver(rect);
            GUI.color = hover ? new Color(1f, 0.5f, 0.5f) : new Color(0.8f, 0.4f, 0.4f);
            bool clicked = Widgets.ButtonText(rect, label);
            GUI.color = Color.white;
            return clicked;
        }

        #endregion

        #region 滚动辅助

        /// <summary>
        /// 计算滚动视图所需的最小高度
        /// 如果实际内容高度小于可见区域高度，返回可见区域高度以避免滚动条异常
        /// </summary>
        /// <param name="contentHeight">实际内容总高度</param>
        /// <param name="visibleHeight">可见区域高度</param>
        /// <returns>应设置的滚动视图高度</returns>
        protected static float CalculateScrollHeight(float contentHeight, float visibleHeight)
        {
            return contentHeight < visibleHeight ? visibleHeight : contentHeight;
        }

        #endregion
    }
}

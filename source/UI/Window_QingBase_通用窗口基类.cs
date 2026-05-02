using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// QING_Traits 通用窗口基类 — v3.0 框架新增
    /// 
    /// 设计目标：
    /// 1. 提供标准化的窗口行为配置（拖拽、缩放、暂停等）
    /// 2. 封装通用的UI布局模式（标题栏+工具栏+内容区）
    /// 3. 提供常用的辅助绘制方法（分组标题、数据行、空状态提示）
    /// 4. 子类只需关注业务内容的绘制，无需重复处理窗口基础功能
    /// 
    /// 默认特性：
    /// - 可拖拽（draggable = true）
    /// - 可调整大小（resizeable = true）
    /// - 打开时暂停游戏（forcePause = true）
    /// - 显示关闭按钮（doCloseX = true, doCloseButton = true）
    /// 
    /// 布局结构：
    /// ┌────────────────────────────┐
    /// │ 标题栏 (35px)              │ ← WindowTitle
    /// ├────────────────────────────┤
    /// │ 工具栏 (30px)              │ ← DrawToolbar()
    /// ├────────────────────────────┤
    /// │                            │
    /// │ 内容区域 (剩余空间)         │ ← DrawContent()
    /// │ （支持滚动）                │
    /// │                            │
    /// ├────────────────────────────┤
    /// │ 底部关闭按钮区              │ ← 自动处理
    /// └────────────────────────────┘
    /// 
    /// 使用方式：
    /// 1. 继承 Window_QingBase
    /// 2. 重写 WindowTitle 属性设置标题
    /// 3. 重写 DrawContent() 绘制主要内容
    /// 4. 可选重写 DrawToolbar() 添加工具按钮
    /// 5. 可选重写 InitialSize 调整默认大小
    /// 
    /// 适用场景：
    /// - 特性库管理窗口
    /// - 特性选择/配置对话框
    /// - 任何需要分组列表显示的设置面板
    /// 
    /// 参考来源：左爻特性提取机的 Window_TraitBank 的设计模式
    /// </summary>
    public abstract class Window_QingBase : Window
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

        #region 子类必须/可选重写的属性和方法

        /// <summary>
        /// 【必须重写】窗口标题文字
        /// 显示在窗口顶部的标题栏中
        /// </summary>
        protected abstract string WindowTitle { get; }

        /// <summary>
        /// 【可选重写】窗口初始大小
        /// 默认值：550 x 650 像素
        /// 子类可根据内容量调整此值
        /// </summary>
        public override Vector2 InitialSize => new(550f, 650f);

        /// <summary>
        /// 【可选重写】绘制工具栏区域的内容
        /// 在标题栏下方、内容区域上方
        /// 用于放置搜索框、操作按钮等控件
        /// 默认为空（不绘制任何工具栏内容）
        /// </summary>
        /// <param name="rect">工具栏区域的可用矩形</param>
        protected virtual void DrawToolbar(Rect rect) { }

        /// <summary>
        /// 【必须重写】绘制主内容区域
        /// 这是窗口的核心，子类在此实现具体的UI逻辑
        /// 已提供滚动容器支持，可直接使用 Widgets.BeginScrollView
        /// </summary>
        /// <param name="rect">内容区域的可用矩形</param>
        protected abstract void DrawContent(Rect rect);

        #endregion

        #region 主绘制入口

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;

            Rect titleRect = new(0, 0, inRect.width, 35f);
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Medium;
            Widgets.Label(titleRect, WindowTitle);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            Rect toolbarRect = new(0, 40f, inRect.width, 30f);
            DrawToolbar(toolbarRect);

            float contentTop = 75f;
            float contentHeight = inRect.height - 120f;
            if (contentHeight < 100f) contentHeight = 100f;

            Rect contentRect = new(0, contentTop, inRect.width, contentHeight);
            DrawContent(contentRect);
        }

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

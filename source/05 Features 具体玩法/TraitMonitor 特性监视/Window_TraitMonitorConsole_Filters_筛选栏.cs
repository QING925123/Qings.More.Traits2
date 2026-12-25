using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>绘制筛选控件并更新用户选择。</summary>
    public partial class Window_TraitMonitorConsole
    {
        #region 筛选栏控件

        /// <summary>
        /// 危险操作按钮（自绘）：常态与普通按钮同形，二次确认时描边与文字转红。
        /// QingUIControls.Button 没有危险色变体，这里单开一个，避免借用基类的灰皮版本。
        /// </summary>
        private static bool DrawDangerPlate(Rect rect, string label)
        {
            bool hover = Mouse.IsOver(rect);
            Widgets.DrawBoxSolidWithOutline(rect,
                QingUI.Alpha(QingTheme.Danger, hover ? 0.22f : 0.14f),
                hover ? QingTheme.Danger : QingUI.Alpha(QingTheme.Danger, 0.7f), 1);
            QingUI.Label(rect, label, QingTheme.Danger, GameFont.Small, TextAnchor.MiddleCenter);
            return Widgets.ButtonInvisible(rect);
        }

        #endregion

        #region 筛选栏

        /// <summary>
        /// 绘制筛选栏：稀有度分级 / 仅标记 / 排序 / 搜索。
        /// 任一控件状态变化都把数据标脏，下一帧立刻重建列表。
        /// </summary>
        private void DrawFilterBar(Rect rect)
        {
            // 平铺面板：筛选栏是一条「控制带」，不用九宫格避免与头部争夺注意力
            QingUI.Panel(rect, corners: false);
            Rect inner = new(rect.x + 6f, rect.y + 3f, rect.width - 12f, rect.height - 6f);

            GameFont prevFont = Text.Font;
            Color prevColor = GUI.color;
            try
            {
                Text.Font = GameFont.Tiny;

                float x = inner.x;
                float btnHeight = inner.height;

                // ── 稀有度按钮组 ──
                string allLabel = "QING_TraitMonitorConsole_Filter_All".Translate();
                if (DrawFilterToggle(new Rect(x, inner.y, RarityButtonWidth + 6f, btnHeight), allLabel, rarityFilter == RarityFilterAll, Color.white))
                {
                    rarityFilter = RarityFilterAll;
                    MarkDataDirty();
                }
                x += RarityButtonWidth + 8f;

                for (int i = 0; i < FilterRarities.Length; i++)
                {
                    var rarity = FilterRarities[i];
                    bool active = rarityFilter == (int)rarity;
                    Color rarityColor = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(rarity)?.GetColor() ?? Color.white;

                    if (DrawFilterToggle(new Rect(x, inner.y, RarityButtonWidth, btnHeight), rarity.ToString(), active, rarityColor))
                    {
                        // 再次点击已选中的等级 → 回到「全部」，省一次点「全部」按钮
                        rarityFilter = active ? RarityFilterAll : (int)rarity;
                        MarkDataDirty();
                    }

                    x += RarityButtonWidth + RarityButtonGap;
                }

                // ── 未设置 ──
                if (DrawFilterToggle(new Rect(x, inner.y, RarityButtonWidth + 8f, btnHeight),
                        "QING_TraitMonitorConsole_Filter_Unset".Translate(), rarityFilter == RarityFilterUnset, Color.gray))
                {
                    rarityFilter = rarityFilter == RarityFilterUnset ? RarityFilterAll : RarityFilterUnset;
                    MarkDataDirty();
                }
                x += RarityButtonWidth + 12f;

                // ── 仅标记 ──
                if (DrawFilterToggle(new Rect(x, inner.y, 30f, btnHeight), "★", onlyMarked, GameComponent_PawnMark.DefaultMarkColor))
                {
                    onlyMarked = !onlyMarked;
                    MarkDataDirty();
                }
                x += 34f;

                // ── 排序 ──
                string sortLabel = sortMode == SortMode.Name
                    ? "QING_TraitMonitorConsole_Sort_Name".Translate()
                    : "QING_TraitMonitorConsole_Sort_Rarity".Translate();

                if (QingUIControls.Button(new Rect(x, inner.y, 64f, btnHeight), sortLabel))
                {
                    sortMode = sortMode == SortMode.Name ? SortMode.Rarity : SortMode.Name;
                    MarkDataDirty();
                }
                x += 68f;

                // ── 搜索框（占满剩余宽度）──
                float searchWidth = inner.xMax - x;
                if (searchWidth < MinSearchWidth)
                {
                    searchWidth = MinSearchWidth;
                }

                Rect searchRect = new(x, inner.y, searchWidth, btnHeight);
                // 原版 TextField 外面套一层细框：硬改原版 GUIStyle 风险不划算，
                // 套框既统一了视觉，又不动原版控件的内部实现。
                QingUI.Panel(searchRect, corners: false);
                Rect fieldRect = new(searchRect.x + 2f, searchRect.y + 2f,
                    searchRect.width - 4f, searchRect.height - 4f);
                string prevSearch = searchText;
                searchText = Widgets.TextField(fieldRect, searchText ?? string.Empty);
                if (!string.Equals(searchText, prevSearch, StringComparison.Ordinal))
                {
                    MarkDataDirty();
                }

                // 占位提示：搜索为空时显示，纯视觉提示不参与命中
                if (string.IsNullOrEmpty(searchText))
                {
                    QingUI.Label(new Rect(fieldRect.x + 2f, fieldRect.y, fieldRect.width - 4f, fieldRect.height),
                        "QING_TraitMonitorConsole_SearchPlaceholder".Translate(),
                        QingTheme.TextMuted, GameFont.Tiny, TextAnchor.MiddleLeft);
                }
            }
            finally
            {
                Text.Font = prevFont;
                GUI.color = prevColor;
            }
        }

        /// <summary>
        /// 筛选开关（自绘药丸）：激活时以该稀有度色做底与描边，未激活只留暗底灰字。
        /// 六个稀有度等级因此变成六颗不同颜色的「指示灯」，比彩色文字更好扫读。
        /// </summary>
        private static bool DrawFilterToggle(Rect rect, string label, bool active, Color activeColor)
        {
            bool hover = Mouse.IsOver(rect);

            Color bg = active
                ? QingUI.Alpha(activeColor, hover ? 0.30f : 0.22f)
                : (hover ? QingTheme.PanelBgAlt : QingTheme.CardBg);
            Color border = active
                ? QingUI.Alpha(activeColor, 0.9f)
                : QingUI.Alpha(QingTheme.BorderDim, hover ? 0.8f : 0.45f);

            Widgets.DrawBoxSolidWithOutline(rect, bg, border, 1);

            // 激活态：顶部 2px 色条 —— 一颗点亮的指示灯
            if (active)
            {
                Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 2f), activeColor);
            }

            QingUI.Label(rect, label,
                active ? activeColor : (hover ? QingTheme.TextMain : QingTheme.TextDim),
                GameFont.Tiny, TextAnchor.MiddleCenter);

            return Widgets.ButtonInvisible(rect);
        }

        #endregion
    }
}

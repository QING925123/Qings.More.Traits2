using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{

    /// <summary>测量可见行，绘制角色、特性与标记操作。</summary>
    public partial class Window_TraitMonitorConsole
    {
        #region 列表绘制

        /// <summary>绘制当前标签页的角色列表</summary>
        private void DrawPawnList(Rect rect)
        {
            QingUI.Panel(rect);
            Rect inner = rect.ContractedBy(6f);

            if (cachedRows.Count == 0)
            {
                // 区分「本来就没目标」与「被筛选条件筛空了」，避免玩家误以为是 bug
                bool filtered = onlyMarked || rarityFilter != RarityFilterAll || !string.IsNullOrEmpty(searchText);
                DrawConsoleEmptyState(inner, filtered
                    ? "QING_TraitMonitorConsole_NoMatch".Translate()
                    : "QING_TraitMonitorConsole_Empty".Translate());
                return;
            }

            // 预留滚动条宽度，保证文本换行宽度与绘制时一致
            const float ScrollbarWidth = 20f;
            float rowWidth = inner.width - ScrollbarWidth;
            float textWidth = rowWidth - PortraitSize - 25f - MarkButtonSize - RarityTagWidth - 6f;

            // 只有宽度变化或行集合变化时才重算文本与高度
            EnsureMeasured(textWidth);

            float contentHeight = 0f;
            for (int i = 0; i < cachedRows.Count; i++)
            {
                contentHeight += cachedRows[i].rowHeight + RowGap;
            }

            Rect viewRect = new(0f, 0f, rowWidth, Mathf.Max(contentHeight, inner.height));

            // 平滑滚动：QingUIScroll.Begin 内部就是转发 Widgets.BeginScrollView，
            // 视口裁切、滚动条、滚动位置语义完全一致，只是额外加了滚轮惯性与指数收敛。
            QingUIScroll.Begin(inner, ref scrollPosition, viewRect, ScrollIdMonitor);
            try
            {
                float y = 0f;
                for (int i = 0; i < cachedRows.Count; i++)
                {
                    PawnRow row = cachedRows[i];
                    float rowHeight = row.rowHeight;

                    // 视口剔除：完全在可视区之外的行走缓存高度、不做绘制
                    if (y + rowHeight >= scrollPosition.y && y <= scrollPosition.y + inner.height)
                    {
                        DrawPawnRow(new Rect(0f, y, viewRect.width, rowHeight), row);
                    }

                    y += rowHeight + RowGap;
                }
            }
            finally
            {
                QingUIScroll.End();
            }
        }

        /// <summary>
        /// 确保所有行都已按给定宽度测量过。
        /// 触发条件：首次绘制 / 窗口缩放导致宽度变化 / 行集合版本变化（切页、筛选、排序）。
        /// </summary>
        private void EnsureMeasured(float textWidth)
        {
            if (Mathf.Approximately(measureWidth, textWidth) && !HasDirtyRows())
            {
                return;
            }

            GameFont prevFont = Text.Font;
            try
            {
                // CalcHeight 依赖当前字体，先切到与绘制一致的小字体
                Text.Font = GameFont.Tiny;

                for (int i = 0; i < cachedRows.Count; i++)
                {
                    PawnRow row = cachedRows[i];

                    // 文本未构建 / 角色特性变化导致的脏行 → 重新拼接
                    if (row.traitText == null || row.heightDirty)
                    {
                        row.traitText = BuildTraitText(row.pawn);
                        row.textHeight = Text.CalcHeight(row.traitText, textWidth);
                        row.heightDirty = false;
                    }

                    // 行高 = 上下内边距 + 姓名行 + 特性文本实际高度；不足最小行高时取最小行高
                    row.rowHeight = Mathf.Max(MinRowHeight, 4f + NameHeight + row.textHeight + 4f);
                }
            }
            finally
            {
                Text.Font = prevFont;
            }

            measureWidth = textWidth;
        }

        /// <summary>是否存在需要重算高度的行</summary>
        private bool HasDirtyRows()
        {
            for (int i = 0; i < cachedRows.Count; i++)
            {
                if (cachedRows[i].traitText == null || cachedRows[i].heightDirty)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>绘制单个角色条目：⭐按钮 + 最高稀有度角标 + 头像 + 姓名 + 特性</summary>
        private void DrawPawnRow(Rect rowRect, PawnRow row)
        {
            Pawn pawn = row.pawn;

            // 防御：缓存中的角色可能在两次扫描之间被销毁（本帧就此跳过，不再访问其成员）
            if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned)
            {
                MarkDataDirty();
                return;
            }

            GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();
            bool marked = markManager != null && markManager.IsMarked(pawn);

            // 卡片底：悬停时浮出青色描边与左侧竖条（RowCard 内部处理，不再调用原版 DrawHighlight）
            bool hover = QingUI.RowCard(rowRect);

            // 已标记行：保留标记色竖条，外加一层 25% 透明外沿做「发光」感
            if (marked)
            {
                Color markColor = GameComponent_PawnMark.DefaultMarkColor;
                Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y, 3f, rowRect.height), markColor);
                Widgets.DrawBoxSolid(new Rect(rowRect.x + 3f, rowRect.y, 2f, rowRect.height),
                    QingUI.Alpha(markColor, 0.25f));
            }

            // ── ⭐ 标记按钮（自绘小方牌）──
            Rect markRect = new(rowRect.xMax - MarkButtonSize - 2f, rowRect.y + 4f, MarkButtonSize, MarkButtonSize);
            DrawMarkButton(markRect, marked, pawn);

            if (Mouse.IsOver(markRect))
            {
                TooltipHandler.TipRegion(markRect, marked
                    ? "QING_TraitMonitorConsole_UnmarkTip".Translate()
                    : "QING_TraitMonitorConsole_MarkTip".Translate());
            }

            // ── 最高稀有度角标 ──
            if (row.rarity != TraitRaritySystem.RarityType.Unset)
            {
                TraitRaritySystem.TraitRarityDef rarityDef = TraitRaritySystem.TraitRarityDefCache.GetRarityDef(row.rarity);
                if (rarityDef != null)
                {
                    // 胶囊牌：底色取该稀有度色的 18%，同色描边 + 彩字 —— 一眼可扫读等级
                    Rect rarityRect = new(markRect.x - RarityTagWidth - 4f, rowRect.y + 6f, RarityTagWidth, NameHeight - 4f);
                    Color rarityColor = rarityDef.GetColor();

                    Widgets.DrawBoxSolidWithOutline(rarityRect,
                        QingUI.Alpha(rarityColor, 0.18f), QingUI.Alpha(rarityColor, 0.85f), 1);
                    QingUI.Label(rarityRect.ContractedBy(1f), rarityDef.label ?? row.rarity.ToString(),
                        rarityColor, GameFont.Tiny, TextAnchor.MiddleCenter);
                }
            }

            // 头像：复用原版殖民者头像逻辑（PortraitsCache，自带缓存）
            Rect portraitRect = new(rowRect.x + 5f, rowRect.y + 5f, PortraitSize, PortraitSize);
            // 先铺一层底 + 1px 青色取景框，头像本身仍走 PortraitsCache（原版缓存，零额外开销）
            Widgets.DrawBoxSolidWithOutline(portraitRect.ExpandedBy(1f), QingTheme.CardBg,
                QingUI.Alpha(QingTheme.AccentCyan, 0.3f), 1);
            GUI.DrawTexture(portraitRect, PortraitsCache.Get(pawn, new Vector2(PortraitSize, PortraitSize), Rot4.South));

            float textX = portraitRect.xMax + 10f;
            float textWidth = row.rarity != TraitRaritySystem.RarityType.Unset
                ? rowRect.width - PortraitSize - 25f - MarkButtonSize - RarityTagWidth - 6f
                : rowRect.width - PortraitSize - 25f - MarkButtonSize;

            // 姓名（单行）：已标记的在名字前加琥珀色星，即使竖条被滚动遮住也能认出
            Rect nameRect = new(textX, rowRect.y + 4f, textWidth, NameHeight);
            string nameText = marked
                ? $"<color=#E6B34D>★</color> {pawn.LabelShortCap}"
                : pawn.LabelShortCap;
            QingUI.Label(nameRect, nameText, QingTheme.TextMain, GameFont.Small, TextAnchor.MiddleLeft);

            // 特性列表：高度占满剩余空间（等于预算出的换行高度），多行文本不再被裁切。
            // 用 TextDim 而不是原来的纯灰：深色卡底上更贴金属主题；特性名自带的富文本颜色优先级更高，
            // 不会被这里的基础色覆盖（这一点与信封窗口的米黄底相反，深底本来就更适合彩色标签）。
            Rect traitRect = new(textX, nameRect.yMax, textWidth, rowRect.height - NameHeight - 8f);
            QingUI.Label(traitRect, row.traitText, QingTheme.TextDim, GameFont.Tiny, TextAnchor.UpperLeft);

            // 整行点击：跳转定位并选中该角色（窗口保持打开，便于连续查看）
            // 注意放在按钮之后：按钮已消费自己的点击区域，这里用排除法避免误跳转
            if (!Mouse.IsOver(markRect) && Widgets.ButtonInvisible(rowRect))
            {
                CameraJumper.TryJumpAndSelect(pawn);
            }
        }

        /// <summary>
        /// 标记按钮（自绘小方牌）：未标记＝暗底灰星，已标记＝标记色底 + 亮星 + 同色描边。
        /// 点击后置脏，下一帧重建行数据（与原来 Widgets.ButtonText 版本行为一致）。
        /// </summary>
        private void DrawMarkButton(Rect rect, bool marked, Pawn pawn)
        {
            bool hover = Mouse.IsOver(rect);
            Color markColor = GameComponent_PawnMark.DefaultMarkColor;

            Color bg = marked
                ? QingUI.Alpha(markColor, hover ? 0.34f : 0.22f)
                : (hover ? QingTheme.PanelBgAlt : QingTheme.CardBg);
            Color border = marked
                ? QingUI.Alpha(markColor, 0.9f)
                : QingUI.Alpha(QingTheme.BorderDim, hover ? 0.8f : 0.4f);

            Widgets.DrawBoxSolidWithOutline(rect, bg, border, 1);

            QingUI.Label(rect, "★",
                marked ? markColor : (hover ? QingTheme.TextMain : QingTheme.TextMuted),
                GameFont.Tiny, TextAnchor.MiddleCenter);

            if (Widgets.ButtonInvisible(rect))
            {
                GameComponent_PawnMark markManager = GameComponent_PawnMark.Get();
                markManager?.Toggle(pawn);
                MarkDataDirty();
            }
        }

        /// <summary>
        /// 空状态（终端风格）：居中卡片 + 上下两道渐隐扫描线 + 静音灰字。
        /// 基类那版是原版灰纸风格，与本窗口的金属底不搭，这里自绘一版。
        /// </summary>
        private static void DrawConsoleEmptyState(Rect area, string text)
        {
            if (area.width < 60f || area.height < 60f)
            {
                return;
            }

            const float boxWidth = 300f;
            const float boxHeight = 56f;
            Rect box = new(area.center.x - boxWidth / 2f, area.center.y - boxHeight / 2f, boxWidth, boxHeight);

            Widgets.DrawBoxSolidWithOutline(box, QingTheme.CardBg,
                QingUI.Alpha(QingTheme.BorderDim, 0.55f), 1);
            QingUI.FadeLine(box.x + 12f, box.y + 9f, box.width - 24f,
                QingUI.Alpha(QingTheme.AccentCyan, 0.18f));
            QingUI.FadeLine(box.x + 12f, box.yMax - 10f, box.width - 24f,
                QingUI.Alpha(QingTheme.AccentCyan, 0.18f));

            QingUI.Label(box.ContractedBy(8f), text, QingTheme.TextMuted, GameFont.Small, TextAnchor.MiddleCenter);
        }
        /// <summary>
        /// 拼接角色的特性文本（使用 LabelCap，沿用项目已做的特性染色）。
        /// 复用窗口级 StringBuilder，避免每行每次刷新都分配新实例。
        /// </summary>
        private string BuildTraitText(Pawn pawn)
        {
            StringBuilder sb = textBuilder;
            sb.Clear();

            string prefix = "QING_TraitMonitorConsole_TraitsPrefix".Translate();
            sb.Append(prefix);

            List<Trait> traits = pawn?.story?.traits?.allTraits;

            if (traits == null || traits.Count == 0)
            {
                sb.Append("QING_TraitMonitorConsole_NoTraits".Translate());
                return sb.ToString();
            }

            bool first = true;
            for (int i = 0; i < traits.Count; i++)
            {
                Trait trait = traits[i];
                if (trait?.def == null)
                {
                    continue;
                }

                if (!first)
                {
                    sb.Append('，');
                }

                sb.Append(trait.LabelCap);
                first = false;
            }

            if (first)
            {
                // 所有特性都取不到标签（极少见），兜底给出「无」
                sb.Append("QING_TraitMonitorConsole_NoTraits".Translate());
            }

            return sb.ToString();
        }

        #endregion
    }
}

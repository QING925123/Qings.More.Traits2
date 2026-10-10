using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.TraitRaritySystem;

namespace QING_Traits
{
    /// <summary>
    /// 手动排序窗口 —— 通过每行的 ▲▼ 按钮调整某个角色特性的物理顺序
    ///
    /// 设计说明：
    /// 1. 列表直接读写 pawn.story.traits.allTraits，改动随存档保存，无需额外持久化；
    /// 2. 显示规则与角色卡一致：排除“基因来源且被抑制”的特性；
    /// 3. 早期版本使用拖拽交互，但 IMGUI 下与原版 GUI.DragWindow 抢鼠标事件，
    ///    导致鼠标映射位置不正确，故改为 ▲▼ 按钮调节（不依赖坐标映射，稳定可靠）；
    /// 4. 点击 ▲▼ 时直接交换相邻两项在 allTraits 中的真实位置，立即写回。
    /// </summary>
    public class Window_TraitManualSort : Window_QingBase
    {
        /// <summary> 每行高度 </summary>
        private const float RowHeight = 30f;

        /// <summary> 上下箭头按钮尺寸 </summary>
        private const float ArrowButtonSize = 24f;

        /// <summary> 右侧两个箭头按钮占用的总宽度（含间距） </summary>
        private const float ArrowAreaWidth = 60f;

        /// <summary> 目标角色（nullable：角色卡按钮传进来的实例） </summary>
        private readonly Pawn pawn;

        /// <summary> 当前显示中的特性（按 allTraits 物理顺序，每帧重建） </summary>
        private readonly List<Trait> displayTraits = [];

        public Window_TraitManualSort(Pawn pawn)
        {
            this.pawn = pawn;
            // 整窗可拖动（拖拽已移除，不再有抢鼠标事件的冲突）
            this.draggable = true;
            this.forcePause = true;
        }

        public override Vector2 InitialSize => new(420f, 520f);

        public override string WindowTitle => "QING_TraitManual_Title".Translate(pawn?.LabelShortCap ?? "");

        public override void DoWindowContents(Rect inRect)
        {
            try
            {
                // 标题
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(0f, 0f, inRect.width, 30f), WindowTitle);
                Text.Font = GameFont.Small;

                // 顶部提示：自动排序模式下会警告手动调整将被覆盖
                TraitSortMode mode = Qing_Mod.Settings?.traitSortMode ?? TraitSortMode.None;
                bool autoMode = mode == TraitSortMode.RarityHighToLow || mode == TraitSortMode.RarityLowToHigh;
                GUI.color = autoMode ? new Color(1f, 0.65f, 0.45f) : new Color(0.7f, 0.9f, 0.7f);
                Widgets.Label(new Rect(0f, 34f, inRect.width, 36f),
                    autoMode ? "QING_TraitManual_AutoWarn".Translate() : "QING_TraitManual_Hint".Translate());
                GUI.color = Color.white;

                // 列表区域
                float top = 78f;
                float bottom = CloseButSize.y + 10f;
                Rect outRect = new(0f, top, inRect.width, Mathf.Max(50f, inRect.height - top - bottom));

                RebuildList();

                float contentHeight = CalculateScrollHeight(displayTraits.Count * RowHeight, outRect.height);
                Rect viewRect = new(0f, 0f, outRect.width - 16f, contentHeight);

                Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
                try
                {
                    for (int i = 0; i < displayTraits.Count; i++)
                    {
                        Rect rowRect = new(0f, i * RowHeight, viewRect.width, RowHeight);
                        DrawRow(rowRect, i);
                    }
                }
                finally
                {
                    // 强制保证 Begin/End 配对，避免其它 mod 抛异常时污染滚动视图状态
                    Widgets.EndScrollView();
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 手动排序窗口绘制失败: {ex.Message}");
            }
        }

        /// <summary> 重建显示列表（按 allTraits 物理顺序，排除被抑制的基因特性） </summary>
        private void RebuildList()
        {
            displayTraits.Clear();
            List<Trait> all = pawn?.story?.traits?.allTraits;
            if (all == null) return;

            for (int i = 0; i < all.Count; i++)
            {
                Trait trait = all[i];
                if (trait == null) continue;
                if (trait.sourceGene != null && trait.Suppressed) continue;
                displayTraits.Add(trait);
            }
        }

        /// <summary> 绘制单行：稀有度标签 + 特性名 + 右侧 ▲▼ 按钮 </summary>
        private void DrawRow(Rect rowRect, int index)
        {
            Trait trait = displayTraits[index];

            // 隔行底色，便于区分行
            if (index % 2 == 1)
            {
                Widgets.DrawLightHighlight(rowRect);
            }

            RarityType rarity = TraitSortingPatch.GetRarityForSorting(trait.def, trait.Degree);
            string rarityTag = rarity == RarityType.Unset ? "-" : rarity.ToString();

            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = new Color(0.75f, 0.75f, 0.75f);
            Widgets.Label(new Rect(rowRect.x + 6f, rowRect.y, 34f, rowRect.height), rarityTag);
            GUI.color = Color.white;

            // 特性名本身已由模组按稀有度上色；右侧需给箭头按钮留出空间
            string traitLabel = trait.CurrentData?.label?.CapitalizeFirst() ?? trait.def?.LabelCap ?? "";
            Widgets.Label(
                new Rect(rowRect.x + 44f, rowRect.y, rowRect.width - 44f - ArrowAreaWidth, rowRect.height),
                traitLabel);
            Text.Anchor = TextAnchor.UpperLeft;

            // 右侧的 ▲▼ 按钮：上移 / 下移当前特性在 allTraits 中的物理位置
            float buttonY = rowRect.y + (rowRect.height - ArrowButtonSize) * 0.5f;
            Rect upRect = new(rowRect.xMax - ArrowAreaWidth + 4f, buttonY, ArrowButtonSize, ArrowButtonSize);
            Rect downRect = new(rowRect.xMax - ArrowButtonSize - 4f, buttonY, ArrowButtonSize, ArrowButtonSize);

            bool canMoveUp = index > 0;
            bool canMoveDown = index < displayTraits.Count - 1;

            // 首行的 ▲ 与末行的 ▼ 置灰不可用
            if (!canMoveUp) GUI.color = new Color(1f, 1f, 1f, 0.35f);
            if (Widgets.ButtonText(upRect, "▲", active: canMoveUp) && canMoveUp)
            {
                MoveTrait(index, -1);
            }
            GUI.color = Color.white;

            if (!canMoveDown) GUI.color = new Color(1f, 1f, 1f, 0.35f);
            if (Widgets.ButtonText(downRect, "▼", active: canMoveDown) && canMoveDown)
            {
                MoveTrait(index, 1);
            }
            GUI.color = Color.white;
        }

        /// <summary>
        /// 把 displayIndex 处的特性与相邻（direction = -1 上移 / +1 下移）特性交换物理位置。
        /// 通过“两项在 allTraits 中的真实下标”直接互换实现，避免被抑制的基因特性干扰。
        /// </summary>
        private void MoveTrait(int displayIndex, int direction)
        {
            try
            {
                int targetIndex = displayIndex + direction;
                if (targetIndex < 0 || targetIndex >= displayTraits.Count) return;

                List<Trait> all = pawn?.story?.traits?.allTraits;
                if (all == null) return;

                Trait a = displayTraits[displayIndex];
                Trait b = displayTraits[targetIndex];

                int ia = all.IndexOf(a);
                int ib = all.IndexOf(b);
                if (ia < 0 || ib < 0) return;

                // 互换二者在 allTraits 中的位置，其余元素保持不动
                (all[ia], all[ib]) = (all[ib], all[ia]);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] 手动排序移动特性失败: {ex.Message}");
            }
        }
    }
}

using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 特性标签编辑器：给某个特性勾选「玩家自定义标签」。
    /// </summary>
    /// <remarks>
    /// 【为什么只编辑手动标签】
    /// 一个特性的标签有两个来源：
    ///   ① 作者在 XML 里预置的分类（QING_TraitTagDef.traitDefNames / TraitPoolTagsExtension）
    ///   ② 玩家在游戏里手动打上的标签（存进 ModSettings）
    /// 两者叠加生效，但归属语义不同：预设是「作者定的口径」，不该被玩家在这儿取消掉
    /// （否则玩家取消后 XML 通路又会把它加回来，表现为「点了没反应」）。
    /// 所以本对话框只读写第 ② 层，并在顶部明确说明这一点。
    ///
    /// 【粒度】
    /// 按 TraitDef 归属，不分等级 —— 「乐观」的 +1/+2 是同一类东西，
    /// 玩家没有理由只在某个等级上打标签。
    /// </remarks>
    public class Dialog_TraitTagEditor : Window
    {
        private readonly TraitDef traitDef;
        private readonly IReadOnlyList<TraitPool.QING_TraitTagDef> tags;
        private readonly HashSet<string> selected;
        private Vector2 scrollPosition = Vector2.zero;

        public override Vector2 InitialSize => new(540f, 480f);

        public Dialog_TraitTagEditor(TraitDef traitDef)
        {
            this.traitDef = traitDef;

            // 内置标签 + 玩家自定义标签，已按 displayPriority 排好
            tags = TraitPool.TraitPoolRegistry.GetAllTagsSorted();

            // 初始勾选态 = 合并层（XML / DefModExtension 预置 + 玩家手动）
            //
            // ★ 这里必须取合并层，不能只取玩家手动层：
            //   保存时走 TraitPoolUserTags.SetAssignedTags，它会把 overrideXml 置 true 并整体覆盖。
            //   若初始态漏掉了预置标签，玩家只要点一下「保存」，预置归属就会被连带清空。
            //   GetTagsFor 返回的是注册表内部缓存集合，必须复制一份再交给 UI 增删。
            selected = new HashSet<string>(TraitPool.TraitPoolRegistry.GetTagsFor(traitDef));

            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = true;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            float y = 0f;

            // ── 标题：特性名 ──
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, inRect.width, 32f), traitDef?.LabelCap ?? string.Empty);
            Text.Font = GameFont.Small;
            y += 36f;

            // ── 说明：解释「预设标签不在此处」 ──
            GUI.color = Color.gray;
            Widgets.Label(new Rect(0f, y, inRect.width, 44f), "QING_TraitTag_EditorIntro".Translate());
            GUI.color = Color.white;
            y += 48f;

            // ── 标签列表 ──
            Rect listRect = new(0f, y, inRect.width, inRect.height - y - 44f);
            if (tags.Count == 0)
            {
                Widgets.Label(listRect, "QING_TraitTag_NoTags".Translate());
            }
            else
            {
                Rect viewRect = new(0f, 0f, listRect.width - 20f, tags.Count * 32f);
                Widgets.BeginScrollView(listRect, ref scrollPosition, viewRect);

                for (int i = 0; i < tags.Count; i++)
                {
                    TraitPool.QING_TraitTagDef tag = tags[i];
                    if (tag?.defName.NullOrEmpty() != false)
                    {
                        continue;
                    }

                    Rect row = new(0f, i * 32f, viewRect.width, 32f);

                    // 色块
                    Rect swatchRect = new(row.x, row.y + 8f, 16f, 16f);
                    Widgets.DrawBoxSolid(swatchRect, tag.GetColor());
                    Widgets.DrawBox(swatchRect, 1);

                    // 勾选框
                    bool isChecked = selected.Contains(tag.defName);
                    Rect checkRect = new(row.x + 26f, row.y + 4f, row.width - 26f, 24f);
                    Widgets.CheckboxLabeled(checkRect, tag.LabelCap, ref isChecked);

                    // 即点即生效：不再走「先勾一批，再点保存」的批量提交
                    // 这样二级按钮弹出来就是一个纯开关列表，点一下亮、再点一下灰
                    if (isChecked != selected.Contains(tag.defName))
                    {
                        if (isChecked)
                        {
                            selected.Add(tag.defName);
                        }
                        else
                        {
                            selected.Remove(tag.defName);
                        }

                        TraitPool.TraitPoolUserTags.SetAssignedTags(traitDef?.defName, selected);
                        SoundDefOf.Click.PlayOneShotOnCamera(null);
                    }
                }

                Widgets.EndScrollView();
            }

            // ── 底部按钮：改动已经实时写盘，这里只需要一个关闭 ──
            Rect buttonRow = new(0f, inRect.height - 34f, inRect.width, 34f);
            Rect closeRect = new(buttonRow.xMax - 140f, buttonRow.y, 140f, 34f);

            if (Widgets.ButtonText(closeRect, "CloseButton".Translate()))
            {
                Close();
            }
        }
    }
}

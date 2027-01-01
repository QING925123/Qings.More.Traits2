using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 词条说明书的 CompProperties（组件属性定义）
    /// </summary>
    public class CompProperties_GlossaryBook : CompProperties
    {
        public CompProperties_GlossaryBook()
        {
            compClass = typeof(ThingComp_GlossaryBook);
        }
    }

    /// <summary>
    /// 词条说明书的 ThingComp（游戏内组件）
    /// 选中物品时在底部显示「阅读」Gizmo，点击打开说明书窗口
    /// </summary>
    public class ThingComp_GlossaryBook : ThingComp
    {
        /// <summary>
        /// 提供额外的 Gizmo 按钮
        /// </summary>
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            // 阅读按钮
            yield return new Command_Action
            {
                defaultLabel = "QING_GlossaryBook_ReadLabel".Translate(),
                defaultDesc = "QING_GlossaryBook_ReadDesc".Translate(),
                icon = BookArt.Read ?? BookArt.Cover ?? TexButton.Search,
                action = () =>
                {
                    Find.WindowStack.Add(new Window_GlossaryBook());
                }
            };
        }
    }
}

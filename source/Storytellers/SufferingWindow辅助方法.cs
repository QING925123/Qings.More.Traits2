using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits;

namespace QING_Traits.Storytellers
{
    public partial class SufferingWindow : Window
    {
        #region 辅助方法
        private void DrawStatValue(Rect rect, string label, string value)
        {
            Rect labelRect = new(rect.x, rect.y, rect.width * 0.6f, rect.height);
            Rect valueRect = new(rect.x + rect.width * 0.6f, rect.y, rect.width * 0.4f, rect.height);
            Widgets.Label(labelRect, label);
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(valueRect, value);
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private string GetTimeString(int tick)
        {
            return "苦难值";
        }

        private string GetRecordTypeLabel(SufferingRecordType type)
        {
            return type switch
            {
                SufferingRecordType.DailyTrait => "QING_Suffering_Type_DailyTrait".Translate(),
                SufferingRecordType.Injury => "QING_Suffering_Type_Injury".Translate(),
                SufferingRecordType.Breakdown => "QING_Suffering_Type_Breakdown".Translate(),
                SufferingRecordType.Death => "QING_Suffering_Type_Death".Translate(),
                SufferingRecordType.Kidnapped => "QING_Suffering_Type_Kidnapped".Translate(),
                SufferingRecordType.FamilyLoss => "QING_Suffering_Type_FamilyLoss".Translate(),
                SufferingRecordType.Illness => "QING_Suffering_Type_Illness".Translate(),
                SufferingRecordType.Challenge => "QING_Suffering_Type_Challenge".Translate(),
                _ => type.ToString()
            };
        }
        #endregion
    }
}

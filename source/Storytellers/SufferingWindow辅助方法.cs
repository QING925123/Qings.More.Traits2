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
                SufferingRecordType.Death => "QING_Suffering_Type_Death".Translate(),
                SufferingRecordType.FamilyLoss => "QING_Suffering_Type_FamilyLoss".Translate(),
                SufferingRecordType.Illness => "QING_Suffering_Type_Illness".Translate(),
                SufferingRecordType.BuildingDestroyed => "QING_Suffering_Type_BuildingDestroyed".Translate(),
                SufferingRecordType.Raid => "QING_Suffering_Type_Raid".Translate(),
                SufferingRecordType.MechCluster => "QING_Suffering_Type_MechCluster".Translate(),
                SufferingRecordType.AnimalDeath => "QING_Suffering_Type_AnimalDeath".Translate(),
                SufferingRecordType.AnimalSick => "QING_Suffering_Type_AnimalSick".Translate(),
                SufferingRecordType.PrisonerEscape => "QING_Suffering_Type_PrisonerEscape".Translate(),
                SufferingRecordType.Airstrike => "QING_Suffering_Type_Airstrike".Translate(),
                SufferingRecordType.RiskyGamble => "QING_Suffering_Type_RiskyGamble".Translate(),
                SufferingRecordType.ThreatLevelIncrease => "QING_Suffering_Type_ThreatLevelIncrease".Translate(),
                SufferingRecordType.RewardRefused => "QING_Suffering_Type_RewardRefused".Translate(),
                SufferingRecordType.NewBTrait => "QING_Suffering_Type_NewBTrait".Translate(),
                _ => type.ToString()
            };
        }
        #endregion
    }
}

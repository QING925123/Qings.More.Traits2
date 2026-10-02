using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 建筑
    /// 消耗储存区中的兑换货币，物品通过轨道运输仓投送
    /// </summary>
    public class Building_TraitTradeStation : Building
    {
        #region Gizmo交互

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            CompPowerTrader power = GetComp<CompPowerTrader>();
            bool hasPower = power == null || power.PowerOn;

            Command_Action cmd = new()
            {
                defaultLabel = "QING_TraitTradeStation_OpenLabel".Translate(),
                defaultDesc = "QING_TraitTradeStation_OpenDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Trade", true),
                action = OpenTradeWindow,
            };

            if (!hasPower)
            {
                cmd.Disable("CommandTradeDesc".Translate());
            }

            yield return cmd;
        }

        private void OpenTradeWindow()
        {
            Find.WindowStack.Add(new Window_TraitTradeStation());
        }

        #endregion
    }
}

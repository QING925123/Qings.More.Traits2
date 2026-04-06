using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 占位类 - 用于兼容旧存档
    /// 原来的 GameComponent_TraitOrderManager 已被删除，但旧存档可能还包含该类的数据
    /// 此类仅用于存档加载时避免报错，不做任何实际功能
    /// </summary>
    public class GameComponent_TraitOrderManager : GameComponent
    {
        // 旧存档中的字段（必须保留以兼容）
        private Dictionary<string, int> pawnSortModes = new Dictionary<string, int>();
        private Dictionary<string, List<string>> pawnTraitOrders = new Dictionary<string, List<string>>();

        public GameComponent_TraitOrderManager()
        {
        }

        public GameComponent_TraitOrderManager(Game game)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            
            // 读取/写入旧数据以保持存档兼容性
            Scribe_Collections.Look(ref pawnSortModes, "pawnSortModes", LookMode.Value, LookMode.Value);
            Scribe_Collections.Look(ref pawnTraitOrders, "pawnTraitOrders", LookMode.Value, LookMode.Value);
        }
    }
}

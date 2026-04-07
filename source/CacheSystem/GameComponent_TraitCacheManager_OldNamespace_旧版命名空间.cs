using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性缓存管理器 - [已废弃] 占位类（旧版命名空间）
    /// 
    /// 此类仅用于向后兼容旧存档。
    /// 某些旧存档中可能使用 QING_Traits 命名空间（无 CacheSystem）
    /// 
    /// 注意：实际功能已整合到 QING_TraitCache 静态类中
    /// </summary>
    public class GameComponent_TraitCacheManager : GameComponent
    {
        public List<Pawn> cachedPawns = new List<Pawn>();
        public Dictionary<string, bool> traitCacheData = new Dictionary<string, bool>();

        public GameComponent_TraitCacheManager()
        {}

        public GameComponent_TraitCacheManager(Game game)
        {}

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref cachedPawns, "cachedPawns", LookMode.Reference);
            if (traitCacheData == null) traitCacheData = new Dictionary<string, bool>();
        }

        public override void FinalizeInit()
        {
        }

        public override void LoadedGame()
        {
        }

        public override void GameComponentTick()
        {
        }

        public override void GameComponentUpdate()
        {
        }
    }
}

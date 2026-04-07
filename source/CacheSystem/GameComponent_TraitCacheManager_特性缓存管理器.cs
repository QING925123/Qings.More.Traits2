using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.CacheSystem
{
    /// <summary>
    /// 特性缓存管理器 - [已废弃] 占位类
    /// 
    /// 此类仅用于向后兼容旧存档。
    /// 原来的功能已完全整合到 QING_TraitCache 静态类中。
    /// 
    /// 为什么保留：
    /// - 旧存档中可能保存了此GameComponent的实例
    /// - 删除此类会导致旧存档无法加载
    /// - 此类现在不做任何事情，仅作为空壳存在
    /// </summary>
    public class GameComponent_TraitCacheManager : GameComponent
    {
        // 保持与旧版本一致的字段声明（存档兼容性）
        public List<Pawn> cachedPawns = new List<Pawn>();
        public Dictionary<string, bool> traitCacheData = new Dictionary<string, bool>();

        // 无参数构造函数
        public GameComponent_TraitCacheManager()
        {}

        // 带 Game 参数的构造函数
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

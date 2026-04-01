using RimWorld;
using Verse;
using QING_Traits.Utilities;

namespace QING_Traits
{
    /// <summary>
    /// 游戏组件 - 特性缓存管理器
    /// 负责管理特性缓存的生命周期，确保在适当的时机清理缓存
    /// </summary>
    public class GameComponent_TraitCacheManager : GameComponent
    {
        /// <summary>
        /// 无参构造函数
        /// </summary>
        public GameComponent_TraitCacheManager()
        {
        }

        /// <summary>
        /// 带 Game 参数的构造函数
        /// </summary>
        /// <param name="game">游戏实例</param>
        public GameComponent_TraitCacheManager(Game game)
        {
            if (game == null)
            {
                Log.Warning("[TraitCacheManager] game 参数为 null");
                return;
            }
        }

        /// <summary>
        /// 游戏初始化完成时调用
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            
            // 游戏初始化时清理所有缓存
            TraitCacheSystem.ClearAllCaches();
            
            // 清理所有注册的Pawn
            TraitBatchProcessor.ClearAllRegisteredPawns();
            
            // 清理所有事件触发记录
            EventManager.ClearAllEventRecords();
        }

        /// <summary>
        /// 游戏加载后调用
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            
            // 加载后清理所有缓存，确保缓存状态正确
            TraitCacheSystem.ClearAllCaches();
            
            // 清理所有注册的Pawn
            TraitBatchProcessor.ClearAllRegisteredPawns();
            
            // 清理所有事件触发记录
            EventManager.ClearAllEventRecords();
        }

        /// <summary>
        /// 每帧调用
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();
            
            // 每帧检查并清理无效的缓存项
            CleanupInvalidCaches();
            
            // 每帧处理特性批量效果
            TraitBatchProcessor.ProcessBatch();
            
            // 每帧清理无效的事件触发记录
            EventManager.CleanupEventRecords();
        }

        /// <summary>
        /// 清理无效的缓存项
        /// </summary>
        private void CleanupInvalidCaches()
        {
            // 调用 TraitCacheSystem 的清理方法
            TraitCacheSystem.CleanupInvalidCaches();
        }
    }
}


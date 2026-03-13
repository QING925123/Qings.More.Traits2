using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 虚拟的 GameComponent_QingTraits 类
    /// 用于解决存档加载错误，当旧框架被移除后，存档中仍然存在对该类的引用
    /// </summary>
    public class GameComponent_QingTraits : GameComponent
    {
        // 这些字段与旧框架的 GameComponent_QingTraits 保持一致，确保存档加载时不会出错
        public List<Pawn> pawns = new List<Pawn>();
        public Dictionary<string, int> nextTriggerTicksData = new Dictionary<string, int>();
        public Dictionary<string, int> traitAbilityCountsData = new Dictionary<string, int>();
        public Dictionary<string, int> lastKillTicksData = new Dictionary<string, int>();

        // 无参数构造函数，用于某些情况下的实例化
        public GameComponent_QingTraits()
        {}

        // 带 Game 参数的构造函数，这是 GameComponent 通常需要的
        public GameComponent_QingTraits(Game game)
        {}

        /// <summary>
        /// 暴露数据以确保存档加载时不会出错
        /// </summary>
        public override void ExposeData()
        {
            // 暴露 pawns 列表
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
            
            // 对于字典，我们不使用 Scribe_Collections.Look，而是直接跳过它们
            // 因为存档中的字典可能为空，导致 "Cannot fill dictionary because there are no keys" 错误
            // 我们只需要确保这些字典不为 null 即可
            if (nextTriggerTicksData == null) nextTriggerTicksData = new Dictionary<string, int>();
            if (traitAbilityCountsData == null) traitAbilityCountsData = new Dictionary<string, int>();
            if (lastKillTicksData == null) lastKillTicksData = new Dictionary<string, int>();
            
            // 注意：我们故意不暴露字典数据，因为它们在旧框架中已经不再使用
            // 这样可以避免空字典导致的错误
        }

        /// <summary>
        /// 空实现，不执行任何操作
        /// </summary>
        public override void GameComponentTick()
        {
            // 空实现，不执行任何操作
        }

        /// <summary>
        /// 空实现，不执行任何操作
        /// </summary>
        public override void GameComponentUpdate()
        {
            // 空实现，不执行任何操作
        }

        /// <summary>
        /// 空实现，不执行任何操作
        /// </summary>
        public override void FinalizeInit()
        {
            // 空实现，不执行任何操作
        }

        /// <summary>
        /// 空实现，不执行任何操作
        /// </summary>
        public override void LoadedGame()
        {
            // 空实现，不执行任何操作
        }

        /// <summary>
        /// 空实现，不执行任何操作
        /// </summary>
        public override void StartedNewGame()
        {
            // 空实现，不执行任何操作
        }
    }
}
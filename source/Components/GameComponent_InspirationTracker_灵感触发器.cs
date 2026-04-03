using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 灵感触发配置
    /// 定义特定特性可以触发的灵感类型和触发概率
    /// </summary>
    public class InspirationTriggerConfig
    {
        /// <summary>
        /// 关联的特性定义
        /// </summary>
        public TraitDef traitDef;

        /// <summary>
        /// 可触发的灵感类型列表
        /// </summary>
        public List<InspirationDef> inspirationDefs = new List<InspirationDef>();

        /// <summary>
        /// 触发概率（0.0-1.0）
        /// </summary>
        public float triggerChance = 0.05f;

        /// <summary>
        /// 检测间隔（Tick数）
        /// 默认为1天（60000 Tick）
        /// </summary>
        public int checkInterval = 60000;

        /// <summary>
        /// 是否忽略心情要求
        /// true = 即使心情不好也能触发
        /// false = 需要心情足够好才能触发
        /// </summary>
        public bool ignoreMoodRequirement = false;
    }

    /// <summary>
    /// 灵感触发器 - 管理特定特性的灵感随机触发
    /// 用于支持活力充沛类特性的灵感系统
    /// </summary>
    public class GameComponent_InspirationTracker : GameComponent
    {
        /// <summary>
        /// 全局单例访问
        /// </summary>
        public static GameComponent_InspirationTracker Instance { get; private set; }

        /// <summary>
        /// 灵感触发配置列表
        /// </summary>
        private List<InspirationTriggerConfig> triggerConfigs = new List<InspirationTriggerConfig>();

        /// <summary>
        /// 上次检测时间记录（特性Def -> 上次检测Tick）
        /// </summary>
        private Dictionary<TraitDef, int> lastCheckTicks = new Dictionary<TraitDef, int>();

        /// <summary>
        /// 默认检测间隔（Tick）
        /// </summary>
        private const int DefaultCheckInterval = 60000;

        /// <summary>
        /// 构造函数
        /// </summary>
        public GameComponent_InspirationTracker(Game game)
        {
            Instance = this;
            InitializeDefaultConfigs();
        }

        /// <summary>
        /// 初始化默认配置
        /// 可以在这里预设一些特性的灵感触发配置
        /// </summary>
        private void InitializeDefaultConfigs()
        {
            // 示例：活力充沛特性可以触发狂热工作灵感
            // 注意：这里只是框架，实际特性需要通过XML或代码注册
            // triggerConfigs.Add(new InspirationTriggerConfig
            // {
            //     traitDef = TraitDef.Named("QING_Peppy"),
            //     inspirationDefs = new List<InspirationDef> { InspirationDefOf.Frenzy_Go },
            //     triggerChance = 0.05f,
            //     checkInterval = 60000,
            //     ignoreMoodRequirement = true
            // });
        }

        /// <summary>
        /// 注册灵感触发配置
        /// </summary>
        /// <param name="config">配置</param>
        public void RegisterConfig(InspirationTriggerConfig config)
        {
            if (config?.traitDef == null || config.inspirationDefs == null || config.inspirationDefs.Count == 0)
                return;

            // 检查是否已存在相同特性的配置
            var existing = triggerConfigs.FirstOrDefault(c => c.traitDef == config.traitDef);
            if (existing != null)
            {
                triggerConfigs.Remove(existing);
            }

            triggerConfigs.Add(config);

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                Log.Message($"[InspirationTracker] 注册灵感触发配置: {config.traitDef.defName}, 概率: {config.triggerChance}");
            }
        }

        /// <summary>
        /// 每帧更新
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();

            // 只在游戏运行时处理
            if (Current.ProgramState != ProgramState.Playing) return;

            // 遍历所有配置进行检测
            foreach (var config in triggerConfigs)
            {
                if (config?.traitDef == null) continue;

                // 检查是否到达检测间隔
                if (!ShouldCheck(config)) continue;

                // 更新检测时间
                lastCheckTicks[config.traitDef] = GenTicks.TicksGame;

                // 执行灵感触发检测
                ProcessInspirationTrigger(config);
            }
        }

        /// <summary>
        /// 检查是否应该进行检测
        /// </summary>
        private bool ShouldCheck(InspirationTriggerConfig config)
        {
            int currentTick = GenTicks.TicksGame;
            int interval = config.checkInterval > 0 ? config.checkInterval : DefaultCheckInterval;

            if (!lastCheckTicks.TryGetValue(config.traitDef, out int lastTick))
            {
                lastCheckTicks[config.traitDef] = currentTick;
                return false;
            }

            return currentTick - lastTick >= interval;
        }

        /// <summary>
        /// 处理灵感触发
        /// </summary>
        private void ProcessInspirationTrigger(InspirationTriggerConfig config)
        {
            // 获取所有地图上拥有该特性的殖民者
            var maps = Find.Maps;
            if (maps == null) return;

            foreach (var map in maps)
            {
                if (map?.mapPawns == null) continue;

                var colonists = map.mapPawns.FreeColonistsSpawned;
                if (colonists == null) continue;

                foreach (var pawn in colonists)
                {
                    if (pawn?.story?.traits == null) continue;

                    // 检查是否拥有该特性
                    if (!pawn.story.traits.HasTrait(config.traitDef)) continue;

                    // 检查心情要求
                    if (!config.ignoreMoodRequirement)
                    {
                        float moodLevel = pawn.needs?.mood?.CurLevelPercentage ?? 0f;
                        if (moodLevel < 0.5f) continue; // 心情低于50%不触发
                    }

                    // 概率检测
                    if (!Rand.Chance(config.triggerChance)) continue;

                    // 随机选择一个灵感类型
                    var inspirationDef = config.inspirationDefs.RandomElementWithFallback();
                    if (inspirationDef == null) continue;

                    // 尝试触发灵感
                    TryStartInspiration(pawn, inspirationDef);
                }
            }
        }

        /// <summary>
        /// 尝试为角色触发灵感
        /// </summary>
        private void TryStartInspiration(Pawn pawn, InspirationDef inspirationDef)
        {
            if (pawn?.mindState?.inspirationHandler == null) return;

            // 检查是否已经有灵感
            if (pawn.mindState.inspirationHandler.Inspired) return;

            // 尝试开始灵感
            bool success = pawn.mindState.inspirationHandler.TryStartInspiration(inspirationDef, null, true);

            if (success && Qing_Mod.Settings?.ShowDebugLog == true)
            {
                Log.Message($"[InspirationTracker] 为 {pawn.LabelShort} 触发灵感: {inspirationDef.defName}");
            }
        }

        /// <summary>
        /// 序列化/反序列化数据（用于存档支持）
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();

            // 注意：triggerConfigs 不需要序列化，因为它会在初始化时重新注册
            // lastCheckTicks 也不需要序列化，因为它是临时的检测记录

            // 确保字典不为 null
            if (lastCheckTicks == null)
            {
                lastCheckTicks = new Dictionary<TraitDef, int>();
            }
        }

        /// <summary>
        /// 游戏初始化完成时调用
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            Instance = this;

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                Log.Message($"[InspirationTracker] 初始化完成，当前配置数: {triggerConfigs.Count}");
            }
        }

        /// <summary>
        /// 游戏加载后调用
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            Instance = this;

            if (Qing_Mod.Settings?.ShowDebugLog == true)
            {
                Log.Message($"[InspirationTracker] 存档加载完成，当前配置数: {triggerConfigs.Count}");
            }
        }

        #region 静态访问方法

        /// <summary>
        /// 获取灵感触发器实例
        /// </summary>
        public static GameComponent_InspirationTracker GetTracker()
        {
            if (Instance == null && Current.Game != null)
            {
                Instance = Current.Game.GetComponent<GameComponent_InspirationTracker>();
            }
            return Instance;
        }

        /// <summary>
        /// 静态方法：注册灵感触发配置
        /// </summary>
        public static void Register(InspirationTriggerConfig config)
        {
            var tracker = GetTracker();
            tracker?.RegisterConfig(config);
        }

        /// <summary>
        /// 静态方法：为特性注册灵感触发
        /// </summary>
        /// <param name="traitDef">特性定义</param>
        /// <param name="inspirationDef">灵感定义</param>
        /// <param name="triggerChance">触发概率</param>
        /// <param name="checkInterval">检测间隔</param>
        /// <param name="ignoreMoodRequirement">是否忽略心情要求</param>
        public static void RegisterForTrait(TraitDef traitDef, InspirationDef inspirationDef, 
            float triggerChance = 0.05f, int checkInterval = 60000, bool ignoreMoodRequirement = false)
        {
            var config = new InspirationTriggerConfig
            {
                traitDef = traitDef,
                inspirationDefs = new List<InspirationDef> { inspirationDef },
                triggerChance = triggerChance,
                checkInterval = checkInterval,
                ignoreMoodRequirement = ignoreMoodRequirement
            };
            Register(config);
        }

        #endregion
    }
}

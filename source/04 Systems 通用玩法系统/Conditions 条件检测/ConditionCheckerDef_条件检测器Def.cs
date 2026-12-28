using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测器Def
    /// 支持通过XML配置条件检测器
    /// </summary>
    public class ConditionCheckerDef : Def
    {
        /// <summary>
        /// 检测器实例
        /// </summary>
        public ConditionCheckerBase checker;

        /// <summary>
        /// 检测器类名（用于XML配置）
        /// </summary>
        public string checkerClass;
        public List<QING_CheckerParameter> checkerParameters;

        /// <summary>
        /// 检测频率
        /// </summary>
        public CheckFrequency frequency = CheckFrequency.Daily;

        /// <summary>
        /// 自定义检测间隔（ticks）
        /// </summary>
        public int customInterval = 60000;

        /// <summary>
        /// 冷却时间（ticks）
        /// </summary>
        public int cooldownTicks = 60000;

        /// <summary>
        /// 是否默认启用
        /// </summary>
        public bool enabledByDefault = true;

        #region 过滤条件配置

        /// <summary>
        /// 是否只检测殖民者
        /// </summary>
        public bool onlyColonists = false;

        /// <summary>
        /// 是否只检测囚犯
        /// </summary>
        public bool onlyPrisoners = false;

        /// <summary>
        /// 是否只检测敌人
        /// </summary>
        public bool onlyEnemies = false;

        /// <summary>
        /// 是否只检测人类
        /// </summary>
        public bool onlyHumanlike = true;

        /// <summary>
        /// 要求的派系Def
        /// </summary>
        public FactionDef requiredFaction;

        /// <summary>
        /// 要求的特性列表
        /// </summary>
        public List<TraitDef> requiredTraits;

        /// <summary>
        /// 禁止的特性列表
        /// </summary>
        public List<TraitDef> forbiddenTraits;

        /// <summary>
        /// 要求的种族列表
        /// </summary>
        public List<ThingDef> requiredRaces;

        /// <summary>
        /// 最小生物年龄
        /// </summary>
        public int minBiologicalAge = 0;

        /// <summary>
        /// 最大生物年龄
        /// </summary>
        public int maxBiologicalAge = int.MaxValue;

        #endregion

        #region 检测参数配置

        /// <summary>
        /// 目标Hediff（用于健康检测）
        /// </summary>
        public HediffDef targetHediff;

        /// <summary>
        /// 目标Thought（用于思想检测）
        /// </summary>
        public ThoughtDef targetThought;

        /// <summary>
        /// 目标需求（用于需求检测）
        /// </summary>
        public NeedDef targetNeed;

        /// <summary>
        /// 最小需求等级
        /// </summary>
        public float minNeedLevel = 0f;

        /// <summary>
        /// 最大需求等级
        /// </summary>
        public float maxNeedLevel = 1f;

        /// <summary>
        /// 目标房间属性（用于房间检测）
        /// </summary>
        public RoomStatDef targetRoomStat;

        /// <summary>
        /// 最小房间属性值
        /// </summary>
        public float minRoomStatValue = float.MinValue;

        /// <summary>
        /// 最大房间属性值
        /// </summary>
        public float maxRoomStatValue = float.MaxValue;

        /// <summary>
        /// 时间阈值（ticks，用于时间累计检测）
        /// </summary>
        public int timeThreshold = 0;

        #endregion

        /// <summary>
        /// 加载后处理
        /// </summary>
        public override void PostLoad()
        {
            base.PostLoad();

            // 这些参数引用其他 Def，等注册阶段交叉引用就绪后再解析，避免回退到通用检测器。
            if (CheckerParameterFactory.Handles(checkerClass)) return;

            // 如果没有配置检测器类，创建一个通用的检测器
            if (PawnBodyPartCheckerFactory.Handles(checkerClass))
                checker = PawnBodyPartCheckerFactory.Create(checkerClass, checkerParameters, defer: true);
            else
                checker ??= CreateDefaultChecker();

            // 配置检测器属性
            if (checker != null)
            {
                ConfigureChecker();
            }
        }

        /// <summary>
        /// 创建默认检测器
        /// </summary>
        private ConditionCheckerBase CreateDefaultChecker()
        {
            // 根据配置的参数类型创建对应的检测器
            if (targetHediff != null)
            {
                return new PawnHediffChecker
                {
                    TargetHediffDef = targetHediff
                };
            }

            if (targetThought != null)
            {
                return new PawnThoughtChecker
                {
                    TargetThoughtDef = targetThought
                };
            }

            if (targetNeed != null)
            {
                return new PawnNeedChecker
                {
                    TargetNeedDef = targetNeed,
                    MinLevel = minNeedLevel,
                    MaxLevel = maxNeedLevel
                };
            }

            if (targetRoomStat != null)
            {
                return new PawnRoomChecker
                {
                    TargetRoomStatDef = targetRoomStat,
                    MinValue = minRoomStatValue,
                    MaxValue = maxRoomStatValue
                };
            }

            // 默认返回一个通用检测器
            return new GenericConditionChecker();
        }

        /// <summary>
        /// 配置检测器属性
        /// </summary>
        internal void ConfigureChecker()
        {
            // 设置基本属性
            checker.IsEnabled = enabledByDefault;

            // 通过反射设置过滤条件
            // 这里使用一个简化的方式，直接设置基类的属性
            SetFilterProperties();
        }

        /// <summary>
        /// 设置过滤属性
        /// </summary>
        private void SetFilterProperties()
        {
            // 使用反射或直接类型转换设置属性
            // 由于基类属性是virtual的，子类可以重写
            // 这里我们创建一个配置包装器

            if (checker is ConfigurableConditionChecker configChecker)
            {
                configChecker.Configure(this);
            }
        }

        /// <summary>
        /// 获取检测器
        /// </summary>
        public T GetChecker<T>() where T : ConditionCheckerBase
        {
            return checker as T;
        }
    }

    /// <summary>
    /// 可配置的条件检测器基类
    /// 用于从Def配置创建的检测器
    /// </summary>
    public class ConfigurableConditionChecker : ConditionCheckerBase
    {
        protected ConditionCheckerDef def;

        public override string CheckerId => def?.defName ?? "Unknown";

        public override string Label => def?.label ?? CheckerId;

        public override string Description => def?.description ?? "";

        public override CheckFrequency Frequency => def?.frequency ?? CheckFrequency.Daily;

        public override int CustomInterval => def?.customInterval ?? 60000;

        public override int CooldownTicks => def?.cooldownTicks ?? 60000;

        public override bool OnlyColonists => def?.onlyColonists ?? false;

        public override bool OnlyPrisoners => def?.onlyPrisoners ?? false;

        public override bool OnlyEnemies => def?.onlyEnemies ?? false;

        public override bool OnlyHumanlike => def?.onlyHumanlike ?? true;

        public override FactionDef RequiredFactionDef => def?.requiredFaction;

        public override List<TraitDef> RequiredTraits => def?.requiredTraits;

        public override List<TraitDef> ForbiddenTraits => def?.forbiddenTraits;

        public override List<ThingDef> RequiredRaces => def?.requiredRaces;

        public override int MinBiologicalAge => def?.minBiologicalAge ?? 0;

        public override int MaxBiologicalAge => def?.maxBiologicalAge ?? int.MaxValue;

        /// <summary>
        /// 从Def配置
        /// </summary>
        public virtual void Configure(ConditionCheckerDef def)
        {
            this.def = def;
        }

        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 子类实现具体检测逻辑
            return false;
        }
    }

    /// <summary>
    /// 通用条件检测器
    /// 用于没有特定类型的检测
    /// </summary>
    public class GenericConditionChecker : ConfigurableConditionChecker
    {
        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 通用检测器默认返回false
            // 需要通过代码或子类实现具体逻辑
            return false;
        }
    }
}

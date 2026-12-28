using System;
using System.Collections.Generic;
using QING_Traits.ConditionCheckers;
using System.Linq;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 条件分类：用于事件驱动架构，将配置按触发条件类型分组到不同的事件桶中
    /// </summary>
    public enum ConditionCategory
    {
        /// <summary>无条件的静态配置（注册时一次性赋予）</summary>
        Static,
        /// <summary>征召状态变化时检查</summary>
        Draft,
        /// <summary>天气变化时检查</summary>
        Weather,
        /// <summary>游戏事件变化时检查</summary>
        GameCondition,
        /// <summary>Pawn位置/进出地图时检查（范围效果）</summary>
        Radius,
        /// <summary>击杀事件时检查</summary>
        Kill,
        /// <summary>需要持续监控的条件（心情/需求值/生病/明暗等），使用低频兜底轮询</summary>
        Continuous
    }

    /// <summary>
    /// 统一的检查器调用配置
    /// 由 HediffApplicationConfig.GetCheckerConfigs() 从快捷字段解析生成
    /// 包含检测器ID和可选参数，供 TraitHediffRuntimeInstance 遍历执行
    /// </summary>
    public class CheckerConfig
    {
        internal bool MixedParameters;
        /// <summary>
        /// 检测器ID（对应 ConditionCheckerRegistry 中注册的 CheckerId）
        /// </summary>
        public string CheckerId;

        /// <summary>
        /// 可选参数列表（key-value形式）
        /// 用于参数化检测器（如 PawnMood 的 minMood/maxMood 等）
        /// </summary>
        public List<QING_CheckerParameter> Parameters;
    }

    /// <summary>
    /// 特性健康状态扩展：允许在 XML 中配置特性绑定的健康状态
    /// 通过 <modExtensions> 方式配置，与 TraitAbilityExtension 保持统一风格
    /// </summary>
    public class TraitHediffExtension : DefModExtension
    {
        /// <summary>
        /// 特性绑定的健康状态应用列表
        /// 在XML中配置，当角色获得此特性时自动应用这些健康状态
        /// </summary>
        public List<HediffApplicationConfig> hediffApplications = [];
    }

    /// <summary>
    /// 健康状态应用配置类
    /// 新框架简化版配置
    /// </summary>
    public class HediffApplicationConfig
    {
        // ========== 基础配置 ==========

        /// <summary>
        /// 要应用的健康状态定义（必需）
        /// </summary>
        public HediffDef hediffDef;

        /// <summary>
        /// 是否立即赋予健康状态
        /// true = 特性获得时立即应用（默认）
        /// false = 不自动赋予，需要其他条件触发（如击杀、范围效果等）
        /// </summary>
        public bool applyImmediately = true;

        /// <summary>
        /// 是否只赋予一次（默认false）
        /// true = 健康状态只赋予一次，赋予成功后不再进行任何检查和赋予，即使状态消失也不会重新赋予
        /// false = 只要特性存在，就会持续检查并赋予健康状态，如果状态消失会重新赋予
        /// </summary>
        public bool applyOnce = false;

        // ========== 目标配置 ==========

        /// <summary>
        /// 是否影响小人自身
        /// </summary>
        public bool affectSelf = true;

        /// <summary>
        /// 影响半径（0表示无范围效果）
        /// </summary>
        public float effectRadius = 0f;

        /// <summary>
        /// 是否影响全图
        /// </summary>
        public bool affectWholeMap = false;

        /// <summary>
        /// 是否绘制连接线（仅在effectRadius > 0时生效）
        /// </summary>
        public bool drawConnectionLines = false;

        /// <summary>
        /// 目标过滤：仅影响机械族
        /// </summary>
        public bool onlyAffectMechanoids = false;

        /// <summary>
        /// 目标过滤：仅影响由本特性持有者控制的机械体
        /// true = 目标必须是机械族，且其监工（原版 Overseer 关系）就是特性持有者本人。
        /// 用于"该角色控制的机械体获得某状态"的特性：
        /// 非本人控制的机械体（无主机械体、其他机械师的机械体）既不会被赋予，也会在失效后被移除。
        /// 判定实现在 TraitHediffRuntimeInstance.IsValidTarget 中。
        /// </summary>
        public bool onlyOwnedMechanoids = false;

        /// <summary>
        /// 目标过滤：是否影响盟友
        /// </summary>
        public bool affectAllies = false;

        /// <summary>
        /// 目标过滤：是否影响敌人
        /// </summary>
        public bool affectEnemies = false;

        /// <summary>
        /// 目标过滤：是否影响动物
        /// </summary>
        public bool affectAnimals = false;

        /// <summary>
        /// 目标过滤：是否影响所有人
        /// </summary>
        public bool affectEveryone = false;

        /// <summary>
        /// 仅给囚犯
        /// </summary>
        public bool onlyGiveToPrisoners = false;

        /// <summary>
        /// 仅给奴隶
        /// </summary>
        public bool onlyGiveToSlaves = false;

        /// <summary>
        /// 不给囚犯
        /// </summary>
        public bool dontGiveToPrisoners = false;

        /// <summary>
        /// 不给奴隶
        /// </summary>
        public bool dontGiveToSlaves = false;

        // ========== 触发条件 ==========

        /// <summary>
        /// 是否仅在征召时生效
        /// </summary>
        public bool onlyWhenDrafted = false;

        /// <summary>
        /// 是否在击杀时触发
        /// </summary>
        public bool activateOnKill = false;

        /// <summary>
        /// 击杀对象必须是人类
        /// </summary>
        public bool killMustBeHumanlike = false;

        /// <summary>
        /// 击杀对象必须是动物
        /// </summary>
        public bool killMustBeAnimal = false;

        /// <summary>
        /// 击杀对象必须是机械
        /// </summary>
        public bool killMustBeMechanoid = false;

        /// <summary>
        /// 需要的特定天气列表
        /// </summary>
        public List<string> requiredWeathers;

        /// <summary>
        /// 仅在雨天
        /// </summary>
        public bool onlyDuringRain = false;

        /// <summary>
        /// 仅在晴天
        /// </summary>
        public bool onlyDuringClearWeather = false;

        /// <summary>
        /// 明暗条件：null=不限制, true=需要黑暗, false=需要明亮
        /// </summary>
        public bool? requireDarkness = null;

        // ========== 健康状态属性 ==========

        /// <summary>
        /// 持续时间（Tick数）
        /// -1 = 永久（默认）
        /// >0 = 指定持续时间
        /// 当 applyImmediately = false 时，必须设置此值才会生效
        /// </summary>
        public int durationTicks = -1;

        /// <summary>
        /// 范围效果Hediff的自动消失时间（Tick数）
        /// 当目标离开范围后，Hediff会在指定时间后自动消失
        /// 0 = 不使用自动消失（默认，由框架管理移除）
        /// >0 = 使用 HediffComp_Disappears 组件自动消失
        /// 例如：200 = 离开范围后约3.3秒消失
        /// </summary>
        public int hediffAutoDisappearTicks = 0;

        /// <summary>
        /// 检查间隔覆盖（Tick数）
        /// -1 = 使用默认检查间隔（默认）
        /// >0 = 使用指定的检查间隔
        /// 当 applyImmediately = false 时，按此间隔检查并赋予特性
        /// </summary>
        public int checkIntervalOverride = -1;

        /// <summary>
        /// 获得状态时的自定义提示消息（翻译key）
        /// 为空则不显示消息
        /// </summary>
        public string customHediffAddedMessage;

        /// <summary>
        /// 是否只提示一次消息（默认true）
        /// true = 每个目标只显示一次消息
        /// false = 每次获得状态都显示消息
        /// </summary>
        public bool showMessageOnce = true;

        /// <summary>
        /// 指定身体部位
        /// </summary>
        public BodyPartDef targetBodyPart;

        /// <summary>
        /// 是否随机身体部位
        /// </summary>
        public bool randomBodyPart = false;

        /// <summary>
        /// 来源死亡后是否移除该状态
        /// </summary>
        public bool removeAfterDeath = true;

        /// <summary>
        /// 适用的生长阶段列表（字符串形式，如"Adult", "Child"等）
        /// </summary>
        public List<string> developmentalStageStrings;

        // ========== 高级条件判断 ==========



        /// <summary>
        /// 需要的游戏事件列表（GameConditions的defName）
        /// </summary>
        public List<string> requiredGameConditions;

        /// <summary>
        /// 是否仅在生病时触发
        /// </summary>
        public bool onlyWhenSick = false;

        /// <summary>
        /// 需要的健康状态列表（HediffDef的defName）
        /// </summary>
        public List<string> requiredHediffs;

        /// <summary>
        /// 需要殖民地中存在的特性列表（TraitDef的defName）
        /// </summary>
        public List<string> requiredColonyTraits;



        /// <summary>
        /// 心情值最小值（-100到100）
        /// </summary>
        public float minMood = -101f;

        /// <summary>
        /// 心情值最大值（-100到100）
        /// </summary>
        public float maxMood = 101f;

        // ========== 需求值条件 ==========

        /// <summary>
        /// 目标需求定义（NeedDef的defName）
        /// </summary>
        public string targetNeedDef;

        /// <summary>
        /// 需求值最小值（0-1之间）
        /// </summary>
        public float minNeedLevel = -1f;

        /// <summary>
        /// 需求值最大值（0-1之间）
        /// </summary>
        public float maxNeedLevel = 2f;

        /// <summary>
        /// 是否检测低于最小值（如饥饿、疲惫等）
        /// </summary>
        public bool checkBelowMin = false;

        /// <summary>
        /// 条件检测器ID列表
        /// 通过ConditionCheckerRegistry管理的条件检测器
        /// </summary>
        public List<string> conditionCheckers = [];

        /// <summary>仅在查看特性说明时显示可量化的下限。默认关闭，读取进度不执行条件结算。</summary>
        public bool showCheckerProgress;

        /// <summary>
        /// 条件检测器参数列表（支持向检测器传递自定义参数）
        /// 格式：key-value形式，如mode=inSpace, specificBiome=Orbit等
        /// </summary>
        public List<QING_CheckerParameter> checkerParameters;

        // ========== 运行时缓存 ==========

        private List<DevelopmentalStage> cachedStages;

        /// <summary>
        /// 获取解析后的生长阶段列表
        /// </summary>
        public List<DevelopmentalStage> DevelopmentalStages
        {
            get
            {
                if (cachedStages == null && developmentalStageStrings != null)
                {
                    cachedStages = [];
                    foreach (var s in developmentalStageStrings)
                    {
                        if (System.Enum.TryParse<DevelopmentalStage>(s, true, out var stage))
                            cachedStages.Add(stage);
                    }
                }
                return cachedStages;
            }
        }

        /// <summary>
        /// 判定该配置项是否属于"有效配置"
        /// 至少配置了 hediffDef 才算有效
        /// </summary>
        public bool IsValid => hediffDef != null;

        /// <summary>
        /// 是否需要持续检查条件（有条件限制时需要Tick检查）
        /// 注意：范围效果(effectRadius/affectWholeMap)和击杀触发(activateOnKill)不在此列
        /// 它们有独立的处理逻辑
        ///
        /// 更新：新增 conditionCheckers 列表判断（支持高级条件检测器）
        /// </summary>
        public bool NeedsContinuousCheck =>
            onlyWhenDrafted ||
            onlyDuringRain ||
            onlyDuringClearWeather ||
            requireDarkness.HasValue ||
            (requiredWeathers != null && requiredWeathers.Count > 0) ||
            (requiredGameConditions != null && requiredGameConditions.Count > 0) ||
            onlyWhenSick ||
            (requiredHediffs != null && requiredHediffs.Count > 0) ||
            (requiredColonyTraits != null && requiredColonyTraits.Count > 0) ||
            minMood > -101f ||
            maxMood < 101f ||
            !string.IsNullOrEmpty(targetNeedDef) ||
            (conditionCheckers != null && conditionCheckers.Count > 0);  // 新增：条件检测器列表

        /// <summary>
        /// 是否是范围效果
        /// </summary>
        public bool IsRadiusEffect => effectRadius > 0 || affectWholeMap;

        /// <summary>
        /// 获取该配置的条件分类（用于事件驱动架构的事件桶分配）
        /// 决定该配置在什么事件触发时才需要被检查
        /// </summary>
        public ConditionCategory GetConditionCategory()
        {
            if (activateOnKill)
                return ConditionCategory.Kill;

            if (IsRadiusEffect)
                return ConditionCategory.Radius;

            if (onlyWhenDrafted)
                return ConditionCategory.Draft;

            if (onlyDuringRain || onlyDuringClearWeather ||
                (requiredWeathers != null && requiredWeathers.Count > 0))
                return ConditionCategory.Weather;

            if (requiredGameConditions != null && requiredGameConditions.Count > 0)
                return ConditionCategory.GameCondition;

            if (!NeedsContinuousCheck && applyImmediately)
                return ConditionCategory.Static;

            return ConditionCategory.Continuous;
        }

        /// <summary>
        /// 获取该配置涉及的所有条件类别（用于多桶注册）
        /// 当配置同时有多种条件类型时（如 onlyWhenDrafted + effectRadius），
        /// 需要同时注册到多个事件桶中，确保所有相关事件都能触发检查
        /// </summary>
        public List<ConditionCategory> GetAllConditionCategories()
        {
            if (_allConditionCategories != null) return _allConditionCategories;

            var categories = new List<ConditionCategory>();
            _allConditionCategories = categories;

            if (activateOnKill)
            {
                categories.Add(ConditionCategory.Kill);
                return categories;
            }

            if (IsRadiusEffect)
                categories.Add(ConditionCategory.Radius);

            if (onlyWhenDrafted)
                categories.Add(ConditionCategory.Draft);

            if (onlyDuringRain || onlyDuringClearWeather ||
                (requiredWeathers != null && requiredWeathers.Count > 0))
                categories.Add(ConditionCategory.Weather);

            if (requiredGameConditions != null && requiredGameConditions.Count > 0)
                categories.Add(ConditionCategory.GameCondition);

            if (categories.Count == 0)
            {
                if (!NeedsContinuousCheck && applyImmediately)
                    categories.Add(ConditionCategory.Static);
                else
                    categories.Add(ConditionCategory.Continuous);
            }
            else if (NeedsContinuousCheck)
            {
                if (!categories.Contains(ConditionCategory.Continuous))
                    categories.Add(ConditionCategory.Continuous);
            }

            return categories;
        }

        // ========== 统一检测器解析 ==========

        /// <summary>
        /// 缓存的检测器解析结果（惰性初始化，只计算一次）
        /// 将快捷字段（onlyWhenDrafted、minMood等）统一映射为 CheckerConfig 列表
        /// 同时保留 conditionCheckers 通用路径
        /// </summary>
        private List<CheckerConfig> _resolvedConfigs;

        /// <summary>
        /// 缓存的条件类别列表（配置在定义期已固定，不会变化；调用方只读）
        /// </summary>
        private List<ConditionCategory> _allConditionCategories;

        /// <summary>
        /// 获取所有条件检测器调用配置（含快捷字段映射）
        /// 缓存结果，首次调用后不再重复计算
        ///
        /// 统一路径的好处：
        /// - CheckConditions() 只需一次循环遍历，无需分支判断
        /// - 新增条件只需在映射逻辑中加一行
        /// - 调试时所有检测器对注册中心可见
        /// </summary>
        public List<CheckerConfig> GetCheckerConfigs()
        {
            if (_resolvedConfigs != null) return _resolvedConfigs;

            _resolvedConfigs = [];

            // ===== 1) 通用路径：conditionCheckers 原样加入 =====
            if (conditionCheckers != null)
            {
                foreach (var id in conditionCheckers)
                {
                    _resolvedConfigs.Add(new CheckerConfig
                    {
                        CheckerId = id,
                        MixedParameters = conditionCheckers.Count > 1,
                        Parameters = id == "PawnSpaceHabitat" || PawnBodyPartCheckerFactory.Handles(id)
                            || CheckerParameterFactory.Handles(id)
                            ? checkerParameters : null
                    });
                }
            }

            // ===== 2) 快捷字段 → 合成 CheckerConfig =====
            // 如果通用路径已包含相同检测器，跳过快捷字段（避免重复检查）

            // 2a) 征召状态
            if (onlyWhenDrafted && !ContainsChecker("PawnDraft"))
                _resolvedConfigs.Add(new CheckerConfig { CheckerId = "PawnDraft" });

            // 2b) 天气条件
            TryAddWeatherConfig();

            // 2c) 明暗条件
            if (requireDarkness.HasValue && !ContainsChecker("PawnLight"))
                _resolvedConfigs.Add(new CheckerConfig
                {
                    CheckerId = "PawnLight",
                    Parameters = [new QING_CheckerParameter { key = "requireDarkness", value = requireDarkness.Value.ToString() }]
                });

            // 2d) 游戏事件
            if (requiredGameConditions is { Count: > 0 } && !ContainsChecker("PawnGameCondition"))
            {
                var gcParams = new List<QING_CheckerParameter>();
                foreach (var gc in requiredGameConditions)
                    gcParams.Add(new QING_CheckerParameter { key = "requiredGameCondition", value = gc });
                _resolvedConfigs.Add(new CheckerConfig { CheckerId = "PawnGameCondition", Parameters = gcParams });
            }

            // 2e) 心情值
            if ((minMood > -101f || maxMood < 101f) && !ContainsChecker("PawnMood"))
                _resolvedConfigs.Add(new CheckerConfig
                {
                    CheckerId = "PawnMood",
                    Parameters =
                    [
                        new QING_CheckerParameter { key = "minMood", value = minMood.ToString("F0") },
                        new QING_CheckerParameter { key = "maxMood", value = maxMood.ToString("F0") }
                    ]
                });

            // 2f) 生病状态
            if (onlyWhenSick && !ContainsChecker("PawnSick"))
                _resolvedConfigs.Add(new CheckerConfig { CheckerId = "PawnSick" });

            // 2g) 健康状态（每个 requiredHediff 生成独立的检测器配置）
            if (requiredHediffs is { Count: > 0 })
            {
                foreach (var h in requiredHediffs)
                {
                    string hid = "PawnHediff_" + h;
                    if (!ContainsChecker(hid))
                    {
                        _resolvedConfigs.Add(new CheckerConfig
                        {
                            CheckerId = hid,
                            Parameters = [new QING_CheckerParameter { key = "hediffDefName", value = h }]
                        });
                    }
                }
            }

            // 2h) 殖民地特性
            if (requiredColonyTraits is { Count: > 0 } && !ContainsChecker("PawnColonyTrait"))
            {
                var ctParams = new List<QING_CheckerParameter>();
                foreach (var ct in requiredColonyTraits)
                    ctParams.Add(new QING_CheckerParameter { key = "requiredTrait", value = ct });
                _resolvedConfigs.Add(new CheckerConfig { CheckerId = "PawnColonyTrait", Parameters = ctParams });
            }

            // 2i) 需求值
            if (!string.IsNullOrEmpty(targetNeedDef) && !ContainsChecker("PawnNeed_" + targetNeedDef))
                _resolvedConfigs.Add(new CheckerConfig
                {
                    CheckerId = "PawnNeed_" + targetNeedDef,
                    Parameters =
                    [
                        new QING_CheckerParameter { key = "targetNeedDef", value = targetNeedDef },
                        new QING_CheckerParameter { key = "minNeedLevel", value = minNeedLevel.ToString("F2") },
                        new QING_CheckerParameter { key = "maxNeedLevel", value = maxNeedLevel.ToString("F2") },
                        new QING_CheckerParameter { key = "checkBelowMin", value = checkBelowMin.ToString() }
                    ]
                });

            return _resolvedConfigs;
        }

        /// <summary>
        /// 辅助检查：指定检测器ID是否已存在于已解析列表中
        /// 避免通用路径和快捷字段重复注册同一检测器
        /// </summary>
        private bool ContainsChecker(string checkerId)
        {
            if (_resolvedConfigs == null) return false;
            for (int i = 0; i < _resolvedConfigs.Count; i++)
            {
                if (_resolvedConfigs[i].CheckerId == checkerId)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 辅助方法：尝试添加天气检测器配置
        /// 将 onlyDuringRain / onlyDuringClearWeather / requiredWeathers 三个快捷字段
        /// 统一转换为 PawnWeather 检测器的参数
        /// </summary>
        private void TryAddWeatherConfig()
        {
            if (ContainsChecker("PawnWeather")) return;

            // 没有配置任何天气条件，跳过
            if (!onlyDuringRain && !onlyDuringClearWeather &&
                (requiredWeathers == null || requiredWeathers.Count == 0))
                return;

            var weatherParams = new List<QING_CheckerParameter>();

            if (onlyDuringRain)
            {
                weatherParams.Add(new QING_CheckerParameter { key = "mode", value = "Raining" });
            }
            else if (onlyDuringClearWeather)
            {
                weatherParams.Add(new QING_CheckerParameter { key = "mode", value = "Clear" });
            }
            else if (requiredWeathers is { Count: > 0 })
            {
                weatherParams.Add(new QING_CheckerParameter { key = "mode", value = "SpecificWeather" });
                foreach (var w in requiredWeathers)
                    weatherParams.Add(new QING_CheckerParameter { key = "requiredWeather", value = w });
            }

            _resolvedConfigs.Add(new CheckerConfig
            {
                CheckerId = "PawnWeather",
                Parameters = weatherParams
            });
        }
    }
}

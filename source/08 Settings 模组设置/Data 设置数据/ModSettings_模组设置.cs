using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 特性排序模式（由角色界面“特性排序设置”按钮控制的全局设置）
    /// </summary>
    public enum TraitSortMode
    {
        /// <summary> 不排序：保持特性原始获得顺序（普通 → 被抑制 → 基因来源） </summary>
        None = 0,

        /// <summary> 等级由高到低：UR > SSR > SR > R > N > B > 未设置 </summary>
        RarityHighToLow = 1,

        /// <summary> 等级由低到高：未设置 > B > N > R > SR > SSR > UR </summary>
        RarityLowToHigh = 2,

        // 追加在末尾，避免改动已有枚举数值影响旧存档/旧设置
        /// <summary> 手动排序：不自动排序，玩家可在拖拽窗口中自行调整顺序 </summary>
        Manual = 3
    }

    /// <summary>集中声明设置字段与默认值。保存格式见持久化分部，写回定义的逻辑见设置应用分部。</summary>
    public partial class Qing_ModSettings : ModSettings
    {
        // 存储的是绝对值 Commonality
        public Dictionary<string, float> TraitCommonalities = [];

        // 记录原始值用于重置和计算百分比
        public static Dictionary<TraitDegreeData, float> originalCommonalities = [];
        public static Dictionary<TraitDef, float> originalDefCommonalities = []; // 新增：存储 Def 的原始 commonality
        public static Dictionary<TraitDegreeData, float> originalMarketValues = []; // 新增：存储原始价格值
        public static Dictionary<TraitDegreeData, string> originalLabels = []; // 新增：存储原始标签（无颜色）
        public static Dictionary<QuestScriptDef, float> originalQuestWeights = []; // 记录本Mod任务（QuestScriptDef）的原始选择权重，用于开关恢复

        // 日志开关
        public bool ShowDebugLog = false;

        // 测试心情开关（默认关闭）
        public bool EnableTestMood = false;

        // 特性槽位设置
        public int minTraitSlots = 2;
        public int maxTraitSlots = 3;
        
        // 年龄分段特性设置（Biotech DLC）
        public bool NoTraitsForBabies = true; // 婴儿是否无特性（<1岁）- 默认关闭特性
        public bool NoTraitsForChildren = true; // 儿童是否无特性（1-12岁）- 默认关闭特性
        public int BabyTraitsMin = 1; // 婴儿最小特性数
        public int BabyTraitsMax = 2; // 婴儿最大特性数
        public int ChildrenTraitsMin = 1; // 儿童最小特性数
        public int ChildrenTraitsMax = 3; // 儿童最大特性数
        
        // 特性概率系统
        public Dictionary<int, float> TraitProbabilities = []; // 成人特性概率
        public Dictionary<int, float> ChildrenTraitProbabilities = []; // 儿童特性概率
        public Dictionary<int, float> BabyTraitProbabilities = []; // 婴儿特性概率
        public bool EnableTraitWeightSystem = false; // 是否启用权重系统 (默认关闭)

        // 特性颜色设置
        public Dictionary<string, Color> CustomTraitColors = [];
        public bool ColorSettingEnabled = false; // 是否开启颜色设置列

        // 特性价格设置
        public Dictionary<string, float> TraitMarketValues = [];
        public bool PriceSettingEnabled = false; // 是否开启价格设置列

        // 特性稀有度设置
        public bool RaritySettingEnabled = true; // 是否开启稀有度设置列（默认开启）
        public Dictionary<string, TraitRaritySystem.RarityType> CustomTraitRarities = []; // 存储用户设置的特性稀有度

        /// <summary>
        /// 特性池开关（池 defName → 是否启用）。
        /// 只影响「抽取」不影响「展示」：关掉的池在设置界面里依然能看到内容，
        /// 只是 TraitPoolQuery 不会再从它抽特性。缺省视为启用。
        /// </summary>
        public Dictionary<string, bool> TraitPoolStates = [];

        /// <summary>
        /// 玩家自定义标签（最多 3 个）。
        /// </summary>
        /// <remarks>
        /// 存成 List + IExposable 而不是 Dictionary，是因为 Scribe_Collections 在 LookMode.Deep
        /// 下对「值本身又是对象」的字典处理不够稳，而 List 每项自己 ExposeData 最不容易出事。
        /// 运行期由 TraitPoolRegistry.ApplyUserTags() 包装成临时 QING_TraitTagDef 参与池计算。
        /// </remarks>
        public List<TraitPool.UserTraitTag> CustomTraitTags = [];
        internal Dictionary<string, string> EventTagSlots = [];

        /// <summary>
        /// 玩家手动给特性打上的标签（覆盖式写入，每个特性最多一条记录）。
        /// 与 XML 里 QING_TraitTagDef.traitDefNames 的预置归属叠加生效。
        /// </summary>
        public List<TraitPool.TraitTagAssignment> TraitTagAssignments = [];

        // 颜色预设系统 (新增)
        public List<ColorPreset> ColorPresets = [];

        // 特性通知设置
        public bool ShowTraitNotifications = true; // 是否显示特性通知
        public bool ShowLegendaryCraftNotifications = true; // 是否显示传奇品质制作/建造消息
        public bool ShowDataGeneratorNotifications = true;

        // ========== 限伤系统设置 ==========
        public bool ShowPassiveFx = true;
        public bool ShowDeathFx = true;
        public bool ShowActiveFx = true;
        public bool ShowAllFx = true;
        public bool AdvancedFx = true;
        public bool CustomShaderFx; // 默认沿用原有护盾贴图，按需启用 1.7 着色器。
        public int FxQuality = 1; // 低、标准、高、极致。与特效总开关和单项选择分别保存。
        public bool EnableSkillAudio = true;
        public int SkillAudioVolume = 100;
        public int SkillChargeVolume = 80;
        internal HashSet<string> MutedSkillSounds = [];
        internal bool SoundEnabled(SoundDef sound) => sound != null && !MutedSkillSounds.Contains(sound.defName);
        // 只保存关闭的标识。总开关和分类开关不覆盖逐项选择。
        internal Dictionary<string, bool> VisualChoices = [];
        internal bool Selected(string id) => !VisualChoices.TryGetValue(id, out bool enabled) || enabled;
        internal bool AllowsVisual(string id, bool passive = false) =>
            ShowAllFx && (passive ? ShowPassiveFx : ShowActiveFx) && Selected(id);
        public bool ShowLimitDamageMote = true; // 限伤飘字显示（默认开启；关闭后限伤触发/次数恢复的头顶飘字全部不显示）

        // ========== 事件触发框架设置 ==========
        public bool RandomTraitSelection = false; // 事件特性随机选择：勾选后不再弹三选一对话框，直接随机获得特性并发信告知（默认关闭）

        // 特性价格偏移设置
        public bool DisableTraitPriceOffset = false; // 是否取消特性价格偏移

        // ========== 特性遗传设置 ==========
        public bool TraitInheritanceEnabled = true;            // 是否开启特性遗传功能 (默认开启)
        public int TraitInheritanceCount = 1;                  // 婴儿能够遗传的特质数量 (默认1，最大5)
        public bool TraitInheritanceFromMother = true;         // 遗传特质是否来自母亲
        public bool TraitInheritanceFromFather = true;         // 遗传特质是否来自父亲
        public bool TraitInheritanceSharedAlways = true;       // 共有特质是否必然遗传（不占用遗传数量）

        // ========== UI显示设置 ==========
        public bool ShowForcedPassions = true;                 // 是否显示附加热情 (默认开启)
        public bool ShowDisabledWorkTags = true;               // 是否显示禁用工作 (默认开启)
        public bool ShowTraitMarkers = true;
        public bool MarkHostiles = true;
        public bool MarkPlayerPawns = false;
        public bool MarkNeutrals = true;
        public int TraitMarkerSize = 22;
        internal List<TraitMarkerRule> MarkerRules = [];
        public Dictionary<string, bool> TraitMarkerOverrides = [];
        public bool ShowImmuneHediffs = true;                  // 是否显示免疫健康状态 (默认开启)
        public bool ShowConflictingTraits = true;                // 是否显示互斥特性 (默认开启)
        public bool ShowSkillForgetRate = true;                // 是否显示技能遗忘速度 (默认开启)
        public bool showTraitSortButton = true;                // 是否显示角色界面特性排序按钮 (默认开启)
        public TraitSortMode traitSortMode = TraitSortMode.None; // 特性排序模式（不排序/等级由高到低/等级由低到高）
        public bool ExpandTraitMechanisms;
        public bool PinTraitMechanismsByDefault;
        public float MechanismDelay = 0.45f;
        public bool ShowTraitCompatTags = true;                // 是否显示「解锁于：DLC/联动Mod」标签 (默认开启)

        /// <summary>
        /// 是否在特性的原版悬停提示里追加「特性池：xxx」一行（默认开启）
        /// </summary>
        /// <remarks>
        /// 特性池标签是注入式的：TraitDef 本身不带标签，标签记在 TraitPoolTagsExtension
        /// 或 QING_TraitTagDef 上，由 TraitPoolRegistry 建索引后于显示时补一行。
        /// 关掉它对任何抽取逻辑毫无影响，只是不再显示这一行。
        /// </remarks>
        public bool ShowTraitPoolTags = true;

        /// <summary>
        /// 儿童成长时刻是否排除「阅历」标签特性（默认开启）。
        /// </summary>
        /// <remarks>
        /// 原版成长时刻的候选权重取 TraitDef 自身的 commonality，
        /// 不受本 Mod 刷新率设置影响 —— 所以只调刷新率挡不住
        /// 「帝国通缉犯」这类需要人生履历才成立的特性出现在十岁小孩的三选一里。
        /// 开这个开关后，打了「阅历」标签的特性会被从成长候选里剔除并补足数量。
        /// 关掉它 = 完全按原版行为走（想要纯粹原版体验的玩家用得上）。
        /// </remarks>
        public bool ExcludeExperienceTraitsFromGrowth = true;

        /// <summary>
        /// 设置界面动效开关（默认关闭）。
        /// 控制扫描线、呼吸光、开关拇指滑行、数值脉冲这些纯装饰效果。
        /// 默认关是有意的：动效只是调味，不该让"快速改个设置"变成要等它演完。
        /// 由 视觉特效页「UI 显示设置」里的开关写入，每帧同步到 QingUIAnim.Enabled。
        /// </summary>
        public bool EnableUIAnimations = false;
        public bool ShowBioChamberOccupants = true;

        /// <summary>
        /// 进入游戏后若存在未读公告，是否自动弹出公告板（默认开启）。
        /// 只在「有未读」时才弹，且每次进游戏最多弹一次 —— 已读状态存在配置目录，
        /// 所以玩家点过「全部已读」之后就不会再被打扰。
        /// 由公告页签的开关写入；关掉它不影响主菜单与设置页的手动入口。
        /// </summary>
        public bool NoticeAutoPopupOnStart = true;

        // ========== 染色覆盖设置 ==========
        public bool ForceColorOverride = true;                 // 强制特性染色，覆盖其他mod的颜色设置 (默认开启)

        // ========== 事件控制设置 ==========
        public Dictionary<string, bool> EventEnabledStatus = [];  // 事件启用状态字典

        // ========== 任务控制设置 ==========
        public Dictionary<string, bool> TaskEnabledStatus = [];   // 任务启用状态字典（默认开启，关闭后任务不再触发）

        // ========== 特性修饰工作台设置 ==========
        public bool StripApparelFromHumanCorpse = true; // 是否允许特性修饰工作台剥离人类衣服（默认开启）

        // ========== 稀有度系统设置 ==========
        public List<RarityCustomSettings> RarityCustomSettingsList = [];

        private static bool initialized = false;

        /// <summary>特性显示数据（几率/价格/稀有度）每变更一次递增，供特性列表排序脏标记使用</summary>
        public int DisplayRevision;
    }
}

using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 不道德伤害类型检测器
    /// 检测是否使用了不道德的伤害类型（火焰、毒素、酸液、EMP等）
    /// 
    /// 核心逻辑：
    /// 1. 在PreApplyDamage事件中触发
    /// 2. 检查伤害的DamageDef是否在"不道德列表"中
    /// 3. 可配置：自定义不道德类型列表、最小伤害阈值等
    /// 
    /// 不道德伤害类型的定义：
    /// - 造成过度痛苦（如火焰、毒素）
    /// - 造成永久性伤害（如酸液腐蚀）
    /// - 违反国际公约（如化学武器、生物武器）
    /// - 对环境造成破坏（如EMP、核辐射）
    /// 
    /// 默认不道德类型列表：
    /// - Flame (火焰) - 造成燃烧和恐慌
    /// - ToxicBurn (毒素) - 缓慢致死且痛苦
    /// - AcidBurn (酸液) - 永久性伤害
    /// - EMP (电磁脉冲) - 非人道武器
    /// - Smoke (烟雾) - 窒息和致盲
    /// - Bomb (爆炸) - 大面积杀伤
    /// - Smoke_LungBurn (肺部烟雾损伤)
    /// - Frostbite (冻伤) - 环境武器化
    /// 
    /// 应用场景：
    /// - "荣誉战士"特性：只使用常规武器时获得加成，使用不道德武器时失去荣誉
    /// - "反化学战"特性：遭受不道德攻击时触发狂怒或防御性增益
    /// - "环保主义者"特性：对使用环境污染型武器的敌人感到愤怒
    /// - 苦难点系统：频繁使用不道德武器 → 道德值下降 → 声望受损
    /// 
    /// 参考 Geneva Checklist 的 CrimeChecker_UnethicalDamage:
    /// if (unethicalDamageDefs.Contains(dInfo.Def)) RegisterCrimeAsCommited(pawn);
    /// </summary>
    public class PawnUnethicalDamageChecker : CombatEthicsCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 不道德伤害类型定义列表
        /// 包含所有被视为"不道德"的DamageDef
        /// 可通过XML配置进行自定义
        /// </summary>
        public List<DamageDef> UnethicalDamageDefs { get; set; }

        /// <summary>
        /// 不道德伤害类型名称列表（备用，用于XML字符串配置）
        /// 优先级低于 UnethicalDamageDefs
        /// 在初始化时自动解析为 DamageDef 对象
        /// </summary>
        public List<string> UnethicalDamageDefNames { get; set; }

        /// <summary>
        /// 最小伤害阈值
        /// 只有超过此值的伤害才触发检测
        /// 避免微小伤害（如微量毒素）误触发
        /// 默认5.0f（中等伤害）
        /// </summary>
        public float MinUnethicalDamageThreshold { get; set; } = 5.0f;

        /// <summary>
        /// 是否启用默认的不道德类型列表
        /// true = 使用内置的默认列表作为基础
        /// false = 只使用用户配置的列表
        /// 默认true（提供开箱即用的默认行为）
        /// </summary>
        public bool UseDefaultUnethicalTypes { get; set; } = true;

        /// <summary>
        /// 是否将列表视为黑名单模式
        /// true = 列表中的类型是不道德的（默认）
        /// false = 列表中的类型是道德的（白名单模式）
        /// 默认true（黑名单模式更直观）
        /// </summary>
        public bool IsBlacklistMode { get; set; } = true;

        #endregion

        #region 基础属性

        public override CombatEthicsCheckMode EthicsMode => CombatEthicsCheckMode.UseUnethicalDamage;

        public override string CheckerId => "PawnUnethicalDamage";

        public override string Label => "不道德伤害检测";

        public override string Description => 
            "检测是否使用了不道德的伤害类型（火焰、毒素、酸液等）。" +
            "这些武器通常造成过度痛苦或违反战争伦理。";

        /// <summary>
        /// 解析后的不道德类型缓存（避免重复查找）
        /// </summary>
        private List<DamageDef> resolvedUnethicalDamageDefs;

        #endregion

        #region 初始化

        /// <summary>
        /// 解析并缓存不道德伤害类型列表
        /// 在首次使用时调用，支持延迟初始化
        /// </summary>
        private void ResolveDamageDefs()
        {
            // 如果已经解析过，直接返回
            if (resolvedUnethicalDamageDefs != null)
                return;

            resolvedUnethicalDamageDefs = [];

            // 如果启用默认类型，先添加内置列表
            if (UseDefaultUnethicalTypes)
            {
                AddDefaultUnethicalTypes();
            }

            // 添加用户配置的类型（优先级更高）
            if (UnethicalDamageDefs != null && UnethicalDamageDefs.Count > 0)
            {
                foreach (var damageDef in UnethicalDamageDefs)
                {
                    if (damageDef != null && !resolvedUnethicalDamageDefs.Contains(damageDef))
                    {
                        resolvedUnethicalDamageDefs.Add(damageDef);
                    }
                }
            }

            // 通过名称添加（备用方案）
            if (UnethicalDamageDefNames != null && UnethicalDamageDefNames.Count > 0)
            {
                foreach (string defName in UnethicalDamageDefNames)
                {
                    if (string.IsNullOrEmpty(defName))
                        continue;

                    DamageDef def = DefDatabase<DamageDef>.GetNamedSilentFail(defName);
                    if (def != null && !resolvedUnethicalDamageDefs.Contains(def))
                    {
                        resolvedUnethicalDamageDefs.Add(def);
                    }
                }
            }
        }

        /// <summary>
        /// 添加默认的不道德伤害类型
        /// 基于现实世界的国际公约和游戏平衡性考虑
        /// </summary>
        private void AddDefaultUnethicalTypes()
        {
            // 尝试获取常见的伤害类型定义
            TryAddDamageDef("Flame");           // 火焰 - 造成燃烧和恐慌
            TryAddDamageDef("ToxicBurn");       // 毒素 - 缓慢致死且痛苦
            TryAddDamageDef("AcidBurn");        // 酸液 - 永久性伤害
            TryAddDamageDef("EMP");             // 电磁脉冲 - 非人道武器
            TryAddDamageDef("Smoke");           // 烟雾 - 窒息和致盲
            TryAddDamageDef("Bomb");            // 爆炸 - 大面积杀伤
            TryAddDamageDef("Smoke_LungBurn");  // 肺部烟雾损伤
            TryAddDamageDef("Frostbite");       // 冻伤 - 环境武器化
            TryAddDamageDef("Cut");             // 割伤 - 可能过于普通，可选
            TryAddDamageDef("Crush");           // 挤压 - 同上
            TryAddDamageDef("Blunt");           // 钝击 - 同上
            TryAddDamageDef("Stab");            // 刺伤 - 同上
            TryAddDamageDef("Arrow");           // 箭矢 - 远程武器
            TryAddDamageDef("Bullet");          // 子弹 - 远程武器
            TryAddDamageDef("Microwave");       // 微波 - 能量武器
            TryAddDamageDef("AntiGrain");       // 反谷物武器（特殊）
        }

        /// <summary>
        /// 安全地添加伤害定义到列表
        /// </summary>
        private void TryAddDamageDef(string defName)
        {
            if (string.IsNullOrEmpty(defName))
                return;

            DamageDef def = DefDatabase<DamageDef>.GetNamedSilentFail(defName);
            if (def != null && !resolvedUnethicalDamageDefs.Contains(def))
            {
                resolvedUnethicalDamageDefs.Add(def);
            }
        }

        #endregion

        #region 核心检测逻辑

        protected override bool DoCheck(ConditionCheckContext context)
        {
            // 从上下文中获取信息
            Pawn target = context.Pawn;
            Pawn attacker = context.Instigator;
            DamageInfo? dInfo = context.DamageInfo;

            // 安全检查
            if (target == null || attacker == null || !dInfo.HasValue)
                return false;

            DamageInfo dInfoValue = dInfo.Value;

            // 确保已解析伤害定义列表
            ResolveDamageDefs();

            // 核心检查1：验证伤害类型是否在列表中
            if (!IsDamageTypeUnethical(dInfoValue.Def))
            {
                DebugLog($"伤害类型 {dInfoValue.Def?.defName ?? "未知"} 不是不道德类型");
                return false;
            }

            // 核心检查2：验证伤害值是否达到阈值
            if (dInfoValue.Amount < MinUnethicalDamageThreshold)
            {
                DebugLog($"伤害值 {dInfoValue.Amount:F1} 低于阈值 {MinUnethicalDamageThreshold}");
                return false;
            }

            // 所有条件满足，记录详细信息
            context.ResultDetail = FormatResultDetail(attacker, target, dInfoValue);

            return true;
        }

        #endregion

        #region 核心判断方法

        /// <summary>
        /// 判断伤害类型是否为不道德类型
        /// 支持黑白名单两种模式
        /// </summary>
        private bool IsDamageTypeUnethical(DamageDef damageDef)
        {
            if (damageDef == null || resolvedUnethicalDamageDefs == null || resolvedUnethicalDamageDefs.Count == 0)
                return false;

            bool isInList = resolvedUnethicalDamageDefs.Contains(damageDef);

            // 黑名单模式：在列表中 = 不道德
            if (IsBlacklistMode)
                return isInList;

            // 白名单模式：不在列表中 = 不道德
            return !isInList;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 格式化检测结果详情
        /// </summary>
        private string FormatResultDetail(Pawn attacker, Pawn target, DamageInfo dInfo)
        {
            return $"使用不道德武器 | 攻击者: {attacker.Name?.ToStringFull ?? "未知"}" +
                   $" | 目标: {target.Name?.ToStringFull ?? "未知"}" +
                   $" | 伤害类型: {dInfo.Def?.label ?? "未知"} ({dInfo.Def?.defName ?? "?"})" +
                   $" | 伤害值: {dInfo.Amount:F1}";
        }

        /// <summary>
        /// 输出调试日志
        /// </summary>
        private void DebugLog(string message)
        {
            CombatEthicsEventBridge.DebugLog($"[PawnUnethicalDamage] {message}");
        }

        /// <summary>
        /// 获取当前生效的不道德类型数量（用于调试）
        /// </summary>
        public int GetResolvedTypeCount()
        {
            ResolveDamageDefs();
            return resolvedUnethicalDamageDefs?.Count ?? 0;
        }

        #endregion
    }
}

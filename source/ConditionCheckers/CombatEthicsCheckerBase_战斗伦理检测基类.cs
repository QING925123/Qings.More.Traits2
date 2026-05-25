using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 战斗伦理检测模式
    /// 定义战斗伦理检测的各种维度
    /// </summary>
    public enum CombatEthicsCheckMode
    {
        /// <summary>
        /// 攻击已倒地的单位（战争罪：虐待无法还击者）
        /// </summary>
        AttackDownedTarget,

        /// <summary>
        /// 攻击非敌对平民（战争罪：攻击平民）
        /// </summary>
        AttackCivilian,

        /// <summary>
        /// 使用不道德的伤害类型（火焰、毒素等）
        /// </summary>
        UseUnethicalDamage,

        /// <summary>
        /// 使用精神能力/灵能仪式（奴役、记忆抹除等）
        /// </summary>
        UseMentalAbility
    }

    /// <summary>
    /// 战斗伦理检测器基类
    /// 提供通用的伤害事件处理框架和过滤逻辑
    /// 所有战斗伦理相关的检测器都应继承此类
    /// 
    /// 设计目标：
    /// 1. 统一处理PreApplyDamage事件，避免重复补丁
    /// 2. 提供通用的攻击者/目标验证方法
    /// 3. 支持配置化的过滤条件
    /// 4. 完整的空值检查和异常防护
    /// 
    /// 参考 Geneva Checklist 的 CrimeChecker_AnyoneInjured / CrimeChecker_InnocentInjured 架构
    /// 可用于特性系统（如"仁慈"、"残暴"、"和平主义者"、"荣誉战士"）和苦难点系统
    /// </summary>
    public abstract class CombatEthicsCheckerBase : ConditionCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 检测模式
        /// 决定检测的具体维度
        /// </summary>
        public abstract CombatEthicsCheckMode EthicsMode { get; }

        /// <summary>
        /// 是否只检测玩家殖民者的行为
        /// true = 只关心殖民者是否违反伦理
        /// false = 检测所有单位的伦理违规
        /// 默认true（避免信息过载）
        /// </summary>
        public bool CheckOnlyPlayerColonist { get; set; } = true;

        /// <summary>
        /// 是否忽略动物目标
        /// true = 动物不算平民/倒地受害者
        /// false = 动物也受保护
        /// 默认true（动物通常不被视为战争罪目标）
        /// </summary>
        public bool IgnoreAnimalTargets { get; set; } = true;

        /// <summary>
        /// 最小伤害阈值（低于此值的事件不触发检测）
        /// 避免微小伤害（如环境伤害）误触发
        /// 默认1.0f（至少造成1点伤害才触发）
        /// </summary>
        public float MinDamageThreshold { get; set; } = 1.0f;

        /// <summary>
        /// 是否忽略自伤事件
        /// true = 攻击者==目标时不触发
        /// false = 自伤也算违规（某些场景需要）
        /// 默认true（自伤通常是意外或特殊机制）
        /// </summary>
        public bool IgnoreSelfDamage { get; set; } = true;

        #endregion

        #region 基础属性

        public override string CheckerId => "CombatEthics_" + EthicsMode.ToString();

        public override string Label => EthicsMode switch
        {
            CombatEthicsCheckMode.AttackDownedTarget => "攻击倒地单位检测",
            CombatEthicsCheckMode.AttackCivilian => "攻击平民检测",
            CombatEthicsCheckMode.UseUnethicalDamage => "不道德伤害检测",
            CombatEthicsCheckMode.UseMentalAbility => "精神能力使用检测",
            _ => "战斗伦理检测"
        };

        public override string Description => "检测战斗中的伦理违规行为";

        /// <summary>
        /// 战斗伦理检测器使用事件驱动模式（由CombatEthicsEventBridge触发）
        /// 不需要定期轮询
        /// </summary>
        public override CheckFrequency Frequency => CheckFrequency.EventDriven;

        #endregion

        #region 公共接口（供CombatEthicsEventBridge调用）

        /// <summary>
        /// 处理伤害事件（由事件桥接调用）
        /// 子类可重写此方法实现具体检测逻辑
        /// 
        /// 调用时机：
        /// - Pawn.PreApplyDamage() 方法中
        /// - 在实际伤害计算之前（可以修改dinfo）
        /// - 每次造成伤害时都会调用
        /// 
        /// 性能注意：
        /// 此方法会被频繁调用，请确保：
        /// 1. 尽早返回false以减少计算
        /// 2. 避免在此方法中分配大量内存
        /// 3. 不要执行耗时操作（如路径查找）
        /// </summary>
        /// <param name="attacker">攻击者Pawn</param>
        /// <param name="target">目标Pawn</param>
        /// <param name="dInfo">伤害信息</param>
        /// <returns>是否触发了伦理违规检测</returns>
        public virtual bool OnDamageDealt(Pawn attacker, Pawn target, DamageInfo dInfo)
        {
            // 基础验证：空值检查
            if (attacker == null || target == null)
                return false;
            if (target.Dead || target.Destroyed)
                return false;
            if (attacker.Dead || attacker.Destroyed)
                return false;

            // 基础验证：忽略自伤
            if (IgnoreSelfDamage && attacker == target)
                return false;

            // 基础验证：最小伤害阈值
            if (dInfo.Amount < MinDamageThreshold)
                return false;

            // 基础验证：忽略动物
            if (IgnoreAnimalTargets && !target.RaceProps.Humanlike)
                return false;

            // 基础验证：只检测殖民者
            if (CheckOnlyPlayerColonist && !attacker.IsColonist)
                return false;

            // 创建检测上下文
            var context = new ConditionCheckContext(target, dInfo)
            {
                Instigator = attacker,
                Source = $"CombatEthics_{EthicsMode}"
            };

            // 执行子类的具体检测逻辑
            bool result = DoCheck(context);

            if (result)
            {
                OnConditionMet(context);
            }
            else
            {
                OnConditionNotMet(context);
            }

            return result;
        }

        /// <summary>
        /// 处理精神能力使用事件（由事件桥接调用）
        /// 仅用于UseMentalAbility模式的检测器
        /// 其他模式的重写应返回false
        /// </summary>
        /// <param name="caster">施法者</param>
        /// <param name="target">目标</param>
        /// <param name="abilityDef">能力定义</param>
        /// <returns>是否触发了检测</returns>
        public virtual bool OnAbilityUsed(Pawn caster, Pawn target, AbilityDef abilityDef)
        {
            return false;
        }

        /// <summary>
        /// 处理灵能仪式完成事件（由事件桥接调用）
        /// 仅用于UseMentalAbility模式的检测器
        /// 其他模式的重写应返回false
        /// </summary>
        /// <param name="ritual">仪式对象</param>
        /// <param name="toil">完成的仪式步骤</param>
        /// <returns>是否触发了检测</returns>
        public virtual bool OnRitualComplete(Verse.AI.Group.PsychicRitual ritual, Verse.AI.Group.PsychicRitualToil toil)
        {
            return false;
        }

        #endregion

        #region 辅助方法（供子类使用）

        /// <summary>
        /// 验证攻击者是否有效
        /// 包括：存活状态、派系、殖民者状态等基础检查
        /// </summary>
        protected bool IsValidAttacker(Pawn attacker)
        {
            if (attacker == null || attacker.Dead || attacker.Destroyed)
                return false;
            if (!attacker.Spawned)
                return false;
            if (CheckOnlyPlayerColonist && !attacker.IsColonist)
                return false;
            return true;
        }

        /// <summary>
        /// 验证目标是否有效
        /// 包括：存活状态、种族、人类like等基础检查
        /// </summary>
        protected bool IsValidTarget(Pawn target)
        {
            if (target == null || target.Dead || target.Destroyed)
                return false;
            if (!target.Spawned)
                return false;
            if (IgnoreAnimalTargets && !target.RaceProps.Humanlike)
                return false;
            if (OnlyHumanlike && !target.RaceProps.Humanlike)
                return false;
            return true;
        }

        /// <summary>
        /// 检查目标是否为非敌对的平民
        /// 用于CivilianAttacked检测器的核心判断
        /// 
        /// 判定标准：
        /// 1. 目标不对玩家派系敌对
        /// 2. 目标未处于精神崩溃状态（可选）
        /// 3. 目标不是囚犯/奴隶（可选，根据配置）
        /// </summary>
        /// <param name="target">要检查的目标</param>
        /// <param name="ignoreMentalState">是否忽略精神崩溃的目标（默认true）</param>
        /// <returns>是否为平民</returns>
        protected bool IsCivilian(Pawn target, bool ignoreMentalState = true)
        {
            if (target == null)
                return false;

            // 检查是否敌对
            if (target.HostileTo(Faction.OfPlayer))
                return false;

            // 检查精神崩溃状态（精神崩溃者可能具有攻击性）
            if (ignoreMentalState && target.InMentalState)
                return false;

            return true;
        }

        /// <summary>
        /// 检查目标是否已倒地
        /// 用于InjuredDownedPawn检测器的核心判断
        /// </summary>
        /// <param name="target">要检查的目标</param>
        /// <returns>是否已倒地</returns>
        protected bool IsDowned(Pawn target)
        {
            if (target == null)
                return false;
            return target.Downed;
        }

        /// <summary>
        /// 检查伤害类型是否在指定列表中
        /// 用于UnethicalDamage检测器的核心判断
        /// </summary>
        /// <param name="dInfo">伤害信息</param>
        /// <param name="damageDefs">允许/禁止的伤害类型列表</param>
        /// <param name="allowList">true=白名单模式（只在列表中算违规），false=黑名单模式（在列表中算违规）</param>
        /// <returns>是否符合条件</returns>
        protected bool IsDamageTypeInList(DamageInfo dInfo, List<DamageDef> damageDefs, bool allowList = false)
        {
            if (dInfo.Def == null || damageDefs == null || damageDefs.Count == 0)
                return false;

            bool isInList = damageDefs.Contains(dInfo.Def);

            return allowList ? isInList : !isInList;
        }

        #endregion
    }
}

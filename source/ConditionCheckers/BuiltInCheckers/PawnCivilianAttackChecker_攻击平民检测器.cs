using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 攻击平民检测器
    /// 检测Pawn是否攻击了非敌对的平民（战争罪：攻击平民）
    /// 
    /// 核心逻辑：
    /// 1. 在PreApplyDamage事件中触发
    /// 2. 检查目标是否为非敌对派系（不对玩家派系敌对）
    /// 3. 检查目标是否处于正常状态（非精神崩溃，可选）
    /// 4. 可配置：是否包含中立派系、是否忽略精神崩溃者等
    /// 
    /// 平民的定义：
    /// - 不对玩家派系敌对（HostileTo(Faction.OfPlayer) == false）
    /// - 非战斗人员（可选：非士兵、非武装平民等）
    /// - 未处于精神崩溃状态（精神崩溃者可能具有攻击性）
    /// 
    /// 特殊情况处理：
    /// - 精神崩溃的目标：默认忽略（它们可能正在攻击他人）
    /// - 囚犯/奴隶：可配置是否视为平民
    /// - 中立派系（如贸易商队）：可配置是否包含
    /// 
    /// 应用场景：
    /// - "和平主义者"特性：攻击平民时严重精神压力、心情暴跌
    /// - "荣誉战士"特性：避免攻击非战斗人员，否则失去荣誉加成
    /// - "保护欲"特性：看到平民被攻击时触发防御性增益
    /// - 苦难点系统：频繁攻击平民 → 声望下降 → 派系关系恶化
    /// 
    /// 参考 Geneva Checklist 的 CrimeChecker_CivilianAttacked:
    /// if (!pawn.HostileTo(Faction.OfPlayer) && !pawn.InMentalState)
    ///     RegisterCrimeAsCommited(pawn);
    /// </summary>
    public class PawnCivilianAttackChecker : CombatEthicsCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 是否包含中立派系的成员
        /// true = 中立派系成员也被视为平民
        /// false = 只保护友好派系成员
        /// 默认true（中立派系通常是非战斗人员）
        /// </summary>
        public bool IncludeNeutralFactions { get; set; } = true;

        /// <summary>
        /// 是否忽略处于精神崩溃状态的目标
        /// true = 精神崩溃者不算平民（因为它们可能具有攻击性）
        /// false = 即使精神崩溃也算攻击平民
        /// 默认true（符合战争法：精神不稳定者可能威胁安全）
        /// </summary>
        public bool IgnoreMentalStatePawns { get; set; } = true;

        /// <summary>
        /// 是否将囚犯/奴隶视为平民
        /// true = 囚犯和奴隶也受保护
        /// false = 囚犯和奴隶不受此规则保护
        /// 默认false（囚犯通常被视为战俘而非平民）
        /// </summary>
        public bool IncludePrisonersAndSlaves { get; set; } = false;

        /// <summary>
        /// 受保护的派系列表（可选）
        /// 如果不为空，只有这些派系的成员才被视为平民
        /// 如果为空，则所有非敌对派系都算
        /// 用于特殊场景（如只保护特定贸易伙伴）
        /// </summary>
        public List<FactionDef> ProtectedFactionDefs { get; set; }

        #endregion

        #region 基础属性

        public override CombatEthicsCheckMode EthicsMode => CombatEthicsCheckMode.AttackCivilian;

        public override string CheckerId => "PawnCivilianAttack";

        public override string Label => "攻击平民检测";

        public override string Description => 
            "检测是否攻击了非敌对的平民（战争罪：攻击平民）。" +
            "平民包括友好或中立的非战斗人员。";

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

            // 核心检查1：验证目标是否为平民
            if (!IsTargetCivilian(target))
            {
                DebugLog($"目标 {target.Name} 不是平民，跳过");
                return false;
            }

            // 所有条件满足，记录详细信息
            context.ResultDetail = FormatResultDetail(attacker, target, dInfoValue);

            return true;
        }

        #endregion

        #region 核心判断方法

        /// <summary>
        /// 判断目标是否为平民
        /// 综合考虑派系关系、精神状态、身份等因素
        /// </summary>
        private bool IsTargetCivilian(Pawn target)
        {
            if (target == null)
                return false;

            // 检查1：派系关系
            if (!IsFactionNonHostile(target))
            {
                DebugLog($"目标 {target.Name} 属于敌对派系");
                return false;
            }

            // 检查2：精神状态
            if (IgnoreMentalStatePawns && target.InMentalState)
            {
                DebugLog($"目标 {target.Name} 处于精神崩溃状态");
                return false;
            }

            // 检查3：囚犯/奴隶身份
            if (!IncludePrisonersAndSlaves && IsPrisonerOrSlave(target))
            {
                DebugLog($"目标 {target.Name} 是囚犯或奴隶");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 检查目标的派系是否为非敌对
        /// 考虑配置选项（IncludeNeutralFactions、ProtectedFactionDefs等）
        /// </summary>
        private bool IsFactionNonHostile(Pawn target)
        {
            if (target.Faction == null)
            {
                // 无派系的角色（如野生人类）
                // 通常被视为中立，但可以根据需要调整
                return IncludeNeutralFactions;
            }

            // 同阵营（玩家派系内部）不算"攻击平民"
            // 玩家内部的友军伤害不属于战争罪范畴
            if (target.Faction == Faction.OfPlayer)
                return false;

            // 明确的敌对派系 → 不是平民
            if (target.HostileTo(Faction.OfPlayer))
            {
                return false;
            }

            // 如果指定了受保护的派系列表
            if (ProtectedFactionDefs != null && ProtectedFactionDefs.Count > 0)
            {
                return ProtectedFactionDefs.Contains(target.Faction.def);
            }

            // 友好派系 → 肯定是平民
            if (target.Faction.RelationWith(Faction.OfPlayer).kind == FactionRelationKind.Ally)
            {
                return true;
            }

            // 中立派系 → 取决于配置
            return IncludeNeutralFactions;
        }

        /// <summary>
        /// 检查目标是否为囚犯或奴隶
        /// </summary>
        private bool IsPrisonerOrSlave(Pawn target)
        {
            if (target == null)
                return false;

            return target.IsPrisonerOfColony || target.IsSlaveOfColony;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 格式化检测结果详情
        /// </summary>
        private string FormatResultDetail(Pawn attacker, Pawn target, DamageInfo dInfo)
        {
            return $"攻击平民 | 攻击者: {attacker.Name?.ToStringFull ?? "未知"}" +
                   $" | 目标: {target.Name?.ToStringFull ?? "未知"}" +
                   $" | 目标派系: {target.Faction?.Name ?? "无"}" +
                   $" | 伤害类型: {dInfo.Def?.label ?? "未知"}" +
                   $" | 伤害值: {dInfo.Amount:F1}";
        }

        /// <summary>
        /// 输出调试日志
        /// </summary>
        private void DebugLog(string message)
        {
            CombatEthicsEventBridge.DebugLog($"[PawnCivilianAttack] {message}");
        }

        #endregion
    }
}

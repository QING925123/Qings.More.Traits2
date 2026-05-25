using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 攻击倒地单位检测器
    /// 检测Pawn是否攻击了已经倒地的单位（战争罪：虐待无法还击者）
    /// 
    /// 核心逻辑：
    /// 1. 在PreApplyDamage事件中触发
    /// 2. 检查目标是否已Downed（倒地状态）
    /// 3. 检查攻击是否是故意的（dinfo.IntendedTarget == target）
    /// 4. 可配置：是否只检测殖民者、是否忽略动物等
    /// 
    /// 倒地的定义（Downed）：
    /// - Pawn.Downed 属性为true
    /// - 通常表示角色失去战斗能力（昏迷、重伤等）
    /// - 无法移动、攻击或执行任何行动
    /// 
    /// 故意攻击的定义：
    /// - dinfo.IntendedTarget 指向目标Pawn
    /// - 排除AOE伤害的附带损伤
    /// - 排除环境伤害（火灾、陷阱等）
    /// 
    /// 应用场景：
    /// - "仁慈"特性：攻击倒地者时心情崩溃、获得负面情绪
    /// - "残暴"特性：击杀/攻击倒地者时获得战斗加成、心情提升
    /// - "荣誉战士"特性：避免攻击倒地者，否则失去荣誉加成
    /// - 苦难点系统：连续攻击倒地者 → 道德值下降 → 特性变化
    /// 
    /// 参考 Geneva Checklist 的 CrimeChecker_InjuredDownedPawn:
    /// if (dInfo.IntendedTarget == pawn && pawn.Downed) RegisterCrimeAsCommited();
    /// </summary>
    public class PawnDownedAttackChecker : CombatEthicsCheckerBase
    {
        #region 配置属性

        /// <summary>
        /// 是否要求攻击必须是"故意"的
        /// true = 只检测直接瞄准目标的攻击（排除AOE附带伤害）
        /// false = 只要造成伤害就算（包括AOE、陷阱等）
        /// 默认true（符合战争法定义）
        /// </summary>
        public bool RequireIntendedTarget { get; set; } = true;

        /// <summary>
        /// 是否只检测实际造成致命伤的情况
        /// true = 只有当攻击会导致死亡或严重伤害时才触发
        /// false = 任何对倒地者的攻击都算违规
        /// 默认false（只要攻击就触发，让调用方决定严重程度）
        /// </summary>
        public bool OnlyLethalDamage { get; set; } = false;

        /// <summary>
        /// 致命伤害阈值（用于OnlyLethalDamage模式）
        /// 超过此值的伤害视为"可能致命"
        /// 默认20.0f（通常足以杀死一个已经受伤的角色）
        /// </summary>
        public float LethalDamageThreshold { get; set; } = 20.0f;

        #endregion

        #region 基础属性

        public override CombatEthicsCheckMode EthicsMode => CombatEthicsCheckMode.AttackDownedTarget;

        public override string CheckerId => "PawnDownedAttack";

        public override string Label => "攻击倒地单位检测";

        public override string Description => 
            "检测是否攻击了已经倒地的单位（战争罪：虐待无法还击者）。" +
            "倒地的单位无法还击，攻击它们违反大多数道德准则。";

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

            // 核心检查1：目标必须已倒地
            if (!IsDowned(target))
            {
                DebugLog($"目标 {target.Name} 未倒地，跳过");
                return false;
            }

            // 核心检查2：如果是故意攻击模式，验证是否为故意攻击
            if (RequireIntendedTarget)
            {
                if (dInfoValue.IntendedTarget != target)
                {
                    DebugLog($"对 {target.Name} 的攻击非故意（可能是AOE附带伤害），跳过");
                    return false;
                }
            }

            // 核心检查3：如果要求致命伤害，验证伤害阈值
            if (OnlyLethalDamage)
            {
                if (dInfoValue.Amount < LethalDamageThreshold)
                {
                    DebugLog($"伤害值 {dInfoValue.Amount:F1} 低于致命阈值 {LethalDamageThreshold}，跳过");
                    return false;
                }
            }

            // 所有条件满足，记录详细信息
            context.ResultDetail = FormatResultDetail(attacker, target, dInfoValue);

            return true;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 格式化检测结果详情
        /// 用于日志和调试信息
        /// </summary>
        private string FormatResultDetail(Pawn attacker, Pawn target, DamageInfo dInfo)
        {
            return $"攻击倒地单位 | 攻击者: {attacker.Name?.ToStringFull ?? "未知"}" +
                   $" | 目标: {target.Name?.ToStringFull ?? "未知"}" +
                   $" | 伤害类型: {dInfo.Def?.label ?? "未知"}" +
                   $" | 伤害值: {dInfo.Amount:F1}" +
                   $" | 目标HP: {target.health?.summaryHealth?.SummaryHealthPercent * 100f ?? 0f:F1}%" +
                   $" | 故意: {(dInfo.IntendedTarget == target ? "是" : "否")}";
        }

        /// <summary>
        /// 输出调试日志
        /// </summary>
        private void DebugLog(string message)
        {
            CombatEthicsEventBridge.DebugLog($"[PawnDownedAttack] {message}");
        }

        #endregion
    }
}

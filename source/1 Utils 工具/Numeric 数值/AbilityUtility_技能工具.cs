using RimWorld;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 技能工具类
    /// 提供技能相关的通用工具方法，包括冷却重置等操作
    /// 
    /// 设计目的：
    /// - 统一管理反射调用逻辑，避免代码重复
    /// - 提供安全的技能状态修改接口
    /// - 集中处理异常情况
    /// </summary>
    public static class AbilityUtility
    {
        /// <summary>
        /// Ability 类的 cooldown 字段信息（缓存反射结果）
        /// 用于强制重置技能的内部冷却计时器
        /// </summary>
        private static readonly FieldInfo CooldownField = typeof(Ability).GetField("cooldown", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>
        /// 强制重置指定技能的冷却时间
        /// 
        /// 使用双重保险策略：
        /// 1. 调用标准的 StartCooldown(0) 方法
        /// 2. 使用反射直接设置内部 cooldown 字段为 0
        /// 
        /// 为什么需要反射？
        /// - 当技能的 cooldownTicksRange 为 0 时，StartCooldown(0) 可能不会立即生效
        /// - 内部 cooldown 字段可能因为某些原因被设置为非零值
        /// - 反射可以直接绕过 API 的限制，确保冷却被重置
        /// 
        /// 使用场景：
        /// - 执念目标死亡时刷新技能
        /// - 执念被移除时刷新技能
        /// - 技能验证时检测到异常冷却状态
        /// </summary>
        /// <param name="ability">要重置冷却的技能实例</param>
        /// <param name="logPrefix">日志前缀（用于区分不同调用来源）</param>
        public static void ForceResetCooldown(Ability ability, string logPrefix = "AbilityUtility")
        {
            if (ability == null)
                return;

            // 方法1：使用标准的 StartCooldown
            ability.StartCooldown(0);

            // 方法2：使用反射强制重置内部 cooldown 字段
            if (CooldownField != null)
            {
                try
                {
                    CooldownField.SetValue(ability, 0);
                    LogUtil.Message($"[{logPrefix}] 反射重置cooldown字段成功: {ability.def.defName}");
                }
                catch (System.Exception ex)
                {
                    LogUtil.Warning($"[{logPrefix}] 反射重置cooldown失败: {ex.Message}");
                }
            }
            else
            {
                LogUtil.Warning($"[{logPrefix}] 无法获取Ability.cooldown字段信息");
            }
        }

        /// <summary>
        /// 查找并重置指定Pawn身上特定技能的冷却时间
        /// 
        /// 这是一个便捷方法，封装了"查找技能+重置冷却"的完整流程
        /// </summary>
        /// <param name="pawn">要查找技能的角色</param>
        /// <param name="abilityDefName">要重置的技能定义名</param>
        /// <param name="logPrefix">日志前缀</param>
        /// <returns>是否成功找到并重置了技能</returns>
        public static bool FindAndResetCooldown(Pawn pawn, string abilityDefName, string logPrefix = "AbilityUtility")
        {
            if (pawn?.abilities == null)
                return false;

            var abilities = pawn.abilities.abilities;
            for (int i = 0; i < abilities.Count; i++)
            {
                if (abilities[i].def.defName == abilityDefName)
                {
                    ForceResetCooldown(abilities[i], logPrefix);
                    return true;
                }
            }

            return false;
        }
    }
}

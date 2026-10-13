using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 护盾资源消耗类型枚举
    /// 定义护盾可以消耗的资源类型
    /// </summary>
    public enum ShieldResourceType
    {
        /// <summary>食物资源</summary>
        Food,
        /// <summary>休息资源</summary>
        Rest,
        /// <summary>舒适度资源</summary>
        Comfort,
        /// <summary>室外环境资源</summary>
        Outdoors,
        /// <summary>室内环境资源</summary>
        Indoors,
        /// <summary>娱乐资源</summary>
        Joy,
        /// <summary>美观度资源</summary>
        Beauty
    }

    /// <summary>
    /// 护盾资源处理策略接口
    /// 定义资源处理的通用行为
    ///
    /// 【重要：本接口存在两种语义不同的策略族】
    ///
    /// 1. 消耗型策略（Food / Rest / Comfort / Joy）
    ///    · GetCurrentResourceValue 返回「真实资源百分比」，范围 0-100；
    ///    · ConsumeResource 会**真正扣除** pawn 身上的对应 Need，返回值表示「是否扣成功」。
    ///
    /// 2. 条件型策略（Outdoors / Indoors / Beauty）
    ///    · GetCurrentResourceValue 返回「充能条件是否成立」的等价百分比（成立 100，不成立 0），
    ///      它描述的是**环境条件**，不是可被消耗的存量；
    ///    · ConsumeResource **不扣除任何东西**，返回值表示「条件是否依然成立」。
    ///      换句话说，未开启 enableConsumption 时护盾按固定速率恢复，
    ///      而条件型策略的作用是「把这些环境条件当作充能开关」。
    ///
    /// 调用方注意：只能依赖「返回 true 表示可以继续充能」这一共同点，
    /// 不要把 ConsumeResource 的返回值理解成「一定发生了资源扣除」——
    /// 对条件型策略而言它只是个判定结果，不存在被扣光的可能。
    /// </summary>
    public interface IShieldResourceStrategy
    {
        /// <summary>
        /// 获取当前资源值（百分比）
        /// </summary>
        /// <param name="pawn">目标Pawn</param>
        /// <returns>
        /// 资源值（0-100）。
        /// 消耗型策略返回真实 Need 百分比；条件型策略返回 100（条件成立）或 0（不成立）。
        /// </returns>
        float GetCurrentResourceValue(Pawn pawn);

        /// <summary>
        /// 消耗资源 / 校验条件
        /// </summary>
        /// <param name="pawn">目标Pawn</param>
        /// <param name="amount">消耗量（1点护盾 = 1%资源值）</param>
        /// <returns>
        /// 消耗型策略：是否成功扣除资源；
        /// 条件型策略：条件是否成立（不会扣除任何资源）。
        /// </returns>
        bool ConsumeResource(Pawn pawn, float amount);

        /// <summary>
        /// 获取资源类型
        /// </summary>
        ShieldResourceType ResourceType { get; }
    }
}

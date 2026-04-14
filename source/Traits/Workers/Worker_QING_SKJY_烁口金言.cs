namespace QING_Traits.Traits.Workers
{
    /// <summary>
    /// 召唤商队 Worker — T1纯能力管理型
    ///
    /// 职责：
    /// 管理 QING_ZJYL 特性的能力赋予/移除
    /// 关联能力：QING_Ability_SummonCaravan（召唤商队）
    ///
    /// 设计说明：
    /// 此特性为纯能力管理型，基类的默认模板方法已完全满足需求
    /// 无需重写任何扩展点
    /// </summary>
    [TraitWorkerFor("QING_SKJY")]
    public class Worker_QING_SKJY : Worker_QING_AbilityBase
    {
    }
}

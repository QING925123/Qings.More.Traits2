namespace QING_Traits.Traits.Workers
{
    /// <summary>
    /// 贯甲蓄击 Worker — T1纯能力管理型
    ///
    /// 职责：
    /// 管理 QING_GJXJ 特性的能力赋予/移除
    /// 关联能力：QING_Ability_ConcentrateCalm（贯甲蓄击）
    ///
    /// 设计说明：
    /// 此特性为纯能力管理型，基类的默认模板方法已完全满足需求
    /// 无需重写任何扩展点
    /// </summary>
    [TraitWorkerFor("QING_GJXJ")]
    public class Worker_QING_GJXJ : Worker_QING_AbilityBase
    {
    }
}

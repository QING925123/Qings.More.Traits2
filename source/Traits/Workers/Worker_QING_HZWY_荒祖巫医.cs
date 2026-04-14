namespace QING_Traits.Traits.Workers
{
    /// <summary>
    /// 荒野祖巫医 Worker — T1纯能力管理型
    ///
    /// 职责：
    /// 管理 QING_HZWY 特性的能力赋予/移除
    /// 关联能力：WildernessPrayer（荒野祈灵）
    ///
    /// 设计说明：
    /// 此特性为纯能力管理型，基类的默认模板方法已完全满足需求
    /// 无需重写任何扩展点
    /// </summary>
    [TraitWorkerFor("QING_HZWY")]
    public class Worker_QING_HZWY : Worker_QING_AbilityBase
    {
    }
}

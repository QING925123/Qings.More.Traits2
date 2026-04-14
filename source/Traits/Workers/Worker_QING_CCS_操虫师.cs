namespace QING_Traits.Traits.Workers
{
    /// <summary>
    /// 操虫师 Worker — T1纯能力管理型
    ///
    /// 职责：
    /// 管理 QING_CCS 特性的能力赋予/移除
    /// 关联能力：QING_PrimalTaming（始源驯化）
    ///
    /// 设计说明：
    /// 此特性为纯能力管理型，基类的默认模板方法已完全满足需求
    /// 无需重写任何扩展点
    /// </summary>
    [TraitWorkerFor("QING_CCS")]
    public class Worker_QING_CCS : Worker_QING_AbilityBase
    {
    }
}

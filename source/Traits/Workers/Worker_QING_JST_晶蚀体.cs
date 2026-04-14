namespace QING_Traits.Traits.Workers
{
    /// <summary>
    /// 晶蚀体 Worker — T1纯能力管理型
    /// 
    /// 职责：
    /// 管理 QING_JST 特性的能力赋予/移除
    /// 关联能力：QING_CrystalShield（晶化护盾）
    /// 
    /// 设计说明：
    /// 此特性为纯能力管理型，基类的默认模板方法已完全满足需求
    /// 无需重写任何扩展点
    /// </summary>
    [TraitWorkerFor("QING_JST")]
    public class Worker_QING_JST : Worker_QING_AbilityBase
    {
    }
}

namespace QING_Traits
{
    /// <summary>
    /// 自管理健康状态组件标记接口
    /// 实现此接口的组件表示该健康状态由组件自行管理严重度，
    /// 框架不应因条件不满足而移除它们
    /// 共享组件：新旧框架共同使用
    /// </summary>
    public interface ISelfManagedHediffComp
    {
    }
}

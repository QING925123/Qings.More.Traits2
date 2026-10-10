using HarmonyLib;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 补丁模块接口 - 所有补丁模块必须实现此接口
    /// 用于统一管理和注册补丁
    ///
    /// ── 模块四条契约 ──
    /// 1. 命名契约：ModuleName 全局唯一，且必须与模块名下补丁类标注的
    ///    [QingPatchOwner("模块名")] 完全一致（序数比较，区分大小写）。
    ///    写错的后果不是静默放过，而是审计器把该模块的补丁判为 Dangling（标签无效）。
    /// 2. 幂等契约：Patch() 必须可以安全地重复调用且结果一致。
    ///    注册流程在模块装配失败时会尝试回滚，非幂等的 Patch 会在回滚路径上留下残骸。
    /// 3. 对称契约：Unpatch() 必须与 Patch() 严格对称——Patch 打过什么就卸载什么。
    ///    统一卸载（PatchRegistry.UnpatchAllChannels）完全依赖这条对称性；
    ///    不对称会让「已卸载」变成假象：补丁仍然活着，但没人再知道它的存在。
    /// 4. 取实例契约：模块内部禁止自行 new Harmony。
    ///    主干从 PatchRegistry.MainHarmony 取；确需独立卸载粒度或兼容外部 Mod 时，
    ///    走 PatchRegistry.GetFallbackChannel 申请一条登记在册的分线通道。
    /// </summary>
    public interface IPatchModule
    {
        /// <summary>
        /// 模块名称
        /// </summary>
        string ModuleName { get; }

        /// <summary>
        /// 模块描述
        /// </summary>
        string ModuleDescription { get; }

        /// <summary>
        /// 注册补丁
        /// </summary>
        /// <param name="harmony">Harmony实例</param>
        void Patch(Harmony harmony);

        /// <summary>
        /// 反注册补丁
        /// </summary>
        /// <param name="harmony">Harmony实例</param>
        void Unpatch(Harmony harmony);
    }
}

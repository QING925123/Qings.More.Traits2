using HarmonyLib;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 补丁模块接口 - 所有补丁模块必须实现此接口
    /// 用于统一管理和注册补丁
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

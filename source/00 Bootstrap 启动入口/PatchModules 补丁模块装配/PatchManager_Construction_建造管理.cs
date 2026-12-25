using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.PatchSystem.Construction
{
    /// <summary>
    /// 建造管理模块 - 统一处理所有与建造相关的补丁
    /// 包括：建筑完成、建筑生成等
    /// </summary>
    public class PatchManager_Construction_建造管理 : IPatchModule
    {
        public string ModuleName => "Construction";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 匠师同盟建筑品质提升补丁已统一归入 Crafting 模块（PatchManager_Crafting_制作管理）
            // 鸿图华构的补丁需要单独处理
        }

        public void Unpatch(Harmony harmony)
        {
            // 暂无需要反注册的补丁
        }
    }
}

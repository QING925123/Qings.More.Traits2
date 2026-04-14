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
        public string ModuleDescription => "处理建造相关事件，包括建筑完成、建筑生成等";

        public void Patch(Harmony harmony)
        {
            // 匠师同盟和鸿图华构的补丁需要单独处理
            // 这里只注册框架，具体实现保留在原文件中
            // 未来可以迁移到这里
        }

        public void Unpatch(Harmony harmony)
        {
            // 暂无需要反注册的补丁
        }
    }
}

using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits.PatchSystem.Social
{
    /// <summary>
    /// 社交管理模块 - 统一处理所有与社交相关的补丁
    /// 包括：消息系统、Pawn生成时的特性消息检查等
    /// </summary>
    public class PatchManager_Social_社交管理 : IPatchModule
    {
        public string ModuleName => "Social";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

        public void Patch(Harmony harmony)
        {
            // 注意：SpawnSetup补丁已统一移至Message模块（Pawn_SpawnSetup_UnifiedPatch）
            // 避免与VTE等mod产生冲突
            // 社交相关的逻辑已整合到统一的SpawnSetup补丁中
        }

        public void Unpatch(Harmony harmony)
        {
            // 注意：SpawnSetup补丁的移除已在Message模块处理
        }

        /// <summary>
        /// 社交模块说明
        /// SpawnSetup补丁已统一至Message模块（Pawn_SpawnSetup_UnifiedPatch）
        /// 此模块保留用于未来扩展社交相关功能
        /// </summary>
    }
}

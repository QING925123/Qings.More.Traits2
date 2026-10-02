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
        public string ModuleDescription => "处理社交相关事件，包括消息系统、Pawn生成检查等";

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

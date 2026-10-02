using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    [StaticConstructorOnStartup]
    public static class StackLimitFixer
    {
        private static readonly List<string> DefsToFix =
        [
            "TraitExtractor",
            "TraitRemover",
            "TraitCopier",
            "QING_TraitMutationAgent",
            "QING_ArchotechTraitExtractor"
        ];

        static StackLimitFixer()
        {
            // 方案 1: 尝试 Patch OgreStack
            PatchOgreStack();

            // 方案 2: 使用多层延迟事件作为保底
            LongEventHandler.QueueLongEvent(() =>
            {
                LongEventHandler.QueueLongEvent(() =>
                {
                    LongEventHandler.QueueLongEvent(() =>
                    {
                        ForceFixStackLimits("Final Fallback");
                    }, "QING_StackFix_Final", false, null);
                }, "QING_StackFix_Delay1", false, null);
            }, "QING_StackFix_Delay2", false, null);
        }

        private static void PatchOgreStack()
        {
            try
            {
                Type ogreType = AccessTools.TypeByName("OgreStack.OgreStackMod");
                if (ogreType != null)
                {
                    MethodInfo targetMethod = AccessTools.Method(ogreType, "ModifyStackSizes");
                    if (targetMethod != null)
                    {
                        new Harmony("QING.StackFix").Patch(
                            targetMethod,
                            postfix: new HarmonyMethod(typeof(StackLimitFixer), nameof(OgreStack_Postfix))
                        );
                        LogUtil.Message("[QING_Traits] Detected OgreStack. Applied compatibility patch to prevent item stacking.");
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"[QING_Traits] Failed to patch OgreStack: {ex.Message}");
            }
        }

        public static void OgreStack_Postfix()
        {
            ForceFixStackLimits("OgreStack Postfix");
        }

        private static void ForceFixStackLimits(string source)
        {
            bool anyChanged = false;
            foreach (string defName in DefsToFix)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def != null && def.stackLimit > 1)
                {
                    def.stackLimit = 1;
                    // 只有当 drawGUIOverlay 原本是为了显示堆叠数时才关掉它，
                    // 但有些物品可能需要 Overlay 显示其他信息，所以这里谨慎修改。
                    // OgreStack 会把 stackLimit > 1 的物品 drawGUIOverlay 设为 true。
                    // 我们把它改回 1，通常不需要改 drawGUIOverlay，或者可以设回默认值。
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                LogUtil.Message($"[QING_Traits] Stack limits enforced to 1 by {source}.");
            }
        }
    }
}

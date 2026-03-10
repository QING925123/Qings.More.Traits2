using HarmonyLib;
using RimWorld;
using System;
using System.Linq;
using System.Reflection;
using Verse;

namespace QING_Traits
{
    [StaticConstructorOnStartup]
    public static class 角色编辑器终极兼容补丁
    {
        // 存储上次刷新的pawn，避免重复处理
        private static Pawn lastProcessedPawn;
        private static int lastProcessedTick;

        static 角色编辑器终极兼容补丁()
        {
            if (!ModsConfig.IsActive("aRandomKiwi.CharacterEditor")) return;

            try
            {
                var harmony = new Harmony("Q.M.CharacterEditor.FinalFix");

                // 挂钩角色编辑器的界面刷新方法<sup data-citation='{&quot;id&quot;:24,&quot;url&quot;:&quot;﻿// Decompiled with JetB...     }\r\n    }\r\n  }\r\n}\r\n&quot;,&quot;title&quot;:&quot;﻿// Decompiled with JetB...     }\r\n    }\r\n  }\r\n}\r\n&quot;,&quot;content&quot;:&quot;ASetNextFaceTattoo CEditorAPIPawnSetFaceTattootrue, false; CEditorAPIUpdateGraphics; private void ASetPrevFaceTattoo CEditorAPIPawnSetFaceTattoofalse, false; CEditorAPIUpdateGraphics; private void AOn&quot;}'>24</sup>
                var ceAssembly = Assembly.Load("CharacterEditor");
                var ceType = ceAssembly.GetType("CharacterEditor.CEditor");
                var updateGraphicsMethod = ceType.GetMethod("UpdateGraphics", BindingFlags.Instance | BindingFlags.Public);

                harmony.Patch(updateGraphicsMethod, postfix:
                    new HarmonyMethod(typeof(角色编辑器终极兼容补丁), nameof(PostUpdateGraphics)));

                LogUtil.Message("[青的更多特性] 成功挂钩角色编辑器刷新事件");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"初始化角色编辑器补丁失败: {ex}");
            }
        }

        // 角色编辑器完成任何修改后会调用此方法
        private static void PostUpdateGraphics(object __instance)
        {
            try
            {
                // 获取当前编辑的pawn
                var apiField = __instance.GetType().GetField("API", BindingFlags.Static | BindingFlags.Public);
                var api = apiField.GetValue(null);
                var pawnProp = api.GetType().GetProperty("Pawn");

                // 防重复处理
                if (pawnProp.GetValue(api) is not Pawn pawn || pawn == lastProcessedPawn || GenTicks.TicksGame - lastProcessedTick < 60)
                    return;

                lastProcessedPawn = pawn;
                lastProcessedTick = GenTicks.TicksGame;

                // 强制同步特性数据
                var manager = Current.Game.GetComponent<GameComponent_QingTraits>();
                if (manager == null) return;

                // 1. 彻底清理该小人的所有旧运行时实例及其关联状态
                var oldInstances = manager.RuntimeInstances.Where(ri => ri.p == pawn).ToList();
                foreach (var oldInst in oldInstances)
                {
                    // 强制执行清理（无论是否死亡）
                    if (oldInst.data?.hediffApplications != null)
                    {
                        foreach (var app in oldInst.data.hediffApplications)
                        {
                            oldInst.RemoveAllHediffsForApplication(app);
                        }
                    }
                    manager.RuntimeInstances.Remove(oldInst);
                }

                // 2. 完全重新扫描特性并创建新实例
                if (pawn.story?.traits != null)
                {
                    manager.UpdateQingData(pawn);

                    // 3. 立即触发新实例的强制检查 (-1)
                    var newInstances = manager.RuntimeInstances.Where(ri => ri.p == pawn).ToList();
                    foreach (var inst in newInstances)
                    {
                        inst.CheckHediffGive(-1);
                    }
                }

                // 刷新健康状态显示
                pawn.health?.Notify_HediffChanged(null);
                LogUtil.Message($"[青的更多特性] 已完成对{pawn.LabelShort}的特性数据强制同步");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"处理角色编辑器刷新时出错: {ex}");
            }
        }
    }
}

using HarmonyLib;
using RimWorld;
using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Verse;

namespace QING_Traits.PatchSystem.Event
{
    // handler 宿主类是 PatchManager_Event_事件管理 的嵌套类，不在此命名空间顶层
    using EventSystemPatches = QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventSystemPatches;

    // ══════════════════════════════════════════════════════════════════════════
    // 事件系统拦截补丁：7 条，一条一个 [HarmonyPatch] 类
    //
    // 与 Patch_EventCounter_事件计数器补丁.cs 同一套设计理由（隔离粒度、一行转发），
    // 差别在于这 7 条不是纯计数，而是「拦截 / 改写」原版行为：
    //   · MoodOffset / PsychicDrone / SkillDescription / Interval —— 改写返回值或 IL
    //   · IncidentWorker.TryExecute —— 事后通知 + Finalizer 兜异常
    //   · AddHediff Prefix —— 唯一拦截入口，串到 Qing_EventSystem.OnHediffAdding 事件总线
    //   · Quest.End —— 事后通知
    // 因此本组的 handler 方法与其它子系统的「唯一入口」约定强相关，
    // 改签名前先看调用方，不要只看本文件。
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>心情偏移计算：允许特性系统介入改写结果</summary>
    [HarmonyPatch(typeof(Thought), nameof(Thought.MoodOffset))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_ThoughtMoodOffset
    {
        [HarmonyPostfix]
        public static void Postfix(Thought __instance, ref float __result)
        {
            EventSystemPatches.Thought_MoodOffset_Postfix(__instance, ref __result);
        }
    }

    /// <summary>
    /// 心灵无人机：允许特性系统抑制该负面心情来源
    ///
    /// 目标用字符串而非 nameof：CurrentStateInternal 在 1.7 里不是 public，
    /// 写 nameof 编不过。原实现同样用字符串。
    /// </summary>
    [HarmonyPatch(typeof(ThoughtWorker_PsychicDrone), "CurrentStateInternal")]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_PsychicDrone
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn p, ref ThoughtState __result)
        {
            return EventSystemPatches.ThoughtWorker_PsychicDrone_Prefix(p, ref __result);
        }
    }

    /// <summary>
    /// 事件执行完成：广播执行结果
    ///
    /// 同时挂 Postfix 与 Finalizer，两者必须留在同一个类里：
    /// Finalizer 是修复 VTE 引发的「Collection was modified」用的，
    /// 拆到不同类会让「谁兜的异常」变得不可读。
    /// </summary>
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.TryExecute))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_IncidentTryExecute
    {
        [HarmonyPostfix]
        public static void Postfix(IncidentWorker __instance, IncidentParms parms, ref bool __result)
        {
            EventSystemPatches.IncidentWorker_TryExecute_Postfix(__instance, parms, ref __result);
        }

        /// <summary>返回 null 保留原异常语义，返回其它异常则替换——原 handler 已决定策略</summary>
        [HarmonyFinalizer]
        public static Exception Finalizer(Exception __exception)
        {
            return EventSystemPatches.IncidentWorker_TryExecute_Finalizer(__exception);
        }
    }

    /// <summary>技能描述构建：允许特性系统追加说明文字</summary>
    [HarmonyPatch(typeof(SkillUI), "GetSkillDescription")]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_SkillDescription
    {
        [HarmonyPostfix]
        public static void Postfix(SkillRecord sk, ref string __result)
        {
            EventSystemPatches.SkillUI_GetSkillDescription_Postfix(sk, ref __result);
        }
    }

    /// <summary>技能遗忘速度：IL 层改写间隔值</summary>
    [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Interval))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_SkillForgetRate
    {
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            return EventSystemPatches.SkillRecord_Interval_Transpiler(instructions);
        }
    }

    /// <summary>
    /// 健康状态添加前：AddHediff 的**唯一拦截入口**
    ///
    /// 全模块只有这一个 AddHediff Prefix。灵体捕手 / 老饕 / 机械师网络羁绊 / 技术融合
    /// 四个功能都改为订阅 Qing_EventSystem.OnHediffAdding，不再各自挂 Prefix——
    /// 多个 Prefix 拦同一方法时，谁先执行决定谁说了算，而执行顺序对作者并不透明。
    ///
    /// Priority.First 保证本总线最先跑，后面的补丁看到的是「事件总线已经表过态」的结果。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)])]
    [HarmonyPriority(Priority.First)]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_AddHediff
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn_HealthTracker __instance, Hediff hediff, BodyPartRecord part, DamageInfo? dinfo)
        {
            return EventSystemPatches.Pawn_HealthTracker_AddHediff_Prefix(__instance, hediff, part, dinfo);
        }
    }

    /// <summary>任务结束：广播结束结果</summary>
    [HarmonyPatch(typeof(Quest), nameof(Quest.End))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventSystem_QuestEnd
    {
        // 原版拒绝已经结束的任务，但 Postfix 仍会运行。只派发真正的首次结算。
        [HarmonyPrefix]
        public static void Prefix(Quest __instance, out bool __state) => __state = !__instance.Historical;

        [HarmonyPostfix]
        public static void Postfix(Quest __instance, QuestEndOutcome outcome, bool __state)
        {
            History.GameComponent_TraitHistory.Instance?.Quests.Changed(__instance);
            if (__state && __instance.Historical) EventSystemPatches.Quest_End_Postfix(__instance, outcome);
        }
    }
}

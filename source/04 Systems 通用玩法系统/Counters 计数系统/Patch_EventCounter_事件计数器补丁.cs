using HarmonyLib;
using QING_Traits.EventSystem;
using RimWorld;
using System.Collections.Generic;
using Verse;
using Verse.AI;

namespace QING_Traits.PatchSystem.Event
{
    // handler 宿主类是 PatchManager_Event_事件管理 的嵌套类，不在此命名空间顶层，
    // 不写别名就得在每处调用前挂一长串限定名
    using EventCounterPatches = QING_Traits.PatchSystem.Event.PatchManager_Event_事件管理.EventCounterPatches;

    // ══════════════════════════════════════════════════════════════════════════
    // 事件计数器补丁：一条一个 [HarmonyPatch] 类
    //
    // 【为什么一条一个类，而不是一个类装全部补丁】
    // PatchAssembler 的隔离粒度是「类」——逐类 try/catch，一类装配失败不影响其他类。
    // 若把全部补丁塞进一个类，PatchClassProcessor 会在一次 Patch() 里处理全部方法，
    // 任一方法的目标解析失败就会拖垮整类，隔离粒度退化成「批」。
    //
    // 【为什么方法体只有一行转发】
    // 真正的计数逻辑仍在 EventCounterPatches 里：它持有跨补丁共享的计数器状态，
    // 且被其它模块直接调用。搬走方法体会把共享状态打散，收益为零、风险不小。
    // 本文件只负责「声明补丁目标」，一行转发，目标一览无余。
    //
    // 【与原实现的等价性】
    // 2026-11 之前这些补丁在 PatchManager_Event_事件管理 里用 harmony.Patch + AccessTools.Method
    // 程序化注册，Patch 与 Unpatch 各写一遍目标（40 个 AccessTools.Method 表达式）。
    // 改为特性类后：目标由 [HarmonyPatch] 声明、由 PatchAssembler 逐类装配，
    // 不再有手写卸载清单，也就没有「装了却卸不掉」的可能。
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>伤害结算前：记录攻击来源，供后续计数判定</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_PreApplyDamage
    {
        [HarmonyPrefix]
        public static void Prefix(Pawn __instance, ref DamageInfo dinfo, out HediffComp_FatalAvoidance __state)
        {
            __state = HediffComp_FatalAvoidance.Capture(__instance);
            EventCounterPatches.PreApplyDamagePrefix(__instance, ref dinfo);
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Pawn __instance, ref DamageInfo dinfo, ref bool absorbed,
            HediffComp_FatalAvoidance __state)
        {
            __state?.TryAbsorb(__instance, ref dinfo, ref absorbed);
        }
    }

    /// <summary>死亡：记录击杀事件</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_PawnKill
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn __instance, DamageInfo? dinfo, bool __runOriginal)
        {
            if (__runOriginal && __instance.Dead)
                EventCounterPatches.Pawn_Kill_Postfix(__instance, dinfo);
        }
    }

    /// <summary>进餐：记录进食事件（触发"吃什么"类特性判定）</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_Ingested
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn ingester)
        {
            EventCounterPatches.IngestedPostfix(ingester);
        }
    }

    /// <summary>
    /// 健康状态添加后：记录患病/受伤事件
    ///
    /// 目标必须显式给 argumentTypes——AddHediff 有两个重载，
    /// 只写方法名会让 Harmony 在「按名查找」时抛 AmbiguousMatchException。
    /// Priority.Last 是为了让本计数排在其它 AddHediff 补丁之后，
    /// 计数时看到的是补丁处理完的最终状态。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        [typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult)])]
    [HarmonyPriority(Priority.Last)]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_AddHediff
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn_HealthTracker __instance, Hediff hediff)
        {
            using var counter = PerfMonitor.MeasureMountHook(PerfModule.MountCounter);
            EventCounterPatches.AddHediffPostfix(__instance, hediff);
        }
    }

    /// <summary>建造完成：记录建造事件</summary>
    [HarmonyPatch(typeof(Frame), nameof(Frame.CompleteConstruction))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_FrameCompleteConstruction
    {
        [HarmonyPostfix]
        public static void Postfix(Frame __instance, Pawn worker)
        {
            EventCounterPatches.Frame_CompleteConstruction_Postfix(__instance, worker);
        }
    }

    // 只在原版已生成收获物时计数，跳转、空割和失败均不发事件。
    [HarmonyPatch(typeof(QuestManager), nameof(QuestManager.Notify_PlantHarvested))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_PlantHarvested
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn worker, Thing harvested, bool __runOriginal)
        {
            if (__runOriginal && harvested?.stackCount > 0)
                EventCounterPatches.HarvestCompleted(worker);
        }
    }

    /// <summary>研究完成：记录研究事件</summary>
    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_FinishProject
    {
        [HarmonyPostfix]
        public static void Postfix(ResearchManager __instance, ResearchProjectDef proj, Pawn researcher, bool __runOriginal)
        {
            ConditionCheckers.ResearchProgressChecker.Invalidate();
            if (!__runOriginal || proj?.IsFinished != true) return;
            EventCounterPatches.ResearchCompleted();
            if (researcher != null)
                PatchManager_EventTriggerNodes.TriggerSingle(QING_EventTriggerNodeType.ResearchCompleted, researcher);
        }
    }

    [HarmonyPatch(typeof(RecordsUtility), nameof(RecordsUtility.Notify_BillDone))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_BillDone
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn billDoer, bool __runOriginal)
        {
            if (__runOriginal && billDoer?.jobs?.curDriver is JobDriver_DoBill)
                EventCounterPatches.BillCompleted(billDoer, billDoer.CurJob?.bill?.recipe);
        }
    }

    /// <summary>社交互动：记录对话事件</summary>
    [HarmonyPatch(typeof(Pawn_InteractionsTracker), nameof(Pawn_InteractionsTracker.TryInteractWith))]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_TryInteractWith
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn_InteractionsTracker __instance, Pawn ___pawn, Pawn recipient,
            InteractionDef intDef, bool __result)
        {
            EventCounterPatches.TryInteractWith_Postfix(__instance, __result);
            if (__result && intDef == InteractionDefOf.Chitchat) BestFriend.Boast(___pawn, recipient);
        }
    }

    /// <summary>只有实际完成开采的角色获得计数，普通岩石与矿石遵循相同规则。</summary>
    [HarmonyPatch(typeof(Mineable), nameof(Mineable.DestroyMined), [typeof(Pawn)])]
    [QingPatchOwner("Event")]
    internal static class Patch_EventCounter_DestroyMined
    {
        [HarmonyPostfix]
        public static void Postfix(Mineable __instance, Pawn pawn, bool __runOriginal)
        {
            if (__runOriginal && __instance.Destroyed)
                EventCounterPatches.MineCompleted(pawn);
        }
    }
}

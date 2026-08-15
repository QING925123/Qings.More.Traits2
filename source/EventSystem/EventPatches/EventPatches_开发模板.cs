using HarmonyLib;
using RimWorld;
using Verse;

// ═══════════════════════════════════════════════════════════════════════════════
//  事件开发指引（EventPatches）
//
//  【优先推荐：节点模式（无需写代码）】
//  常见触发点已预置为代码节点（PatchManager_EventTriggerNodes），
//  添加"同一触发点的新事件"只需要在 Defs/EventDefs/QING_EventDefs.xml 中：
//    1. 添加一个 QING_EventTriggerNodeDef 节点实例（nodeType + eventKey + 过滤条件）
//    2. 添加一个 QING_EventDef 事件 Def（chance/useTraitChoices/rewards/文案 key）
//    3. 在 Keyed 翻译文件（中英）补充文案
//  已预置节点：Marriage（结婚）/ Birth（生子，需 Biotech）/ FamilyMemberDied（亲人离世）
//              / Resurrected（复活）
//  骑士爵位事件不在此列：由 Patch_职位晋升钩子 监听 OnPostTitleChanged 触发
//  （首次获得 Knight 爵位时调 Qing_EventTriggerCenter.TryTrigger）
//
//  【什么时候需要写补丁？】
//  仅当遇到预置节点之外的"全新触发点"时（如突袭结束、任务完成等），
//  在本文件新建补丁类，拦截原版方法后调用：
//    PatchManager_EventTriggerNodes.TriggerNodes(新节点类型, [pawn1, pawn2]);
//  或直接调用 Qing_EventTriggerCenter.TryTrigger(pawn, "QING.Event.XXX")。
//
//  【新节点扩展步骤】
//    1. 在 QING_EventTriggerNodeDef_触发节点定义.cs 的枚举中新增节点类型
//    2. 在 PatchManager_EventTriggerNodes 中新增对应 [HarmonyPatch] 补丁类
//    3. 在 TriggerNodes 的过滤逻辑中补充需要的条件判断（如性别过滤已内置）
//    4. 新 .cs 文件注册进 QING_Traits.csproj，执行 deploy.ps1
// ═══════════════════════════════════════════════════════════════════════════════

namespace QING_Traits.EventSystem.EventPatches
{
    /// <summary>
    /// 【示例模板】全新触发点补丁 —— 仅用于预置节点未覆盖的场景
    ///
    /// 使用时：复制本类，改方法签名与 key，然后配置对应事件。
    /// </summary>
    //[HarmonyPatch(typeof(XXX), "YYY")]
    //public static class Patch_新触发点_示例
    //{
    //    public static void Postfix(Pawn pawn)
    //    {
    //        // 触发 "QING.Event.XXX" 事件（概率/冷却/奖励/文案由 XML 控制）
    //        Qing_EventTriggerCenter.TryTrigger(pawn, "QING.Event.XXX");
    //    }
    //}
}

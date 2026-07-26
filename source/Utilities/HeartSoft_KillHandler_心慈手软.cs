using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 心慈手软特性 - 击杀事件处理器
    /// 架构说明：通过补丁管理中心的统一 Pawn.Kill Postfix 触发
    /// 本类提供 TryProcessKill() 公共静态方法供补丁中心调用
    /// </summary>
    public static class HeartSoft_KillHandler
    {
        /// <summary>
        /// 处理心慈手软特性的击杀逻辑 - 由补丁管理中心统一调用
        /// 当有心慈手软的角色杀死人类时，添加心情惩罚
        /// </summary>
        public static void TryProcessKill(Pawn killer, Pawn victim)
        {
            try
            {
                // 击杀者必须是人类
                if (killer?.RaceProps.Humanlike != true) return;

                // 被杀者必须是人类
                if (victim?.RaceProps.Humanlike != true) return;

                // 检查击杀者是否拥有"心慈手软"特性
                if (killer.story?.traits?.HasTrait(DefDatabase<TraitDef>.GetNamed("QING_XCSR", false)) != true)
                    return;

                // 添加心情记忆
                if (ThoughtMaker.MakeThought(ThoughtDef.Named("QING_XCSR_KilledHuman")) is Thought_Memory memory)
                {
                    killer.needs?.mood?.thoughts?.memories?.TryGainMemory(memory);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING_Traits] [心慈手软] 击杀处理异常: {ex}");
            }
        }
    }
}

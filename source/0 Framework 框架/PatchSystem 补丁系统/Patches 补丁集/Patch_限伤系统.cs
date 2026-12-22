using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 限伤系统统一入口补丁
    /// 
    /// ═══════ 关键补丁点说明 ═══════
    /// 补丁目标：Pawn.PreApplyDamage(ref DamageInfo dinfo, ref bool absorbed)
    /// 这是 RimWorld 伤害链路的最前端入口（护甲计算之前），
    /// 是唯一能「真正截断伤害」的可靠位置。
    /// 
    /// ═══════ 优先级设计 ═══════
    /// Priority.Last = 让它在其他伤害补丁之后执行：
    ///   确保其他前置伤害修正（如原版护盾吸收）先跑完，
    ///   然后我们的限伤补丁对「最终实际受到的伤害」再做上限/下限钳制
    /// 
    /// ═══════ 两轮处理算法 ═══════
    ///   第一轮 MaxLimit：遍历所有限伤Comp → 找最终最小的伤害（最严格上限）
    ///   第二轮 MinLimit：遍历所有限伤Comp → 找最终最大的伤害（最严格下限）
    /// → 保证「多个限伤Comp叠加」结果唯一，不依赖遍历顺序
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    [QingPatchOwner("Combat")]
    internal static class Patch_限伤系统
    {
        [HarmonyPriority(Priority.Last)]
        public static void Prefix(Pawn __instance, ref DamageInfo dinfo)
        {
            // 防御性空值：避免NullReference（这是伤害入口，必须稳）
            if (__instance == null) return;
            if (__instance.health?.hediffSet?.hediffs == null) return;
            if (dinfo.Amount <= 0f) return; // 0或负伤害不处理（负的可能是治疗）

            // 手术摘除/截肢走 SurgicalCut（Recipe_RemoveBodyPart.DamagePart 注入 99999 点）。
            // 若被限伤截断，部位不会判定为被破坏，但手术在伤害前已按原版 SpawnThingsFromHediffs
            // 生成过植入体物品，会形成「部位还在 + 植入体掉出来」的复制漏洞。
            if (dinfo.Def == DamageDefOf.SurgicalCut) return;

            // ─────── 收集宿主身上所有的限伤组件 ───────
            // 通过 Qing_DamageLimiterCache 按 Pawn 缓存查找，避免每次受击都全量扫描
            // hediffs；无组件的 Pawn 走 O(1) 快路径直接返回。
            List<HediffComp_DamageLimiter> comps;
            try
            {
                comps = Qing_DamageLimiterCache.GetLimiters(__instance);
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"[限伤系统] 收集Comp异常（已跳过，不影响原伤害）: {ex}");
                return;
            }

            if (comps == null || comps.Count == 0) return;

            float currentDamage = dinfo.Amount;
            bool anyChanged = false;

            // ═══════════════════════════════════
            // 第一轮：所有组件的 上限限伤
            //   多个限伤组件同时存在 → 取处理后最小的那个（最严格）
            //   例：A说限伤6，B说限伤30 → 最终以6为准
            // ═══════════════════════════════════
            float afterMax = currentDamage;
            foreach (HediffComp_DamageLimiter comp in comps)
            {
                // 调用完整处理（会扣次数、触发效果）——只在第一轮
                float candidate = comp.TryApplyLimit(afterMax, dinfo, out _, out _);
                if (candidate < afterMax)
                {
                    afterMax = candidate;
                    anyChanged = true;
                }
            }

            // ═══════════════════════════════════
            // 第二轮：所有组件的 下限限伤（只读模式，不重复扣次数）
            //   多个下限组件同时存在 → 取最高的那个下限（最严格）
            //   例：A说≥2，B说≥4 → 最终以≥4为准
            // ═══════════════════════════════════
            float afterMin = afterMax;
            foreach (HediffComp_DamageLimiter comp in comps)
            {
                float peekMin = comp.PeekMinLimitOnly(afterMin, dinfo);
                if (peekMin > afterMin)
                {
                    afterMin = peekMin;
                    anyChanged = true;
                    // 这里有个副作用：第一轮没触发下限的，第二轮可能触发
                    // 但为了不重复扣次数，我们接受「第二轮触发的不扣次数」
                    // 如果小可爱要严格计数，后续可以在Comp里加「PeekAndConsumeMin」方法
                }
            }

            if (anyChanged && afterMin != dinfo.Amount)
            {
                dinfo.SetAmount(afterMin);
            }
        }
    }
}

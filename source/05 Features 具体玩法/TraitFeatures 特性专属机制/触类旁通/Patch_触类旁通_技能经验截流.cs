using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 「触类旁通」特性 —— 技能经验截流
    ///
    /// 【目标】<c>RimWorld.SkillRecord.Learn(float xp, bool direct = false, bool ignoreLearnRate = false)</c>
    /// 1.7 反编译原文（MVID f0128cc1b67646e4b20933a388107581，memberId ...:06008A18:M）：
    /// <code>
    /// if (TotallyDisabled || (xp &lt; 0f &amp;&amp; levelInt == 0)) return;
    /// if (xp &gt; 0f &amp;&amp; !ignoreLearnRate) xp *= LearnRateFactor(direct);
    /// xpSinceLastLevel += xp;
    /// if (!direct) xpSinceMidnight += xp;
    /// ...（升级循环、14 级 Tale、20 级封顶、负经验降级、MoteMaker.ThrowText）
    /// </code>
    ///
    /// 【做法】Prefix 拦截正向经验：
    ///   - 复刻原版的「学习速率修正」与「每日饱和记账」（xpSinceMidnight）
    ///   - 把修正后的经验 × <see cref="CLPTPoolData.XpToPoolRate"/> 塞进经验池
    ///   - 返回 false，阻止原方法执行 → 技能不再自然上涨
    /// 负经验（技能降级类）放行，不做特殊处理 —— 本特性只接管「涨」不接管「降」。
    ///
    /// 【与「遗忘」的分工】
    /// 原版 <c>SkillRecord.Interval</c> 的遗忘是直接改 <c>xpSinceLastLevel</c>，
    /// **不经过 Learn**，所以这里放行负经验后，遗忘路径天然不受影响。
    /// 池子自己也不做流失（见 CLPTPoolData 类注释），两套账各算各的。
    ///
    /// 【为什么不 Transpiler】
    /// Prefix 直接 `return false` 就能完整取代原方法，逻辑更短、可读性更好、
    /// 与原版升级循环的耦合更少；Transpiler 要手动重排 IL，收益为零。
    ///
    /// 【调用面体检】
    /// `SkillRecord.Learn` 是原版唯一的技能经验入口（射击、医疗、做饭、施法全走它），
    /// 所以在这里拦一刀即可覆盖全部来源，不需要额外挂钩任何工作类型。
    /// 拦截条件极窄：只有身上有 <c>QING_CLPT</c> 特性的角色才走新路径，
    /// 其它角色、其它 Mod 的调用完全不受影响。
    /// </summary>
    [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Learn))]
    [QingPatchOwner("Trait")]
    internal static class Patch_CLPT_SkillRecordLearn
    {
        /// <summary>
        /// 经验截流。
        /// </summary>
        /// <param name="__instance">技能记录</param>
        /// <param name="xp">原始经验（负数为降级方向）</param>
        /// <param name="direct">true = 直接经验（不记入每日饱和）</param>
        /// <param name="ignoreLearnRate">true = 跳过学习速率修正</param>
        /// <returns>false 表示接管，原方法不再执行</returns>
        [HarmonyPrefix]
        private static bool Prefix(SkillRecord __instance, float xp, bool direct, bool ignoreLearnRate)
        {
            if (__instance == null) return true;
            if (xp <= 0f) return true;   // 负经验与零经验放行，本特性不接管「降」

            // 与原版 Learn 第一行的判定对齐：技能被完全禁用时什么都不发生。
            // 提前到 Has / GetOrCreate 之前 —— 既省两次查表，
            // 也避免给「技能全禁」的角色建一个永远用不上的空池子。
            if (__instance.TotallyDisabled) return true;

            Pawn holder = __instance.Pawn;
            if (StarArchive.Injecting == __instance) return true;
            if ((direct || ignoreLearnRate) && holder.health?.hediffSet.HasHediff(StarDefs.QING_StarAvatar) == true)
                return false;
            if (!QING_CLPTTraitCache.Has(holder)) return true;

            // 只有在特性存在时才建池子，避免给无关角色留空条目
            CLPTPoolData pool = GameComponent_QING_CLPTManager.Instance?.GetOrCreate(holder);
            if (pool == null) return true;

            // 复刻原版的速率修正顺序：先乘学习速率，再进每日记账
            float effective = xp;
            if (!ignoreLearnRate)
            {
                effective *= __instance.LearnRateFactor(direct);
            }
            if (!direct)
            {
                __instance.xpSinceMidnight += effective;
            }

            // 进池的是「修正后的经验」，所以高热情、高学习倍率同样加速积累
            pool.AddXp(effective);
            return false;
        }
    }
}

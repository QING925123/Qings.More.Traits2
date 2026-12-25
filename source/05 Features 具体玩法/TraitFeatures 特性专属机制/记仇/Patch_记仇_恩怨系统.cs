using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 「记仇」特性的行为层补丁
    ///
    /// 本文件只负责「把好感数字翻译成行为」，好感本身的记账放大
    /// 追加在 Patch_特性心情统一修正.cs 的 TryGainMemory Postfix 里
    /// （主人拍板的合并方案，避免同一目标方法挂两个 Postfix 类）。
    ///
    /// 三个补丁点：
    ///   ① Pawn.PreApplyDamage          —— 对仇人下死手（伤害 ×1.15）
    ///   ② TendUtility.CalculateBaseTendQuality —— 对仇人治得敷衍（质量 ×0.7）
    ///   ③ Trait.TipString              —— 悬浮说明显示「最恨 / 最感激的人」
    ///
    /// 1.7 签名实测（DecompilerServer，Assembly-CSharp MVID 05376757545e4f78b576215804b3ccc6）：
    ///   Pawn.PreApplyDamage : Void PreApplyDamage(ref DamageInfo dinfo, out Boolean absorbed)
    ///     ← 注意 1.6 是返回 bool，1.7 已改成 void，直接把 1.6 写法搬过来会编译失败
    ///   TendUtility.CalculateBaseTendQuality : Single(Pawn doctor, Pawn patient, ThingDef medicine)
    ///   Trait.TipString : String TipString(Pawn pawn)
    ///
    /// 与既有补丁的关系：
    ///   Pawn.PreApplyDamage 上已有 HediffComp_Shield_护盾系统.cs:859 的 [HarmonyPrefix]
    ///   （护盾吸收）。本类挂 [HarmonyPostfix]，阶段不同、职责不交叉，无需合并。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_记仇_恩怨系统
    {
        /// <summary>
        /// 社交记忆的好感位移放大
        ///
        /// 由 Patch_特性心情统一修正.MemoryThoughtHandler_TryGainMemory_DurationPatch
        /// 在 Postfix 末尾调用，属于「同一目标方法合并处理」方案。
        ///
        /// 行为：
        ///   拥有「记仇」特性的人，收到带 otherPawn 的社交记忆时，
        ///   正面的 opinionOffset ×1.5、负面的 ×1.8。
        ///
        /// 为什么负面倍率更高：
        ///   主人要的是「仇记得比恩重」。1.8 与 1.5 的差不算悬殊，
        ///   但配合原版 opinion 的自然回归，长期看负面更难淡忘。
        /// </summary>
        internal static void AmplifyOpinionOffset(Pawn owner, Thought_Memory thought)
        {
            // ── 防御性检查 ──
            if (owner == null || thought == null)
                return;

            if (!EnmityUtility.HasEnmityTrait(owner))
                return;

            // 只处理「针对某个人」的社交记忆（Thought_MemorySocial 及其子类）
            if (thought is not Thought_MemorySocial social)
                return;

            // 「记仇」自己施加的社交记忆不再参与放大，否则会自我递归（-10 被放大成 -18）
            if (social.def?.defName == "QING_Th_Betrayed")
                return;

            // 没有好感位移的记忆（纯心情类）不用管
            if (social.opinionOffset == 0f)
                return;

            float factor = social.opinionOffset < 0f
                ? EnmityUtility.NegativeMemoryFactor
                : EnmityUtility.PositiveMemoryFactor;

            social.opinionOffset *= factor;
        }

        /// <summary>
        /// 有人在场上死亡时的「记仇」反应
        ///
        /// 由 PatchManager_Kill_击杀管理.Kill_Post 直接回调（Pawn.Kill 已由该模块统一占用，
        /// 按补丁合并纪律不另开 Postfix）。
        ///
        /// 注意调用时机：
        ///   此时死者已经 Dead == true，所以不能用 EnmityUtility.IsEnemy（它会把死者判为 false），
        ///   这里直接读 opinion 数值比对阈值。
        ///
        /// 只遍历同地图的殖民者（FreeColonistsSpawned），
        /// 不遍历所有 Pawn —— 有「记仇」的只可能是玩家小人，范围天然收敛。
        /// </summary>
        internal static void NotifyPawnDied(Pawn dead)
        {
            // ── 防御性检查 ──
            if (dead == null)
                return;

            // 只对类人生物产生人际恩怨
            if (dead.RaceProps == null || !dead.RaceProps.Humanlike)
                return;

            Map map = dead.MapHeld;
            if (map?.mapPawns == null)
                return;

            var colonists = map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                Pawn mourner = colonists[i];

                if (mourner == null || mourner == dead)
                    continue;

                if (mourner.Dead || mourner.Destroyed)
                    continue;

                if (!EnmityUtility.HasEnmityTrait(mourner))
                    continue;

                if (mourner.relations == null)
                    continue;

                int opinion = mourner.relations.OpinionOf(dead);

                if (opinion <= EnmityUtility.HostileThreshold)
                {
                    // 仇人死了 —— 账终于划掉
                    TryGainMemory(mourner, "QING_Th_GraveRevenge");
                }
                else if (opinion >= EnmityUtility.FriendlyThreshold)
                {
                    // 恩人死了 —— 那笔账再也还不上
                    TryGainMemory(mourner, "QING_Th_LostBenefactor");
                }
            }
        }

        /// <summary>
        /// 安全地施加心情（defName 找不到时静默跳过，不抛异常）
        /// </summary>
        /// <param name="pawn">接受心情的人</param>
        /// <param name="thoughtDefName">ThoughtDef 的 defName</param>
        /// <param name="otherPawn">社交记忆指向的对象；纯记忆型传 null</param>
        /// <param name="skipIfExists">
        /// true 时：若该 pawn 已经有一条同 def（且同 otherPawn）的记忆，就跳过不再加。
        /// 注意原版 stackLimitForSameOtherPawn 的语义是「挤掉最旧的一条」（会刷新计时），
        /// 而不是「忽略这次」，所以要自己判存在性，否则「冷却」会变成「续杯」。
        /// </param>
        private static void TryGainMemory(Pawn pawn, string thoughtDefName, Pawn otherPawn = null, bool skipIfExists = false)
        {
            if (pawn?.needs?.mood?.thoughts?.memories == null)
                return;

            // 用 GetNamedSilentFail：万一 XML 被删或改名，这里只静默失效，不会把整局游戏打崩
            var def = DefDatabase<ThoughtDef>.GetNamedSilentFail(thoughtDefName);
            if (def == null)
                return;

            if (skipIfExists && HasMemoryOfDef(pawn, def, otherPawn))
                return;

            pawn.needs.mood.thoughts.memories.TryGainMemory(def, otherPawn);
        }

        /// <summary>
        /// 判断 pawn 是否已经有一条指定的记忆（社交记忆还要核对对方）。
        /// 用来给「被辜负」做冷却判定，替代一个额外的计时字段。
        /// </summary>
        private static bool HasMemoryOfDef(Pawn pawn, ThoughtDef def, Pawn otherPawn)
        {
            List<Thought_Memory> list = pawn.needs.mood.thoughts.memories.Memories;
            for (int i = 0; i < list.Count; i++)
            {
                Thought_Memory mem = list[i];
                if (mem.def != def)
                    continue;

                // 纯记忆型（otherPawn 为 null）只比 def；社交记忆必须同一个人
                if (otherPawn == null || mem.otherPawn == otherPawn)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 补丁①：对仇人造成伤害时，伤害乘以 1.15
        ///
        /// 用 Postfix 而不是 Prefix：
        ///   护盾系统已经在 Prefix 阶段改过 dinfo.Amount（吸收），
        ///   我们在吸收后的结果上再乘倍率，语义才是「打仇人更狠」。
        /// </summary>
        [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
        [QingPatchOwner("Trait")]
        public static class Pawn_PreApplyDamage_EnmityPatch
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn __instance, ref DamageInfo dinfo)
            {
                // ── 防御性检查 ──
                if (__instance == null)
                    return;

                if (dinfo.Amount <= 0f)
                    return;

                // 只处理「由某个 Pawn 发起」的伤害；爆炸、火灾、塌方等无主伤害不参与
                if (dinfo.Instigator is not Pawn attacker)
                    return;

                if (attacker == __instance)
                    return;

                // 攻击者必须拥有「记仇」，且把受害者视为仇人
                if (EnmityUtility.IsEnemy(attacker, __instance))
                {
                    dinfo.SetAmount(dinfo.Amount * EnmityUtility.EnemyDamageFactor);
                    return;
                }

                // ── 反向：恩人反手伤害自己 → 「被辜负」 ──
                // skipIfExists = true：这条 15 天的心情还在的时候不再记第二次，
                // 于是「被同一个人辜负」天然有 15 天冷却，不会被打一次刷一条。
                if (EnmityUtility.IsBenefactor(__instance, attacker))
                {
                    TryGainMemory(__instance, "QING_Th_Betrayed", attacker, skipIfExists: true);
                }
            }
        }

        /// <summary>
        /// 补丁②：给仇人治疗时，治疗质量乘以 0.7
        ///
        /// 为什么改质量而不是改速度：
        ///   1.7 的 TendUtility 没有公开的「治疗时长」方法，
        ///   唯一能干净介入的是 CalculateBaseTendQuality（DoTend 内部直接调用它）。
        ///   质量低会延长恢复时间，效果上就是「治得敷衍」，
        ///   而且在健康面板上能看到治疗质量条变短，玩家可感知。
        ///
        /// 只降质量、不拒绝治疗——医者仁心与私人恩怨并存，不至于让小人见死不救。
        /// </summary>
        [HarmonyPatch(typeof(TendUtility), nameof(TendUtility.CalculateBaseTendQuality),
        [
            typeof(Pawn),
            typeof(Pawn),
            typeof(ThingDef)
        ])]
        [QingPatchOwner("Trait")]
        public static class TendUtility_CalculateBaseTendQuality_EnmityPatch
        {
            [HarmonyPostfix]
            public static void Postfix(Pawn doctor, Pawn patient, ref float __result)
            {
                // ── 防御性检查 ──
                if (doctor == null || patient == null)
                    return;

                // 自己给自己治疗不吃惩罚
                if (doctor == patient)
                    return;

                if (!EnmityUtility.IsEnemy(doctor, patient))
                    return;

                __result *= EnmityUtility.EnemyTendQualityFactor;
            }
        }

        /// <summary>
        /// 补丁③：在特性悬浮说明里补上「最恨 / 最感激的人」
        ///
        /// 这是「记账可见化」的关键——
        /// 玩家看不到 opinion 数字时，特性等于黑箱；
        /// 有了这一行，小人为什么突然心情差、为什么对某人下手特别狠，都能对上号。
        ///
        /// 1.7 实测：Trait.TipString(Pawn pawn) 返回 string，Postfix 用 ref __result 追加。
        /// </summary>
        /// <remarks>
        /// 【1.7 隐形陷阱 · 必读】
        /// 1.7 把 Verse.TaggedString 的隐式转换改成了「先去标签」：
        ///     public static implicit operator string(TaggedString t) => t.RawText.StripTags();
        /// 而 TaggedString.ToString() 返回的是 RawText（保留标签）。
        /// Translate() / AsTipTitle() / Colorize() 全都返回 TaggedString，
        /// 所以一旦写成 __result += "…" + "KEY".Translate()，
        /// 编译器会走 TaggedString 的 op_Addition 再隐式转回 string，
        /// 触发 StripTags()，把 __result 里原有的 &lt;color&gt; 标签连同整个特性描述一起脱色。
        /// 因此这里统一补 .ToString()，让拼接全程落在 string 域内。
        /// </remarks>
        [HarmonyPatch(typeof(Trait), nameof(Trait.TipString))]
        [QingPatchOwner("Trait")]
        public static class Trait_TipString_EnmityPatch
        {
            [HarmonyPostfix]
            public static void Postfix(Trait __instance, Pawn pawn, ref string __result)
            {
                // ── 防御性检查 ──
                if (__result == null || pawn == null)
                    return;

                if (__instance?.def?.defName != EnmityUtility.TraitDefName)
                    return;

                // 未在场上（囚禁、运输、未出生）时没有地图可查，只显示通用说明
                if (pawn.Map == null)
                {
                    __result += "\n\n" + "QING_JC_Tip_NoMap".Translate().ToString();
                    return;
                }

                bool appended = false;

                // ── 最恨的人 ──
                if (EnmityUtility.TryFindExtremeOpinion(pawn, wantLowest: true, out Pawn hated, out int hatedOpinion))
                {
                    __result += "\n\n" + "QING_JC_Tip_Hated".Translate(hated.LabelShortCap, hatedOpinion).ToString();
                    appended = true;
                }

                // ── 最感激的人 ──
                if (EnmityUtility.TryFindExtremeOpinion(pawn, wantLowest: false, out Pawn treasured, out int treasuredOpinion))
                {
                    __result += "\n\n" + "QING_JC_Tip_Treasured".Translate(treasured.LabelShortCap, treasuredOpinion).ToString();
                    appended = true;
                }

                // 两头都没有，说明还没跟谁结下真正的恩怨
                if (!appended)
                {
                    __result += "\n\n" + "QING_JC_Tip_Neutral".Translate().ToString();
                }
            }
        }
    }
}

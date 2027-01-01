using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;
using HarmonyLib;

namespace QING_Traits
{
    /// <summary>
    /// 特性突变剂的使用组件：发起交互任务
    /// </summary>
    public class CompTraitMutationAccess : CompUsable
    {
        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            if (extraTarget.Pawn == null) return;

            AcceptanceReport acceptanceReport = this.CanBeUsedBy(extraTarget.Pawn);
            if (!acceptanceReport.Accepted)
            {
                Messages.Message(acceptanceReport.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            // 发起自定义 Job，使用与提取剂一致的交互驱动
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("QING_TraitMutate"), this.parent, extraTarget.Pawn);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job);

            Messages.Message("QING_Message_PrepareMutate".Translate(extraTarget.Pawn.LabelShort), MessageTypeDefOf.NeutralEvent);
        }

        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike) return "QING_TraitItem_HumanOnly".Translate();
            // 派系限制：只能对不敌对的目标使用
            if (p.Faction != null && p.Faction.HostileTo(Faction.OfPlayer) && !p.IsPrisonerOfColony)
            {
                return "QING_TraitItem_NonHostileOnly".Translate();
            }
            return true;
        }
    }

    /// <summary>
    /// 特性突变剂效果：从预选的三个特性中随机获得一个
    /// </summary>
    public class CompTargetEffect_TraitMutation : CompTargetEffect
    {
        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn) return;

            // 外交惩罚
            if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
            {
                if (!targetPawn.IsPrisonerOfColony)
                {
                    targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -60, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                }
            }

            var comp = this.parent.TryGetComp<CompMutationTraits>();
            if (comp == null || comp.Traits.Count == 0)
            {
                Messages.Message("QING_Message_MutateFail_NoSequences".Translate(), targetPawn, MessageTypeDefOf.RejectInput);
                return;
            }

            // 从预选的三个中，筛选出目标不冲突且没有的
            var validTraits = comp.Traits.Where(t =>
                !TraitAvailability.IsInternal(t.def) &&
                !targetPawn.story.traits.HasTrait(t.def) &&
                !targetPawn.story.traits.allTraits.Any(existing => existing.def.ConflictsWith(t.def))
            ).ToList();

            if (validTraits.Count > 0)
            {
                // 使用联机兼容的确定性随机选择，确保联机同步
                Trait selectedTraitTemplate = MPSafeRandom.SelectFromList(validTraits, targetPawn, "Mutator_Trait");
                Trait newTrait = new(selectedTraitTemplate.def, selectedTraitTemplate.Degree);

                targetPawn.story.traits.GainTrait(newTrait);

                // 提升技能等级
                var traitData = newTrait.CurrentData;
                if (traitData != null && traitData.skillGains != null && traitData.skillGains.Count > 0)
                {
                    foreach (var skillGain in traitData.skillGains)
                    {
                        if (targetPawn.skills != null)
                        {
                            SkillRecord skill = targetPawn.skills.GetSkill(skillGain.skill);
                            if (skill != null)
                            {
                                skill.Level += skillGain.amount;
                            }
                        }
                    }
                }

                // 应用强制热情 - 只提升一级热情，而不是直接设置为Major
                if (newTrait.def.forcedPassions != null && newTrait.def.forcedPassions.Count > 0)
                {
                    foreach (var skillDef in newTrait.def.forcedPassions)
                    {
                        if (targetPawn.skills != null)
                        {
                            SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                            if (skill != null && skill.passion < Passion.Major)
                            {
                                // 只提升一级热情，因为特性本身的forcedPassions已经自动应用了一级
                                skill.passion++;
                            }
                        }
                    }
                }

                // 视觉效果
                MoteMaker.MakeAttachedOverlay(targetPawn, DefDatabase<ThingDef>.GetNamed("Mote_ResurrectFlash"), Vector3.zero);

                Messages.Message("QING_Message_MutateSuccess".Translate(targetPawn.LabelShort, newTrait.LabelCap),
                    targetPawn, MessageTypeDefOf.PositiveEvent);

                // 消耗道具
                this.parent.Destroy();
            }
            else
            {
                Messages.Message("QING_Message_MutateFail_Stable".Translate(targetPawn.LabelShort),
                    targetPawn, MessageTypeDefOf.RejectInput);
            }
        }
    }

    /// <summary>
    /// 存储突变剂绑定的三个特性
    /// </summary>
    public class CompMutationTraits : ThingComp
    {
        private List<Trait> traits = [];
        public List<Trait> Traits
        {
            get
            {
                if (traits == null || traits.Count == 0)
                {
                    GenerateRandomTraits();
                }
                return traits;
            }
        }

        private void GenerateRandomTraits()
        {
            traits ??= [];
            if (traits.Count > 0) return;

            // ===== 优先走特性池 =====
            // Def 上填了 traitPool 时，候选完全由池决定（池负责 commonality 与标签/稀有度筛选），
            // 这里只补上「三个候选必须来自三个不同 TraitDef」这一条突变剂专属约束。
            string poolKey = (props as CompProperties_MutationTraits)?.traitPool;
            if (!poolKey.NullOrEmpty())
            {
                traits.AddRange(TraitPool.TraitPoolQuery.DrawTraits(poolKey, 3, "Mutator_Draw3", 0f, true));

                if (traits.Count == 0)
                {
                    LogUtil.Warning($"特性突变剂候选为空：池 {poolKey} 中没有可用特性（可能被池筛选器排除，或池在设置里被关闭）");
                }
                return;
            }

            // ===== 未配置池：沿用原有的全库抽取逻辑 =====
            // 筛选所有合法特性
            var allAvailable = DefDatabase<TraitDef>.AllDefsListForReading
                .SelectMany(def => def.degreeDatas.Select(d => new { def, data = d }))
                .Where(x =>
                {
                    // 获取当前设置的出现几率
                    float comm = Qing_Mod.Settings.GetCommonality(x.def, x.data);
                    return comm > 0f;
                })
                .ToList();

            if (allAvailable.Count == 0) return;

            // 抽取三个（不重复的 TraitDef）
            for (int i = 0; i < 3; i++)
            {
                if (allAvailable.Count == 0) break;

                // 使用联机兼容的确定性权重随机选择，确保联机同步
                var selected = MPSafeRandom.SelectFromListByWeight(allAvailable,
                    x => Qing_Mod.Settings.GetCommonality(x.def, x.data), null, "Mutator_Draw3");
                traits.Add(new Trait(selected.def, selected.data.degree));

                // 为了多样性，移除已选的 TraitDef 及其所有等级，防止抽到同一个特性的不同等级
                allAvailable.RemoveAll(x => x.def == selected.def);
            }
        }

        public override string TransformLabel(string label)
        {
            if (Traits.Count > 0)
            {
                // 连接所有特性名称，并剥离标签，防止地图乱码
                // 空引用保护：过滤null的Trait和LabelCap，再进行连接
                string traitLabels = string.Join(", ", Traits.Where(t => t != null && t.LabelCap != null).Select(t => t.LabelCap.StripTags()));
                return $"{label} ({traitLabels})";
            }
            return label;
        }

        public override string CompInspectStringExtra()
        {
            if (Traits.Count > 0)
            {
                // 在左下角检视栏显示完整列表
                StringBuilder sb = new();
                sb.Append("QING_Inspector_MutateSequences".Translate());
                for (int i = 0; i < Traits.Count; i++)
                {
                    // 空引用保护：检查Trait对象和LabelCap是否为null
                    if (Traits[i] != null && Traits[i].LabelCap != null)
                    {
                        // 此处也剥离标签，保持检视栏整洁
                        sb.Append(Traits[i].LabelCap.StripTags());
                    }
                    if (i < Traits.Count - 1) sb.Append(", ");
                }
                return sb.ToString();
            }
            return base.CompInspectStringExtra();
        }

        public override string GetDescriptionPart()
        {
            if (Traits.Count == 0) return null;

            StringBuilder sb = new();
            // 1.7 陷阱：Translate() 是 TaggedString，参与 string 拼接会被 op_Implicit 剥标签（<b> 丢失）
            sb.Append("\n<b>" + "QING_Inspector_MutatePotentialTitle".Translate().ToString() + "</b>");

            foreach (var t in Traits)
            {
                // 空引用保护：跳过无效的Trait对象
                if (t == null || t.def == null) continue;

                // 关键修复：剥离标签并支持自定义颜色，防止嵌套冲突
                string cleanName = t.LabelCap?.StripTags() ?? t.def.label ?? "Unknown";
                string key = $"{t.def.defName}_{t.Degree}";

                Color displayColor = new(0.53f, 1f, 0.53f); // 默认淡绿色
                if (Qing_Mod.Settings.CustomTraitColors.TryGetValue(key, out Color customColor))
                {
                    displayColor = customColor;
                }

                sb.Append("\n\n- " + cleanName.Colorize(displayColor));

                // 特性池标签：让玩家一眼看出这个候选属于哪一类池
                string poolTagLine = QING_Traits.TraitPool.TraitPoolUtility.GetTagLine(t.def);
                if (!poolTagLine.NullOrEmpty())
                {
                    sb.Append("\n   <color=#9A9A9A>" + poolTagLine + "</color>");
                }

                // 1. 基础描述
                TraitDegreeData degreeData = t.def.DataAtDegree(t.Degree);
                if (degreeData != null)
                {
                    string desc = degreeData.description + TraitMechanismExtension.Preview(t.def, degreeData);
                    if (!string.IsNullOrEmpty(desc))
                    {
                        sb.Append("\n   <i>" + LogUtil.FormatDescription(desc) + "</i>");
                    }

                    // 2. 数值加成信息 (仿照 TipString)
                    TraitDegreeData data = t.CurrentData;

                    // 空引用保护：检查CurrentData是否为null
                    if (data != null)
                    {
                        // 技能加成
                        if (data.skillGains != null && data.skillGains.Count > 0)
                        {
                            foreach (var sg in data.skillGains)
                            {
                                if (sg != null && sg.skill != null)
                                {
                                    sb.Append("\n   · " + sg.skill.LabelCap + ": " + sg.amount.ToStringWithSign());
                                }
                            }
                        }

                        // 属性偏移
                        if (data.statOffsets != null)
                        {
                            foreach (var offset in data.statOffsets)
                            {
                                if (offset != null && offset.stat != null)
                                {
                                    sb.Append("\n   · " + offset.stat.LabelCap + ": " + offset.ValueToStringAsOffset);
                                }
                            }
                        }

                        // 属性系数
                        if (data.statFactors != null)
                        {
                            foreach (var factor in data.statFactors)
                            {
                                if (factor != null && factor.stat != null)
                                {
                                    sb.Append("\n   · " + factor.stat.LabelCap + ": " + factor.ToStringAsFactor);
                                }
                            }
                        }

                        // 饥饿速率等特殊属性
                        if (!Mathf.Approximately(data.hungerRateFactor, 1f))
                        {
                            sb.Append("\n   · " + "HungerRate".Translate().CapitalizeFirst() + ": " + data.hungerRateFactor.ToStringByStyle(ToStringStyle.PercentOne, ToStringNumberSense.Factor));
                        }
                    }
                }
            }

            return sb.ToString();
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (traits == null || traits.Count == 0)
            {
                GenerateRandomTraits();
            }
        }

        public override void PostPostMake()
        {
            base.PostPostMake();
            GenerateRandomTraits();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref traits, "traits", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && traits == null)
            {
                traits = [];
            }
        }
    }

    public class CompProperties_MutationTraits : CompProperties
    {
        /// <summary>
        /// 候选特性来源的池 key（对应 QING_PoolDef 的 defName，或标签池 key「QING_Pool_Tag:标签名」）。
        ///
        /// 【留空 = 保持旧行为】
        /// 不填时仍走「全库 × 每档 degree，commonality &gt; 0」的老逻辑，
        /// 这样旧存档、旧 Def、以及不想用池的场合都不受影响。
        /// 填了则完全交给特性池系统，抽取时只看池内条目。
        /// </summary>
        public string traitPool;

        public CompProperties_MutationTraits()
        {
            this.compClass = typeof(CompMutationTraits);
        }
    }

    public class CompProperties_TargetEffect_TraitMutation : CompProperties
    {
        public CompProperties_TargetEffect_TraitMutation()
        {
            this.compClass = typeof(CompTargetEffect_TraitMutation);
        }
    }

    /// <summary>
    /// 特性突变剂堆叠阻止补丁
    /// 通过 Harmony 修补 Thing.CanStackWith 方法，确保不同特性的突变剂不会堆叠在一起
    /// </summary>
    [StaticConstructorOnStartup]
    public static class TraitMutationAgent_StackingPatch
    {
        static TraitMutationAgent_StackingPatch()
        {
            try
            {
                // 走总线申请分线通道。原因判定（见 PatchFallbackReason 的判定顺序）：
                // 本补丁属于物品侧（内容定义模块），由该模块自行 [StaticConstructorOnStartup]
                // 手工装配，不经 [HarmonyPatch] 装配器，
                // 生命周期与主干那批补丁类不同步，需要能单独摘除。
                var harmony = QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                    "QING_Traits.MutationAgentStacking",
                    QING_Traits.PatchSystem.PatchFallbackReason.IndependentLifecycle,
                    "Item_TraitMutation_特性突变剂.cs");
                
                // 修补 Thing.CanStackWith 方法
                var originalMethod = typeof(Thing).GetMethod("CanStackWith", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (originalMethod != null)
                {
                    var prefixMethod = typeof(TraitMutationAgent_StackingPatch).GetMethod("CanStackWith_Prefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    harmony.Patch(originalMethod, prefix: new HarmonyMethod(prefixMethod));
                }
                else
                {
                    LogUtil.Warning("Could not find Thing.CanStackWith method to patch.");
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Error($"Failed to apply TraitMutationAgent stacking patch: {ex}");
            }
        }

        /// <summary>
        /// 目标物品的 defName 常量，避免在热路径（CanStackWith 会被 UI 与作业系统高频调用）中重复写字符串字面量。
        /// </summary>
        private const string MutationAgentDefName = "QING_TraitMutationAgent";

        /// <summary>
        /// 前缀补丁：在 CanStackWith 执行前检查是否为特性突变剂。
        /// 
        /// 设计原则（重要）：
        /// - 本补丁只负责「相同特性组合的突变剂才允许堆叠」这一条额外规则；
        /// - 凡是无法确定的输入（null、缺组件、特性数据缺失），一律【交还原版】处理，
        ///   绝不越权写出 __result，避免把原版行为覆盖成错误结果。
        /// 
        /// 防御性说明：
        /// 1. Thing.CanStackWith 是 virtual 方法，除原版 JobDriver_DoBill 外，
        ///    其他 Mod（如 CommonSense）与 UI 路径都可能调用，甚至传入 null（原版该方法
        ///    第一行就摸 other.Destroyed，本身不判空）。旧实现缺少 null 检查，
        ///    一旦被外部以 null 调用就会抛出 NullReferenceException，污染整条调用链，
        ///    因此这里必须先判空，再判断是否为我们的物品。
        /// 2. comp.Traits 在极端情况下（损坏存档、Scribe_Collections 反序列化失败）可能为 null，
        ///    旧实现在 traits1.Count 处会直接抛空引用。
        /// 3. 列表元素理论上不为 null，但仍逐项判空，避免取 t1.def 时炸掉。
        /// </summary>
        public static bool CanStackWith_Prefix(Thing __instance, Thing other, ref bool __result)
        {
            // ── 第 0 层：实例判空 ──
            // __instance 为 null 说明调用方本身就异常，交还原版（原版会自行抛错或返回 false）；
            // other 为 null 则原版第一行 other.Destroyed 就会 NRE，但那是原版行为，
            // 不是我们该替它接管的地方 —— 我们的职责是「不要成为新的崩溃源」。
            if (__instance == null || other == null)
            {
                return true;
            }

            // ── 第 1 层：只处理自己的物品 ──
            // 注意顺序：先拿 def 引用再取 defName，任一步为 null 都直接退出，
            // 保证「不是突变剂」这条不变量在任何异常数据下都成立。
            ThingDef selfDef = __instance.def;
            ThingDef otherDef = other.def;
            if (selfDef == null || otherDef == null)
            {
                return true;
            }

            // 任一不是突变剂 → 与原版逻辑无冲突，直接交还原版
            // （原版 def != other.def 时本就会返回 false，无需我们插手）
            if (selfDef.defName != MutationAgentDefName || otherDef.defName != MutationAgentDefName)
            {
                return true;
            }

            // ── 第 2 层：取特性组件 ──
            var comp1 = __instance.TryGetComp<CompMutationTraits>();
            var comp2 = other.TryGetComp<CompMutationTraits>();

            // 组件缺失（Def 配置错误 / 物品被特殊方式创建）→ 交还原版，避免覆盖成错误结果
            if (comp1 == null || comp2 == null)
            {
                return true;
            }

            // ── 第 3 层：取特性列表 ──
            var traits1 = comp1.Traits;
            var traits2 = comp2.Traits;

            // 特性数据缺失 → 无法比较，交还原版（原版按 def/Stuff 比较，行为可预期）
            if (traits1 == null || traits2 == null)
            {
                return true;
            }

            // ── 第 4 层：数量不同 → 必然不能堆叠 ──
            // 这里可以安全接管：数量不同是确定性结论，与原版返回 false 一致。
            if (traits1.Count != traits2.Count)
            {
                __result = false;
                return false; // 跳过原方法
            }

            // ── 第 5 层：逐项比较 ──
            for (int i = 0; i < traits1.Count; i++)
            {
                var t1 = traits1[i];
                var t2 = traits2[i];

                // 元素为 null（损坏存档）→ 无法判定，交还原版，宁可堆叠也不误判
                if (t1 == null || t2 == null)
                {
                    return true;
                }

                // 特性定义或等级不同 → 不能堆叠
                if (t1.def != t2.def || t1.Degree != t2.Degree)
                {
                    __result = false;
                    return false; // 跳过原方法
                }
            }

            // 特性组合完全相同 → 交还原版执行正常的堆叠判定（def / Stuff / 遗物等检查）
            return true;
        }
    }
}
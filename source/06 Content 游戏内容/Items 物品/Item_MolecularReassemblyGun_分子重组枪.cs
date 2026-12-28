using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits
{
    /// <summary>
    /// 分子重组枪 · 主组件
    ///
    /// 双模式：
    ///   1) 空载模式（抽取）：解析目标角色的全部特性模板（TraitDef + 等级，附带的技能加成/强制热情数据一并封存），
    ///      随后由效果组件将目标角色永久移除（非死亡、无尸体）。对玩家殖民者使用时需弹窗二次确认。
    ///   2) 已装载模式（注入）：只结算成功项。未注入的模板继续封存，最后一项用完后销毁。
    ///
    /// 说明：基类 CompUsable 负责“使用”交互与 Gizmo，实际抽取/注入逻辑在 CompTargetEffect_MolecularReassemblyGun 中执行。
    /// </summary>
    public class CompMolecularReassemblyGun : CompUsable
    {
        /// <summary>每项独立封存，保留原名以便缺少第三方 Def 时能在再次启用后重试。</summary>
        private sealed class Template : IExposable
        {
            internal string name;
            internal int degree;
            internal TraitSkillChanges rewards;
            internal TraitDef Def => string.IsNullOrEmpty(name) ? null : DefDatabase<TraitDef>.GetNamedSilentFail(name);

            public Template() { }

            public void ExposeData()
            {
                Scribe_Values.Look(ref name, "defName");
                Scribe_Values.Look(ref degree, "degree");
                Scribe_Deep.Look(ref rewards, "rewards");
            }
        }

        private List<Template> templates = [];
        public bool IsLoaded => StoredCount > 0;
        public int StoredCount => templates?.Count ?? 0;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Collections.Look(ref templates, "molecularTemplates", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.LoadingVars && templates == null)
            {
                // 旧版 Def 列表以 defName 保存。按字符串读取，缺失定义也不丢失名字和等级位置。
                // 旧版整批加成无法拆分，首次使用按每项定义重建，绝不再次发放旧合计。
                List<string> names = null;
                List<int> degrees = null;
                Scribe_Collections.Look(ref names, "storedTraitDefs", LookMode.Value);
                Scribe_Collections.Look(ref degrees, "storedTraitDegrees", LookMode.Value);
                templates = [];
                for (int i = 0; i < (names?.Count ?? 0); i++)
                    templates.Add(new Template { name = names[i], degree = i < (degrees?.Count ?? 0) ? degrees[i] : 0 });
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                templates ??= [];
                templates.RemoveAll(t => t == null);
                foreach (var item in templates)
                {
                    var def = item.Def;
                    if (TraitTransfer.Degree(def, item.degree) is { } data)
                        item.rewards ??= TraitSkillChanges.From(def, data);
                    else
                        LogUtil.Warning($"[分子重组枪] 暂时无法解析模板 {item.name} ({item.degree})，已保留。");
                }
            }
        }

        // ===================== 使用入口 =====================

        public override void TryStartUseJob(Pawn pawn, LocalTargetInfo extraTarget, bool forced = false)
        {
            Pawn targetPawn = extraTarget.Pawn;
            if (pawn == null || targetPawn == null || targetPawn.story == null) return;

            // 目标合法性校验
            AcceptanceReport report = CanBeUsedBy(targetPawn);
            if (!report.Accepted)
            {
                Messages.Message(report.Reason, MessageTypeDefOf.RejectInput);
                return;
            }

            if (!IsLoaded)
            {
                // ===== 抽取模式 =====
                // 目标为玩家殖民者时属于不可逆操作，弹出二次确认
                if (targetPawn.Faction == Faction.OfPlayer)
                {
                    Pawn capturedTarget = targetPawn;
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "QING_MolecularGun_ConfirmExtract".Translate(capturedTarget.LabelShort),
                        () => StartJob(pawn, capturedTarget, "QING_TraitExtract")));
                    return;
                }

                StartJob(pawn, targetPawn, "QING_TraitExtract");
            }
            else
            {
                // ===== 注入模式 =====
                Messages.Message("QING_MolecularGun_PrepareInject".Translate(targetPawn.LabelShort), MessageTypeDefOf.NeutralEvent);
                StartJob(pawn, targetPawn, "QING_TraitInject");
            }
        }

        /// <summary>创建并指派交互作业（复用现有 JobDriver_TraitInteract 的普通接触路径）</summary>
        private void StartJob(Pawn user, Pawn target, string jobDefName)
        {
            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(jobDefName);
            if (jobDef == null)
            {
                LogUtil.Warning($"[分子重组枪] 未找到作业定义：{jobDefName}");
                return;
            }

            Job job = JobMaker.MakeJob(jobDef, this.parent, target);
            job.count = 1;
            user.jobs.TryTakeOrderedJob(job);
        }

        /// <summary>目标校验：仅限人类；抽取模式下目标必须拥有非基因特性</summary>
        public virtual AcceptanceReport CanBeUsedBy(Pawn p)
        {
            if (p == null || !p.RaceProps.Humanlike) return "QING_TraitItem_HumanOnly".Translate();

            if (!IsLoaded)
            {
                // 抽取模式：目标没有可抽取特性则拒绝
                bool hasValidTrait = p.story?.traits?.allTraits != null
                    && p.story.traits.allTraits.Any(t => CanExtract(p, t));
                if (!hasValidTrait) return "QING_MolecularGun_NoTraits".Translate();
            }

            else if (!templates.Any(t => TraitTransfer.CanGain(p, t.Def, t.degree)))
            {
                return "QING_MolecularGun_NoInjection".Translate();
            }
            return true;
        }

        // ===================== 封存 / 注入 =====================

        public void StoreTraits(List<Trait> traits)
        {
            var pending = new List<Template>();
            if (traits != null)
                foreach (var trait in traits)
                {
                    if (trait?.def == null || TraitTransfer.Degree(trait.def, trait.Degree) is not { } data) continue;
                    pending.Add(new Template
                    {
                        name = trait.def.defName,
                        degree = trait.Degree,
                        rewards = TraitSkillChanges.From(trait.def, data)
                    });
                }
            templates = pending;
        }

        /// <summary>按抽取顺序逐条重查冲突。写入成功后消费这一条，其余留给下个目标。</summary>
        public int InjectAll(Pawn targetPawn)
        {
            if (targetPawn?.story?.traits == null || !IsLoaded) return 0;
            int injected = 0;
            for (int i = 0; i < templates.Count;)
            {
                var item = templates[i];
                var def = item.Def;
                if (TraitTransfer.TryGain(targetPawn, def, item.degree) == null)
                {
                    i++;
                    continue;
                }

                templates.RemoveAt(i);
                injected++;
                var rewards = item.rewards ?? TraitSkillChanges.From(def, TraitTransfer.Degree(def, item.degree));
                rewards.Apply(targetPawn);
            }
            return injected;
        }

        public void ClearStoredData() => templates.Clear();

        internal static bool CanExtract(Pawn pawn, Trait trait) =>
            trait?.def != null && !TraitAvailability.IsInternal(trait.def) &&
            trait.sourceGene == null && !IsGeneTrait(pawn, trait);

        // ===================== 基因特性判定 =====================

        /// <summary>判定某特性是否由基因强制赋予（基因特性不可抽取），与特性提取剂保持同一规则</summary>
        private static bool IsGeneTrait(Pawn pawn, Trait trait)
        {
            if (pawn?.genes == null || trait?.def == null) return false;

            foreach (Gene gene in pawn.genes.GenesListForReading)
            {
                if (gene.Active && gene.def.forcedTraits != null)
                {
                    foreach (var gt in gene.def.forcedTraits)
                    {
                        if (gt.def == trait.def && gt.degree == trait.Degree) return true;
                    }
                }
            }
            return false;
        }

        // ===================== 显示 =====================

        public override bool AllowStackWith(Thing other) => false;

        /// <summary>Gizmo/物品名后缀：显示当前装载状态</summary>
        public override string TransformLabel(string label)
        {
            string status = IsLoaded
                ? "QING_MolecularGun_Status_Loaded".Translate(StoredCount)
                : "QING_MolecularGun_Status_Empty".Translate();
            return $"{label} ({status})";
        }

        /// <summary>详情面板附加信息：列出已封存的特性模板</summary>
        public override string GetDescriptionPart()
        {
            if (!IsLoaded) return null;

            StringBuilder sb = new StringBuilder();
            sb.Append("\n<b>").Append("QING_MolecularGun_InspectorTitle".Translate()).Append("</b>");

            foreach (var item in templates)
            {
                var data = TraitTransfer.Degree(item.Def, item.degree);
                sb.Append("\n- ").Append(data != null ? data.LabelCap.ToString()
                    : "QING_MolecularGun_Unresolved".Translate(item.name ?? "?", item.degree).ToString());
            }
            return sb.ToString();
        }
    }

    /// <summary>分子重组枪 · 效果组件属性类（挂接在物品上，由 JobDriver_TraitInteract 触发）</summary>
    public class CompProperties_TargetEffect_MolecularReassemblyGun : CompProperties
    {
        /// <summary>使用时的特效</summary>
        public ThingDef moteDef;

        public CompProperties_TargetEffect_MolecularReassemblyGun()
        {
            this.compClass = typeof(CompTargetEffect_MolecularReassemblyGun);
        }
    }

    /// <summary>
    /// 分子重组枪 · 效果组件
    /// 空载：抽取目标全部特性写入枪内 → 永久移除目标（非死亡、无尸体）
    /// 已装载：保留冲突项，最后一条模板成功注入后销毁道具
    /// </summary>
    public class CompTargetEffect_MolecularReassemblyGun : CompTargetEffect
    {
        private CompMolecularReassemblyGun Gun => this.parent.GetComp<CompMolecularReassemblyGun>();

        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn || targetPawn.story?.traits?.allTraits == null ||
                targetPawn.Destroyed || !targetPawn.Spawned || user == null) return;

            CompMolecularReassemblyGun gun = Gun;
            if (gun == null || parent.Destroyed) return;
            // 作业排队期间道具状态可能变化，绝不能把原本的注入作业变成抽取。
            string job = user.CurJob?.def?.defName;
            if ((job == "QING_TraitInject" && !gun.IsLoaded) || (job == "QING_TraitExtract" && gun.IsLoaded)) return;

            // 使用特效：必须在移除角色之前播放（移除后锚点会脱离地图，导致 "spawn in a null map" 报错）
            if (this.props is CompProperties_TargetEffect_MolecularReassemblyGun props && props.moteDef != null
                && user != null && user.Spawned && user.Map != null)
            {
                MoteMaker.MakeAttachedOverlay(user, props.moteDef, Vector3.zero);
            }

            if (!gun.IsLoaded)
            {
                var valid = targetPawn.story.traits.allTraits
                    .Where(t => CompMolecularReassemblyGun.CanExtract(targetPawn, t)).ToList();
                if (valid.Count == 0)
                {
                    Messages.Message("QING_MolecularGun_NoTraits".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                string targetName = targetPawn.LabelShort;
                var faction = targetPawn.Faction;
                bool penalize = faction != null && faction != Faction.OfPlayer &&
                    !faction.HostileTo(Faction.OfPlayer) && !targetPawn.IsPrisonerOfColony;
                gun.StoreTraits(valid);
                if (gun.StoredCount != valid.Count || !RemovePawnPermanently(targetPawn))
                {
                    gun.ClearStoredData();
                    Messages.Message("QING_MolecularGun_ExtractFailed".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }
                if (penalize)
                    faction.TryAffectGoodwillWith(Faction.OfPlayer, -60, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                Messages.Message("QING_MolecularGun_ExtractSuccess".Translate(user.LabelShort, targetName, valid.Count), MessageTypeDefOf.PositiveEvent);
                return;
            }

            int count = gun.InjectAll(targetPawn);
            if (count == 0)
            {
                Messages.Message("QING_MolecularGun_NoInjection".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            if (gun.IsLoaded)
            {
                Messages.Message("QING_MolecularGun_Partial".Translate(targetPawn.LabelShort, count, gun.StoredCount),
                    MessageTypeDefOf.NeutralEvent);
                return;
            }
            Messages.Message("QING_MolecularGun_InjectSuccess".Translate(user.LabelShort, targetPawn.LabelShort, count),
                MessageTypeDefOf.PositiveEvent);
            parent.Destroy(DestroyMode.Vanish);
        }

        /// <summary>先保留完整模板。若移除中断且供体仍可用，将其放回原地图并撤销封存。</summary>
        private static bool RemovePawnPermanently(Pawn pawn)
        {
            var map = pawn.Map;
            var cell = pawn.Position;
            if (map == null || pawn.Destroyed || Find.WorldPawns.Contains(pawn)) return false;
            try
            {
                var effect = DefDatabase<EffecterDef>.GetNamedSilentFail("Skip_Exit");
                effect?.Spawn(pawn.Position, map, 1f).Cleanup();
                pawn.DeSpawn(DestroyMode.Vanish);
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
            }
            catch (Exception e)
            {
                LogUtil.Warning($"[分子重组枪] 移除供体时出现异常：{e}");
            }
            if (pawn.Destroyed || pawn.Discarded) return true;
            if (!pawn.Spawned && !Find.WorldPawns.Contains(pawn))
                GenSpawn.Spawn(pawn, cell, map);
            return false;
        }
    }
}

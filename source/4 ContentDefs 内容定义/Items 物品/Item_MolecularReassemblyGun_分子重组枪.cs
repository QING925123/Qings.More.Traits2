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
    ///   2) 已装载模式（注入）：将枪内封存的全部特性注入新目标（与其它注入器一致地处理技能加成与强制热情），注入后道具销毁。
    ///
    /// 说明：基类 CompUsable 负责“使用”交互与 Gizmo，实际抽取/注入逻辑在 CompTargetEffect_MolecularReassemblyGun 中执行。
    /// </summary>
    public class CompMolecularReassemblyGun : CompUsable
    {
        // ===================== 封存数据（需要存档序列化） =====================

        /// <summary>封存的特性定义列表（与 storedTraitDegrees 一一对应）</summary>
        private List<TraitDef> storedTraitDefs = new List<TraitDef>();

        /// <summary>封存的特性等级列表（与 storedTraitDefs 一一对应）</summary>
        private List<int> storedTraitDegrees = new List<int>();

        /// <summary>封存时累计的技能加成（同一技能被多条特性加成时求和）</summary>
        private Dictionary<SkillDef, int> storedSkillGains = new Dictionary<SkillDef, int>();

        /// <summary>封存时累计的强制热情技能列表（可能含重复，注入时逐条提升一级）</summary>
        private List<SkillDef> storedForcedPassions = new List<SkillDef>();

        // Scribe_Collections 序列化字典所需的临时容器（仅用于读档/存档，不参与业务逻辑）
        private List<SkillDef> tmpSkillKeys = new List<SkillDef>();
        private List<int> tmpSkillValues = new List<int>();

        /// <summary>是否已封存特性（true=注入模式，false=抽取模式）</summary>
        public bool IsLoaded => storedTraitDefs != null && storedTraitDefs.Count > 0;

        /// <summary>已封存的特性数量</summary>
        public int StoredCount => storedTraitDefs?.Count ?? 0;

        // ===================== 存档 =====================

        public override void PostExposeData()
        {
            base.PostExposeData();

            // 特性定义 / 等级 / 技能加成 / 强制热情 全部序列化，保证读档不丢数据
            Scribe_Collections.Look(ref storedTraitDefs, "storedTraitDefs", LookMode.Def);
            Scribe_Collections.Look(ref storedTraitDegrees, "storedTraitDegrees", LookMode.Value);
            Scribe_Collections.Look(ref storedSkillGains, "storedSkillGains", LookMode.Def, LookMode.Value, ref tmpSkillKeys, ref tmpSkillValues);
            Scribe_Collections.Look(ref storedForcedPassions, "storedForcedPassions", LookMode.Def);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // 防御性空值兜底
                storedTraitDefs ??= new List<TraitDef>();
                storedTraitDegrees ??= new List<int>();
                storedSkillGains ??= new Dictionary<SkillDef, int>();
                storedForcedPassions ??= new List<SkillDef>();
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
                    && p.story.traits.allTraits.Any(t => !IsGeneTrait(p, t));
                if (!hasValidTrait) return "QING_MolecularGun_NoTraits".Translate();
            }

            return true;
        }

        // ===================== 封存 / 注入 =====================

        /// <summary>抽取阶段：把目标的有效特性及其技能加成/强制热情数据写入枪内</summary>
        public void StoreTraits(List<Trait> traits)
        {
            ClearStoredData();

            if (traits == null) return;

            foreach (Trait trait in traits)
            {
                if (trait?.def == null) continue;

                storedTraitDefs.Add(trait.def);
                storedTraitDegrees.Add(trait.Degree);

                // 累计技能加成（同技能求和）
                var data = trait.CurrentData;
                if (data?.skillGains != null)
                {
                    foreach (var gain in data.skillGains)
                    {
                        if (gain.skill == null) continue;
                        storedSkillGains.TryGetValue(gain.skill, out int current);
                        storedSkillGains[gain.skill] = current + gain.amount;
                    }
                }

                // 累计强制热情
                if (trait.def.forcedPassions != null)
                {
                    storedForcedPassions.AddRange(trait.def.forcedPassions);
                }
            }
        }

        /// <summary>注入阶段：把枪内全部特性注入目标，并恢复技能加成与强制热情，返回成功注入的特性数量</summary>
        public int InjectAll(Pawn targetPawn)
        {
            if (targetPawn?.story?.traits == null) return 0;

            int injected = 0;

            for (int i = 0; i < storedTraitDefs.Count; i++)
            {
                TraitDef def = storedTraitDefs[i];
                if (def == null) continue;

                int degree = (storedTraitDegrees != null && i < storedTraitDegrees.Count) ? storedTraitDegrees[i] : 0;

                // 冲突直接跳过：已拥有同名特性，或与目标现有特性互斥
                if (targetPawn.story.traits.HasTrait(def)) continue;
                if (def.conflictingTraits != null && def.conflictingTraits.Any(c => c != null && targetPawn.story.traits.HasTrait(c))) continue;

                // 与其它注入器保持一致：GainTrait 不会自动应用技能加成，需在下方手工恢复
                targetPawn.story.traits.GainTrait(new Trait(def, degree, false));
                injected++;
            }

            // 恢复技能加成
            if (storedSkillGains != null && storedSkillGains.Count > 0 && targetPawn.skills != null)
            {
                foreach (KeyValuePair<SkillDef, int> kvp in storedSkillGains)
                {
                    if (kvp.Key == null) continue;
                    SkillRecord skill = targetPawn.skills.GetSkill(kvp.Key);
                    if (skill != null)
                    {
                        skill.Level += kvp.Value;
                        if (skill.Level < 0) skill.Level = 0;
                    }
                }
            }

            // 恢复强制热情（与其它注入器一致：只提升一级，因特性本身已自动应用一级）
            if (storedForcedPassions != null && storedForcedPassions.Count > 0 && targetPawn.skills != null)
            {
                foreach (SkillDef skillDef in storedForcedPassions)
                {
                    if (skillDef == null) continue;
                    SkillRecord skill = targetPawn.skills.GetSkill(skillDef);
                    if (skill != null && skill.passion < Passion.Major)
                    {
                        skill.passion++;
                    }
                }
            }

            return injected;
        }

        /// <summary>清空封存数据</summary>
        public void ClearStoredData()
        {
            storedTraitDefs = new List<TraitDef>();
            storedTraitDegrees = new List<int>();
            storedSkillGains = new Dictionary<SkillDef, int>();
            storedForcedPassions = new List<SkillDef>();
        }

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

            for (int i = 0; i < storedTraitDefs.Count; i++)
            {
                TraitDef def = storedTraitDefs[i];
                if (def == null) continue;

                int degree = (storedTraitDegrees != null && i < storedTraitDegrees.Count) ? storedTraitDegrees[i] : 0;
                string traitLabel = def.DataAtDegree(degree)?.LabelCap ?? def.LabelCap;
                sb.Append("\n- ").Append(traitLabel);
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
    /// 已装载：把枪内全部特性注入目标 → 清空并销毁道具
    /// </summary>
    public class CompTargetEffect_MolecularReassemblyGun : CompTargetEffect
    {
        private CompMolecularReassemblyGun Gun => this.parent.GetComp<CompMolecularReassemblyGun>();

        public override void DoEffectOn(Pawn user, Thing target)
        {
            if (target is not Pawn targetPawn || targetPawn.story == null) return;

            CompMolecularReassemblyGun gun = Gun;
            if (gun == null) return;

            // 使用特效：必须在移除角色之前播放（移除后锚点会脱离地图，导致 "spawn in a null map" 报错）
            if (this.props is CompProperties_TargetEffect_MolecularReassemblyGun props && props.moteDef != null
                && user != null && user.Spawned && user.Map != null)
            {
                MoteMaker.MakeAttachedOverlay(user, props.moteDef, Vector3.zero);
            }

            if (!gun.IsLoaded)
            {
                // ===================== 抽取模式 =====================
                // 外交惩罚：对非玩家、非敌对、非囚犯的友方目标使用视为敌对行为（-60）
                if (targetPawn.Faction != null && targetPawn.Faction != Faction.OfPlayer && !targetPawn.Faction.HostileTo(Faction.OfPlayer))
                {
                    if (!targetPawn.IsPrisonerOfColony)
                    {
                        targetPawn.Faction.TryAffectGoodwillWith(Faction.OfPlayer, -60, true, true, HistoryEventDefOf.UsedHarmfulItem, targetPawn);
                    }
                }

                // 收集有效特性（排除基因特性）
                List<Trait> validTraits = targetPawn.story.traits.allTraits
                    .Where(t => !IsGeneTrait(targetPawn, t))
                    .ToList();

                if (validTraits.Count == 0)
                {
                    Messages.Message("QING_MolecularGun_NoTraits".Translate(), MessageTypeDefOf.RejectInput);
                    return;
                }

                // 先取名称（移除后对象引用虽在，但为避免边缘问题提前缓存）
                string targetName = targetPawn.LabelShort;
                int traitCount = validTraits.Count;

                // 封存特性数据后永久移除目标角色
                gun.StoreTraits(validTraits);
                RemovePawnPermanently(targetPawn);

                Messages.Message("QING_MolecularGun_ExtractSuccess".Translate(user.LabelShort, targetName, traitCount), MessageTypeDefOf.PositiveEvent);
            }
            else
            {
                // ===================== 注入模式 =====================
                int injectedCount = gun.InjectAll(targetPawn);

                Messages.Message("QING_MolecularGun_InjectSuccess".Translate(user.LabelShort, targetPawn.LabelShort, injectedCount), MessageTypeDefOf.PositiveEvent);

                // 清空封存数据并销毁道具（消耗品）
                gun.ClearStoredData();
                this.parent.Destroy(DestroyMode.Vanish);
            }
        }

        /// <summary>永久移除一名角色（非死亡、无尸体）：脱离地图并移出世界角色列表</summary>
        private static void RemovePawnPermanently(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed) return;

            try
            {
                // 在原角色位置播放原版「Skip 消失」特效（需在 DeSpawn 之前，否则位置失效）
                Map map = pawn.Map;
                if (map != null && pawn.Spawned)
                {
                    EffecterDef skipExit = DefDatabase<EffecterDef>.GetNamedSilentFail("Skip_Exit");
                    skipExit?.Spawn(pawn.Position, map, 1f).Cleanup();
                }

                // 先脱离地图（不产生尸体、不判定死亡）
                if (pawn.Spawned)
                {
                    pawn.DeSpawn(DestroyMode.Vanish);
                }

                // 以 Discard 模式移交世界角色管理 → 彻底从世界移除
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
            }
            catch (Exception e)
            {
                LogUtil.Warning($"[分子重组枪] 移除角色 {pawn?.LabelShort} 时出现异常：{e}");
            }
        }

        /// <summary>基因特性判定（与主组件同一规则）</summary>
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
    }
}
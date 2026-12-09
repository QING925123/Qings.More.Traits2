using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using Verse.Sound;
using RimWorld;

namespace QING_Traits
{
    internal static partial class QING_TraitRewardExecutor
    {
        // ─────────────────────────────────────────────────────────────
        // 由 TraitRewardExecutor_通用奖励执行器.cs（原 3701 行）按区段拆出。
        // 本文件：扩展奖励——特性给予/随机特性（含池过滤与候选人构建）/特性移除/
        // 基因给予/基因随机/天气/武器升级/下一阶段，以及护盾破裂三式爆炸。
        // 拆分方式为 partial 同一类型：private 成员跨文件仍可互访，
        // 因此本次拆分未改动任何可见性、控制流与业务逻辑。
        // ─────────────────────────────────────────────────────────────

        // ==================== 特性 / 基因类扩展奖励实现 ====================

        /// <summary>
        /// 特性奖励：给予目标特性（原 DamageCounterTraitReward）
        /// 若目标已有同 Def 特性则跳过（与原版 HasTrait 判定一致）
        /// </summary>
        private static void ExecuteTraitGiveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.traitDef == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.story?.traits == null) continue;
                if (target.story.traits.HasTrait(reward.traitDef)) continue;

                try
                {
                    Trait trait = new(reward.traitDef, reward.traitDegree);
                    target.story.traits.GainTrait(trait);

                    // 技能等级：原版 TraitSet.GainTrait 不处理 skillGains。
                    // 原版只在两处显式应用：生成期（PawnGenerator.FinalLevelOfSkill 把它算进初始等级公式）
                    // 与成长时刻（ChoiceLetter_GrowthMoment 在 GainTrait 之后调用 ApplySkillGainFromTrait）。
                    // 运行期通过事件/奖励获得特性，必须与"成长时刻"保持一致，否则特性标注的技能加成不生效，
                    // 而移除侧（特性移除剂/特性提取剂/角色编辑器）会照常扣减，表现为"删除时倒扣本来有的技能等级"。
                    TraitUtility.ApplySkillGainFromTrait(target, trait);

                    // 强制热情：原版同样不由 GainTrait 处理，这里与模组既有约定保持一致
                    // （角色编辑器补丁 / 特性提取剂均为"只提升一层热情，上限 Major"）
                    ApplyForcedPassions(target, trait);

                    LogUtil.Message($"特性获得: {target.LabelShort} - {reward.traitDef.label} (degree={reward.traitDegree})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"特性给予异常 ({target?.LabelShort ?? "null"}): {ex}");
                }
            }
        }

        /// <summary>
        /// 随机特性奖励：从候选池（或全游戏特性库）中确定性随机抽取并给予若干特性。
        ///
        /// 【为何直接吃 traitHolder 而不走 ResolveTargets】
        /// 本奖励的主要使用场景是「死亡时触发」（死亡效果管理器），此刻 pawn 已处于 Dead 状态。
        /// 目标解析层与 TraitGive 的执行守卫都会跳过 Dead 的 Pawn，走解析会被整条吞掉；
        /// 因此这里与 CorpseRise / Divide 保持一致，直接以 traitHolder 为唯一目标。
        ///
        /// 【为何必须用 MPSafeRandom】
        /// 抽取结果会永久改变角色数据。多人游戏中若使用 UnityEngine.Random / RandomElement，
        /// 各客户端会抽到不同特性而失同步；MPSafeRandom 用「pawn + context + index」生成确定性序列，
        /// 保证所有客户端在同一次事件里抽到同一个结果。
        /// context 由配置的 traitRandomSalt 提供，多轮抽取时以轮次序号作为 index。
        ///
        /// 【与原 DeathCyclePatcher（死境循环）的关系】
        /// 抽取与过滤逻辑自 DeathCyclePatcher_死境循环.cs 的 ProcessDeathCycle 迁移而来，
        /// 原有的五条过滤规则全部保留：
        ///   ① 排除指定 defName（原为硬编码排除 QING_SJXH，现由 traitRandomExcludeDefNames 配置）
        ///   ② 排除角色已有的特性
        ///   ③ 排除 degreeDatas 为空的特性
        ///   ④ 排除 defName 以 QING_KB_ 开头的空白特性（可配置，默认开）
        ///   ⑤ 等级只在 commonality &gt; 0 的候选中抽取
        /// 同时补齐了原实现缺失的两项：GainTrait 之后的技能加成 / 强制热情应用（与 TraitGive 对齐），
        /// 以及抽取异常时的兜底日志。
        /// </summary>
        /// <param name="reward">奖励配置</param>
        /// <param name="traitHolder">特性持有者（死亡场景下允许已 Dead）</param>
        private static void ExecuteTraitRandomReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            // 防御性空值检查：story / traits 缺失的角色（动物、机械族、异常实体等）无法承载特性
            if (traitHolder?.story?.traits == null) return;

            int count = Mathf.Max(1, reward.traitRandomCount);
            string salt = reward.traitRandomSalt.NullOrEmpty() ? "TraitRandom" : reward.traitRandomSalt;

            // 池优先：配置了 traitRandomPoolKey 就交给特性池系统，
            // 旧字段 traitRandomFromAll / traitRandomPool 退化为「交集」约束（见 BuildTraitRandomPoolFilter）
            bool usePool = !reward.traitRandomPoolKey.NullOrEmpty();
            Predicate<TraitPool.TraitPoolEntry> poolFilter = usePool
                ? BuildTraitRandomPoolFilter(reward)
                : null;

            for (int i = 0; i < count; i++)
            {
                // 每轮都重建候选池：上一轮刚获得的特性必须立刻从池中剔除，否则会重复给予
                Trait picked = null;

                if (usePool)
                {
                    // ---- 池分支 ----
                    // 池条目自带 (TraitDef, TraitDegreeData) 粒度，一次抽完，不再二次抽等级。
                    // context 里拼上轮次 i：DrawTrait 内部会再拼 "_0"，若不拼轮次，多轮抽取会共用同一路随机序列。
                    picked = TraitPool.TraitPoolQuery.DrawTrait(
                        traitHolder,
                        reward.traitRandomPoolKey,
                        reward.traitRandomFitMode,
                        salt + "_" + i,
                        0f,
                        poolFilter
                    );

                    if (picked == null)
                    {
                        // 抽不到：区分「池本身抽空」与「角色已饱和」两种情况，方便排查配置
                        LogUtil.Warning(
                            $"随机特性奖励的池 {reward.traitRandomPoolKey} 抽不出候选" +
                            $"（池被筛空 / 在设置里被关闭 / 角色已拥有全部）: {traitHolder.LabelShort}"
                        );
                    }
                }
                else
                {
                    // ---- 旧分支：全库或显式候选列表，先抽 TraitDef 再抽 degree ----
                    List<TraitDef> candidates = BuildTraitRandomCandidates(reward, traitHolder);

                    if (candidates.Count == 0)
                    {
                        // 无可用特性：提示并终止后续抽取（沿用原死境循环的反馈行为）
                        Messages.Message(
                            "QING_RewardMessage_TraitRandom_None".Translate(traitHolder.LabelShort),
                            traitHolder,
                            MessageTypeDefOf.NeutralEvent
                        );
                        return;
                    }

                    TraitDef pickedDef = MPSafeRandom.SelectFromList(candidates, traitHolder, salt, i);
                    int degree = 0;

                    if (pickedDef != null && pickedDef.degreeDatas != null && pickedDef.degreeDatas.Count > 0)
                    {
                        // 等级只在 commonality > 0 的候选中抽取：commonality = 0 表示不参与自然生成的特殊等级
                        List<TraitDegreeData> validDegreeDatas = pickedDef.degreeDatas.Where(d => d.commonality > 0f).ToList();

                        if (validDegreeDatas.Count > 0)
                        {
                            // 等级抽取使用独立 context，避免与特性抽取共用同一路随机序列
                            TraitDegreeData degreeData = MPSafeRandom.SelectFromList(validDegreeDatas, traitHolder, salt + "_Degree", i);
                            degree = degreeData.degree;
                        }
                        // 所有等级 commonality 均为 0 时保留 degree = 0，仍然给予该特性（原实现行为）
                    }

                    if (pickedDef != null)
                    {
                        picked = new Trait(pickedDef, degree);
                    }
                }

                if (picked == null) continue;

                try
                {
                    traitHolder.story.traits.GainTrait(picked, false);

                    // 与 ExecuteTraitGiveReward 保持一致：原版 TraitSet.GainTrait 不处理 skillGains 与 forcedPassions，
                    // 运行期通过奖励获得特性时必须手动补齐，否则特性标注的技能加成 / 热情不生效。
                    TraitUtility.ApplySkillGainFromTrait(traitHolder, picked);
                    ApplyForcedPassions(traitHolder, picked);

                    AnnounceTraitGained(traitHolder, picked);

                    LogUtil.Message($"随机特性获得: {traitHolder.LabelShort} - {picked.def.defName} (degree={picked.Degree})");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"随机特性给予异常 ({traitHolder.LabelShort}): {ex}");
                }
            }
        }

        /// <summary>
        /// 输出「获得随机特性」的玩家消息，池分支与旧分支共用。
        /// </summary>
        private static void AnnounceTraitGained(Pawn traitHolder, Trait trait)
        {
            if (trait?.def == null) return;

            string traitDisplayName = trait.LabelCap;
            int degree = trait.Degree;

            Messages.Message(
                degree != 0
                    ? "QING_RewardMessage_TraitRandom_GainedWithDegree".Translate(
                        traitHolder.LabelShort, traitDisplayName, degree.ToString())
                    : "QING_RewardMessage_TraitRandom_Gained".Translate(
                        traitHolder.LabelShort, traitDisplayName),
                traitHolder,
                MessageTypeDefOf.NeutralEvent
            );
        }

        /// <summary>
        /// 构建「池 ∩ 旧字段」的交集过滤器。
        /// </summary>
        /// <remarks>
        /// 【为什么是交集而不是覆盖】
        /// 主人定案的语义：池决定范围上限，旧字段只能进一步收窄，不能放宽。
        /// 这样历史 XML（只写了 traitRandomPool 白名单的奖励）在加上池 key 之后行为不会突变，
        /// 而新配置只写池 key 时（旧字段为空）交集退化为「什么都不限制」，等于纯池抽取。
        ///
        /// 【traitRandomFromAll 的处理】
        /// 该字段语义是「忽略 traitRandomPool、从全库随机」，因此它就是「不额外限制」，
        /// 与 traitRandomPool 同时存在时以它为宽（与旧实现里 `fromAll || pool == null` 的短路顺序一致）。
        /// </remarks>
        private static Predicate<TraitPool.TraitPoolEntry> BuildTraitRandomPoolFilter(TraitRewardConfig reward)
        {
            // 旧字段为空 / 显式要求全库 → 不额外限制，池自身就是范围
            // 下面读的旧字段带 [Obsolete]，兼容分支必须能编译，故关掉 CS0618。
#pragma warning disable CS0618 // 类型或成员已过时
            if (reward.traitRandomFromAll || reward.traitRandomPool == null || reward.traitRandomPool.Count == 0)
            {
                return null;
            }

            // 旧白名单非空 → 池里抽到的特性必须也在白名单中（逐条比对 TraitDef，不涉及 degree）
            List<TraitDef> whitelist = reward.traitRandomPool;
#pragma warning restore CS0618 // 类型或成员已过时
            return entry => entry.def != null && whitelist.Contains(entry.def);
        }


        /// <summary>
        /// 构建随机特性的候选池，应用配置的排除项与通用健全性规则。
        ///
        /// 【为何每次重建而不缓存】同一轮内刚获得的特性必须立刻从池中剔除，
        /// 且候选池依赖角色当前特性集合，缓存会带来不一致风险；
        /// 本奖励的触发频率极低（死亡等事件），重建开销可以接受。
        /// </summary>
        private static List<TraitDef> BuildTraitRandomCandidates(TraitRewardConfig reward, Pawn pawn)
        {
            // 候选来源：全库开关优先；否则使用显式配置的候选池
            // 下面读的旧字段带 [Obsolete]，兼容分支必须能编译，故关掉 CS0618。
#pragma warning disable CS0618 // 类型或成员已过时
            IEnumerable<TraitDef> source = (reward.traitRandomFromAll || reward.traitRandomPool == null || reward.traitRandomPool.Count == 0)
                ? (IEnumerable<TraitDef>)DefDatabase<TraitDef>.AllDefsListForReading
                : reward.traitRandomPool;

            List<string> excludeDefNames = reward.traitRandomExcludeDefNames;
#pragma warning restore CS0618 // 类型或成员已过时
            bool excludeBlank = reward.traitRandomExcludeBlankTraits;

            return source.Where(t =>
                t != null
                && !pawn.story.traits.HasTrait(t)
                && t.degreeDatas != null && t.degreeDatas.Count > 0
                && t.degreeDatas.Any(d => d.commonality > 0f)
                && (excludeDefNames == null || !excludeDefNames.Contains(t.defName))
                && (!excludeBlank || !t.defName.StartsWith("QING_KB_"))
            ).ToList();
        }

        /// <summary>
        /// 为目标应用特性配置的强制热情（forcedPassions）。
        /// 规则与角色编辑器补丁的 AddForcedPassions 保持一致：
        /// 只提升一层热情、上限 Passion.Major，避免覆盖玩家已有的更高热情。
        /// </summary>
        private static void ApplyForcedPassions(Pawn pawn, Trait trait)
        {
            if (pawn?.skills == null || trait?.def?.forcedPassions == null) return;

            foreach (var skillDef in trait.def.forcedPassions)
            {
                if (skillDef == null) continue;

                SkillRecord skill = pawn.skills.GetSkill(skillDef);
                if (skill != null && skill.passion < Passion.Major)
                {
                    skill.passion++;
                }
            }
        }

        /// <summary>
        /// 移除特性奖励（原 DamageCounterRemoveTraitReward）
        /// 按 Def+Degree 精确匹配后移除
        /// </summary>
        private static void ExecuteTraitRemoveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.traitDef == null || targets == null) return;

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.story?.traits == null) continue;

                try
                {
                    var trait = target.story.traits.allTraits
                        .FirstOrDefault(t => t.def == reward.traitDef && t.Degree == reward.traitDegree);
                    if (trait != null)
                    {
                        target.story.traits.RemoveTrait(trait);
                        LogUtil.Message($"特性移除: {target.LabelShort} - {reward.traitDef.label}");
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"特性移除异常 ({target?.LabelShort ?? "null"}): {ex}");
                }
            }
        }

        /// <summary>
        /// 基因奖励：给予指定基因（原 DamageCounterGeneReward，需 Biotech DLC）
        /// 目标已有该激活基因时跳过
        /// </summary>
        private static void ExecuteGeneGiveReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (reward.geneDef == null || targets == null) return;

            if (!ModsConfig.BiotechActive)
            {
                LogUtil.Warning("基因奖励执行失败：Biotech DLC 未激活！");
                return;
            }

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.genes == null) continue;
                if (target.genes.HasActiveGene(reward.geneDef)) continue;

                try
                {
                    target.genes.AddGene(reward.geneDef, false);
                    LogUtil.Message($"基因获得: {target.LabelShort} - {reward.geneDef.label}");
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"基因给予异常 ({target?.LabelShort ?? "null"}): {ex}");
                }
            }
        }

        /// <summary>
        /// 随机基因奖励（原 DamageCounterRandomGeneReward，需 Biotech DLC）
        /// geneRandomFromAll=true 从全库过滤（biostatCpx<10、剔除Archite），否则从 genePool 抽取
        /// 使用 MPSafeRandom 保证联机跨端一致
        /// </summary>
        private static void ExecuteGeneRandomReward(TraitRewardConfig reward, List<Pawn> targets)
        {
            if (targets == null || targets.Count == 0) return;

            if (!ModsConfig.BiotechActive)
            {
                LogUtil.Warning("随机基因奖励执行失败：Biotech DLC 未激活！");
                return;
            }

            foreach (var target in targets)
            {
                if (target == null || target.Dead || target.genes == null) continue;

                try
                {
                    var geneSet = target.genes;

                    List<GeneDef> availableGenes;
                    if (reward.geneRandomFromAll)
                    {
                        availableGenes = [.. DefDatabase<GeneDef>.AllDefs
                            .Where(g => !geneSet.HasActiveGene(g) &&
                                       g.displayCategory != null &&
                                       g.biostatCpx < 10 &&
                                       !g.defName.Contains("Archite") &&
                                       // 可选：排除外貌类基因（发色/肤色/发型/体型等）
                                       (!reward.geneExcludeAppearance || !IsAppearanceGene(g)))];
                    }
                    else
                    {
                        if (reward.genePool == null || reward.genePool.Count == 0) continue;
                        availableGenes = [.. reward.genePool.Where(g => !geneSet.HasActiveGene(g))];
                    }

                    if (availableGenes.Count == 0) continue;

                    int count = Mathf.Min(reward.geneRandomCount, availableGenes.Count);
                    for (int i = 0; i < count; i++)
                    {
                        int randomIndex = MPSafeRandom.Range(0, availableGenes.Count, target, "GeneReward");
                        GeneDef selectedGene = availableGenes[randomIndex];
                        availableGenes.RemoveAt(randomIndex);
                        geneSet.AddGene(selectedGene, false);
                        LogUtil.Message($"随机基因获得: {target.LabelShort} - {selectedGene.label}");
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Warning($"随机基因奖励异常 ({target?.LabelShort ?? "null"}): {ex}");
                }
            }
        }

        /// <summary>
        /// 判断是否为外貌类基因
        /// 原版 Biotech 的发色/肤色/发型/体型等外观基因，其 displayCategory 分类名均以 "Cosmetic" 开头
        /// （如 Cosmetic_Skin=肤色、Cosmetic_Hair=发色、Cosmetic=发型/耳朵/鼻子等、Cosmetic_Body=体型）
        /// 该规律同样适用于遵循原版规范的其他 mod 基因
        /// </summary>
        private static bool IsAppearanceGene(GeneDef gene)
        {
            return gene?.displayCategory?.defName?.StartsWith("Cosmetic") == true;
        }

        /// <summary>
        /// 天气奖励（原 DamageCounterTriggerWeather）
        /// 切换当前地图天气，优先取传入 map，其次取 traitHolder.MapHeld
        /// 注：weatherDurationTicks 在 RimWorld 中由天气管理器内部决定，此处不额外强制时长
        /// </summary>
        private static void ExecuteWeatherReward(TraitRewardConfig reward, Pawn traitHolder, Map map)
        {
            if (reward.weatherDef == null) return;

            Map targetMap = map ?? traitHolder?.MapHeld;
            if (targetMap == null) return;

            try
            {
                targetMap.weatherManager.TransitionTo(reward.weatherDef);
                LogUtil.Message($"天气切换: {targetMap} → {reward.weatherDef.label}");
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"天气切换异常: {ex}");
            }
        }

        /// <summary>
        /// 武器品质升级奖励（原 DamageCounterWeaponUpgradeReward · 血淬锻造）
        /// 目标槽位武器品质提升 weaponQualityLevels 级，上限 weaponMaxQuality（默认Legendary）
        /// 消息规则：仅在配置了对应 message 字段时通过 Messages.Message 显示，未配置则静默执行
        /// 占位符：{PAWN}/{WEAPON}/{OLD_QUALITY}/{NEW_QUALITY}/{SLOT} 与 {0}/{1}
        /// </summary>
        private static void ExecuteWeaponUpgradeReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (traitHolder == null || traitHolder.equipment == null) return;

            try
            {
                ThingWithComps weapon = reward.weaponSlot switch
                {
                    WeaponUpgradeSlot.Primary => traitHolder.equipment.Primary,
                    // RimWorld 1.6 不支持副手装备槽位，预留
                    _ => null
                };

                string slotLabel = reward.weaponSlot == WeaponUpgradeSlot.Primary
                    ? "QING_WeaponUpgrade_SlotPrimary".Translate()
                    : "QING_WeaponUpgrade_SlotSecondary".Translate();

                // 无武器
                if (weapon == null)
                {
                    if (!reward.weaponNoWeaponMessage.NullOrEmpty())
                    {
                        string msg = FormatWeaponMessage(reward.weaponNoWeaponMessage,
                            new Dictionary<string, string>
                            {
                                { "PAWN", traitHolder.LabelShort },
                                { "SLOT", slotLabel }
                            });
                        Messages.Message(msg, traitHolder, MessageTypeDefOf.RejectInput);
                    }
                    return;
                }

                CompQuality qualityComp = weapon.TryGetComp<CompQuality>();
                if (qualityComp == null)
                {
                    if (!reward.weaponCannotImproveMessage.NullOrEmpty())
                    {
                        string msg = FormatWeaponMessage(reward.weaponCannotImproveMessage,
                            new Dictionary<string, string> { { "0", weapon.LabelCap } });
                        Messages.Message(msg, traitHolder, MessageTypeDefOf.RejectInput);
                    }
                    return;
                }

                QualityCategory maxQ = reward.weaponMaxQuality ?? QualityCategory.Legendary;

                // 已达上限
                if (qualityComp.Quality >= maxQ)
                {
                    if (!reward.weaponMaxQualityMessage.NullOrEmpty())
                    {
                        string msg = FormatWeaponMessage(reward.weaponMaxQualityMessage,
                            new Dictionary<string, string>
                            {
                                { "0", weapon.LabelCap },
                                { "1", qualityComp.Quality.GetLabel() }
                            });
                        Messages.Message(msg, traitHolder, MessageTypeDefOf.NeutralEvent);
                    }
                    return;
                }

                QualityCategory currentQuality = qualityComp.Quality;
                int targetQualityInt = (int)currentQuality + reward.weaponQualityLevels;
                int maxQualityInt = (int)maxQ;
                if (targetQualityInt > maxQualityInt) targetQualityInt = maxQualityInt;
                QualityCategory targetQuality = (QualityCategory)targetQualityInt;

                string oldQualityLabel = currentQuality.GetLabel();
                string newQualityLabel = targetQuality.GetLabel();

                qualityComp.SetQuality(targetQuality, ArtGenerationContext.Colony);

                // 成功消息
                if (!reward.weaponSuccessMessage.NullOrEmpty())
                {
                    string msg = FormatWeaponMessage(reward.weaponSuccessMessage,
                        new Dictionary<string, string>
                        {
                            { "PAWN", traitHolder.LabelShort },
                            { "WEAPON", weapon.LabelCap },
                            { "OLD_QUALITY", oldQualityLabel },
                            { "NEW_QUALITY", newQualityLabel },
                            { "SLOT", slotLabel }
                        });
                    Messages.Message(msg, traitHolder, MessageTypeDefOf.PositiveEvent);
                }
                else
                {
                    LogUtil.Message($"武器升级: {traitHolder.LabelShort} - {weapon.LabelCap} {oldQualityLabel} → {newQualityLabel}");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"武器升级奖励异常: {ex}");
            }
        }

        /// <summary>
        /// 消息占位符替换辅助（{KEY} → value）
        /// </summary>
        private static string FormatWeaponMessage(string template, Dictionary<string, string> parameters)
        {
            if (template.NullOrEmpty()) return null;
            string result = template;
            if (parameters != null)
            {
                foreach (var kv in parameters)
                {
                    result = result.Replace("{" + kv.Key + "}", kv.Value);
                }
            }
            return result;
        }

        /// <summary>
        /// 阶段切换奖励（原 DamageCounterNextStage）
        /// 为 traitHolder 添加下一阶段 Hediff；若已存在该下一阶段 Hediff 则跳过（防重复）
        /// 【注意】原事件计数器 Comp 从未消费 nextStages 字段，此实现为补全原设计意图
        /// </summary>
        private static void ExecuteNextStageReward(TraitRewardConfig reward, Pawn traitHolder)
        {
            if (reward.nextStageHediffDef == null || traitHolder == null) return;
            if (traitHolder.health?.hediffSet == null) return;

            try
            {
                // 防重复：已有下一阶段 Hediff 则不再添加
                if (traitHolder.health.hediffSet.GetFirstHediffOfDef(reward.nextStageHediffDef) != null) return;

                Hediff newHediff = HediffMaker.MakeHediff(reward.nextStageHediffDef, traitHolder);
                traitHolder.health.AddHediff(newHediff);
                LogUtil.Message($"阶段切换: {traitHolder.LabelShort} → {reward.nextStageHediffDef.label}");
            }
            catch (Exception ex)
            {
                LogUtil.Warning($"阶段切换异常: {ex}");
            }
        }


        // ==================== 护盾破裂专属效果实现 ====================

        /// <summary>
        /// 灭火泡沫爆炸：扑灭范围内火焰，并在地面留下灭火泡沫污渍
        /// 参考：Vanya_ShieldBelt 的 fireFoamBurster 实现
        /// </summary>
        /// <param name="pawn">触发爆炸的Pawn（通常是护盾持有者）</param>
        /// <param name="radius">爆炸半径（格）</param>
        private static void ExecuteExtinguishExplosion(Pawn pawn, float radius)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
            {
                LogUtil.Warning("灭火泡沫爆炸执行失败：Pawn 未生成或地图为空");
                return;
            }

            try
            {
                GenExplosion.DoExplosion(
                    center: pawn.PositionHeld,
                    map: pawn.MapHeld,
                    radius: radius,
                    damType: DamageDefOf.Extinguish,
                    instigator: pawn,
                    damAmount: 9999,                    // 高伤害确保扑灭所有火焰
                    armorPenetration: -1f,
                    explosionSound: DamageDefOf.Extinguish.soundExplosion,
                    postExplosionSpawnThingDef: ThingDefOf.Filth_FireFoam,
                    postExplosionSpawnChance: 1f,
                    postExplosionSpawnThingCount: 2);

                LogUtil.Message($"灭火泡沫爆炸：位置 {pawn.PositionHeld}, 半径 {radius:F1}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"灭火泡沫爆炸执行异常: {ex}");
            }
        }

        /// <summary>
        /// 致盲烟雾爆炸：释放 BlindSmoke 气体，遮蔽视野干扰敌人瞄准
        /// 参考：Vanya_ShieldBelt 的 breakWithSmoke 实现
        /// </summary>
        /// <param name="pawn">触发爆炸的Pawn</param>
        /// <param name="radius">爆炸半径（格）</param>
        private static void ExecuteSmokeExplosion(Pawn pawn, float radius)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
            {
                LogUtil.Warning("烟雾爆炸执行失败：Pawn 未生成或地图为空");
                return;
            }

            try
            {
                GenExplosion.DoExplosion(
                    center: pawn.PositionHeld,
                    map: pawn.MapHeld,
                    radius: radius,
                    damType: DamageDefOf.Smoke,
                    instigator: pawn,
                    damAmount: -1,                       // -1 表示使用 DamageDef 默认值
                    armorPenetration: -1f,
                    postExplosionGasType: GasType.BlindSmoke,
                    postExplosionGasAmount: 255,
                    screenShakeFactor: 0f);              // 烟雾不震屏

                LogUtil.Message($"致盲烟雾爆炸：位置 {pawn.PositionHeld}, 半径 {radius:F1}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"烟雾爆炸执行异常: {ex}");
            }
        }

        /// <summary>
        /// EMP爆炸：对范围内机械族与能量护盾造成伤害与瘫痪
        /// </summary>
        /// <param name="pawn">触发爆炸的Pawn</param>
        /// <param name="radius">爆炸半径（格）</param>
        private static void ExecuteEmpExplosion(Pawn pawn, float radius)
        {
            if (pawn == null || !pawn.Spawned || pawn.MapHeld == null)
            {
                LogUtil.Warning("EMP爆炸执行失败：Pawn 未生成或地图为空");
                return;
            }

            try
            {
                GenExplosion.DoExplosion(
                    center: pawn.PositionHeld,
                    map: pawn.MapHeld,
                    radius: radius,
                    damType: DamageDefOf.EMP,
                    instigator: pawn,
                    damAmount: 30,
                    armorPenetration: -1f);

                LogUtil.Message($"EMP爆炸：位置 {pawn.PositionHeld}, 半径 {radius:F1}");
            }
            catch (Exception ex)
            {
                LogUtil.Error($"EMP爆炸执行异常: {ex}");
            }
        }

    }
}

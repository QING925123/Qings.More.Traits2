using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 献祭仪典仪式结果Worker
    ///
    /// 继承自 RitualOutcomeEffectWorker_FromQuality（基于质量的结果判定）
    ///
    /// 核心逻辑：
    /// 1. 获取被献祭者（sacrifice角色）
    /// 2. 计算其市场价值（MarketValue，含装备、植入物等）
    /// 3. 在献祭位置生成等量白银（ThingDefOf.Silver）
    /// 4. 处死被献祭者（火焰伤害循环至死亡）
    /// 5. 消耗35个活铁（Bioferrite）— 从殖民地库存中扣除
    /// 6. 给参与者施加对应等级的心情效果
    /// 7. 发送Letter通知结果
    ///
    /// 前置条件：
    /// - 需要Ideology DLC（仪式系统）
    /// - 需要Anomaly DLC（活铁资源）
    /// </summary>
    public class RitualOutcomeEffectWorker_HumanSacrifice : RitualOutcomeEffectWorker_FromQuality
    {
        #region ==================== 常量配置 ====================

        /// <summary>活铁消耗数量</summary>
        private const int BIOFERRITE_COST = 35;

        /// <summary>活铁defName</summary>
        private const string BIOFERRITE_DEF_NAME = "Bioferrite";

        #endregion

        #region ==================== 构造函数 ====================

        /// <summary>无参构造（XML加载时使用）</summary>
        public RitualOutcomeEffectWorker_HumanSacrifice() { }

        /// <summary>带Def的构造</summary>
        public RitualOutcomeEffectWorker_HumanSacrifice(RitualOutcomeEffectDef def) : base(def) { }

        #endregion

        #region ==================== 主入口：Apply覆写 ====================

        /// <summary>
        /// 仪式完成时调用 — 执行献祭核心逻辑
        /// </summary>
        /// <param name="progress">仪式进度(0-1)</param>
        /// <param name="totalPresence">参与者列表及其参与度</param>
        /// <param name="jobRitual">仪式实例</param>
        public override void Apply(
            float progress,
            Dictionary<Pawn, int> totalPresence,
            LordJob_Ritual jobRitual)
        {
            // === 安全守卫 ===
            if (jobRitual == null || jobRitual.Map == null)
            {
                LogUtil.Warning("献祭仪典: ritual或map为null");
                return;
            }

            Map map = jobRitual.Map;

            // === 步骤1：计算质量并获取结果等级 ===
            float quality = base.GetQuality(jobRitual, progress);
            RitualOutcomePossibility outcome = this.GetOutcome(quality, jobRitual);

            // === 步骤2：获取被献祭者 ===
            Pawn sacrificeTarget = jobRitual.PawnWithRole("sacrifice");
            if (sacrificeTarget == null || sacrificeTarget.Dead)
            {
                LogUtil.Warning("献祭仪典: 未找到被献祭目标或目标已死亡");
                Messages.Message(
                    "QING_SacrificeTargetInvalid".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            // === 步骤3：检查活铁库存并消耗 ===
            if (!TryConsumeBioferrite(map))
            {
                Messages.Message(
                    "QING_BioferriteInsufficient".Translate(),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            // === 步骤4：获取市场价值（直接使用Pawn.MarketValue，已包含装备、植入物等）===
            float marketValue = sacrificeTarget.MarketValue;

            // === 步骤5：根据结果等级调整产出倍率 ===
            float multiplier = GetOutcomeMultiplier(outcome.label);
            int silverAmount = (int)(marketValue * multiplier);
            silverAmount = Math.Max(1, silverAmount);

            // === 步骤6：生成白银 ===
            SpawnSilver(jobRitual.selectedTarget.Cell, map, silverAmount);

            // === 步骤7：处死被献祭者（参考VIE WickerManBurning实现） ===
            KillSacrificeTarget(sacrificeTarget, jobRitual.PawnWithRole("officiant"));

            // === 步骤8：给所有参与者施加心情效果 ===
            foreach (Pawn participant in totalPresence.Keys)
            {
                if (participant != null && !participant.Dead && participant.needs?.mood != null)
                {
                    base.GiveMemoryToPawn(participant, outcome.memory, jobRitual);
                }
            }

            // === 步骤9：构建并发送结果信件 ===
            string letterText = BuildResultLetterText(sacrificeTarget, silverAmount, outcome, quality, progress, jobRitual);

            Find.LetterStack.ReceiveLetter(
                "OutcomeLetterLabel".Translate(outcome.label.Named("OUTCOMELABEL"), jobRitual.Ritual.Label.Named("RITUALLABEL")),
                letterText,
                outcome.positivityIndex >= 0 ? LetterDefOf.RitualOutcomePositive : LetterDefOf.RitualOutcomeNegative,
                jobRitual.selectedTarget);

            // === 日志记录 ===
            LogUtil.Message($"献祭仪典完成 | 目标: {sacrificeTarget.LabelShort} | " +
                       $"市场价值: {marketValue:F0} | 白银产出: {silverAmount} | " +
                       $"结果等级: {outcome.label} | 倍率: {multiplier}x");
        }

        #endregion

        #region ==================== 核心步骤实现 ====================

        /// <summary>
        /// 根据结果等级获取白银产出倍率
        /// </summary>
        private float GetOutcomeMultiplier(string outcomeLabel)
        {
            if (string.IsNullOrEmpty(outcomeLabel)) return 1.0f;

            return outcomeLabel switch
            {
                "Terrible" => 0.5f,
                "Lackluster" => 0.75f,
                "Glorious" => 1.5f,
                _ => 1.0f // Good 或未知情况
            };
        }

        /// <summary>
        /// 在指定位置生成白银堆
        /// </summary>
        private void SpawnSilver(IntVec3 pos, Map map, int amount)
        {
            if (amount <= 0 || map == null) return;

            Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = amount;

            IntVec3 spawnPos = DropCellFinder.TradeDropSpot(map);

            if (pos.InBounds(map))
            {
                CellFinder.TryFindRandomCellNear(
                    pos, map, 3,
                    c => c.Walkable(map) && !c.Filled(map),
                    out spawnPos);
            }

            GenDrop.TryDropSpawn(silver, spawnPos, map, ThingPlaceMode.Near, out _);
        }

        /// <summary>
        /// 处死被献祭者
        ///
        /// 参考VIE WickerManBurning的实现方式：
        /// 使用火焰伤害循环攻击直到死亡，
        /// 同时标记为仪式死亡(killedByRitual)并设置罪恶值
        /// </summary>
        private void KillSacrificeTarget(Pawn target, Pawn instigator)
        {
            if (target == null || target.Dead) return;

            try
            {
                // 标记为有罪（高罪恶值确保不触发负面心情连锁）
                target.guilt.Notify_Guilty(900000);

                // 标记为仪式致死
                target.health.killedByRitual = true;

                // 循环施加火焰伤害直到死亡（参考VIE WickerManBurning）
                // 联机兼容：循环内会多次抽取衣物，用递增 index 保证每轮抽到不同衣物
                int clothingPickIndex = 0;

                // 【防御】循环必须有上限。
                // 每个存活 pawn 的普通血量在百点量级，10 点/轮正常几十轮内必死；
                // 但若目标被其他模组拦截死亡（DamageWorker 返回空、godmode、无敌 hediff），
                // 旧的无上限 do-while 会让整个仪式卡死在 tick 里，并每轮往 BattleLog 塞一条记录，
                // 表现为游戏假死 + 内存持续增长。超过上限即强制击杀作为兜底。
                const int MAX_BURN_ROUNDS = 1000;
                int burnRound = 0;

                while (!target.Dead)
                {
                    if (++burnRound > MAX_BURN_ROUNDS)
                    {
                        LogUtil.Warning($"献祭目标 {target.LabelShortCap} 在 {MAX_BURN_ROUNDS} 轮火焰伤害后仍未死亡，强制击杀兜底");
                        if (!target.Dead)
                        {
                            target.Kill(new DamageInfo(DamageDefOf.Crush, 9999));
                        }
                        break;
                    }

                    // 创建战斗日志条目
                    var logEntry = new BattleLogEntry_DamageTaken(
                        target,
                        RulePackDefOf.DamageEvent_Fire,
                        null);
                    Find.BattleLog.Add(logEntry);

                    // 施加火焰伤害
                    DamageInfo dinfo = new DamageInfo(
                        DamageDefOf.Flame,      // 火焰伤害类型
                        10f,                     // 伤害量
                        0f,                      // 穿甲
                        -1f,                     // 角度
                        instigator,              // 施加者（主持者）
                        null,                    // 命中部位
                        null,                    // 命中深度
                        DamageInfo.SourceCategory.ThingOrUnknown,
                        null,
                        true,
                        true,
                        QualityCategory.Normal,
                        true,
                        false);
                    dinfo.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);

                    target.TakeDamage(dinfo).AssociateWithLog(logEntry);

                    // 同时烧毁一件衣物（增加视觉效果）
                    // 联机兼容：替换 TryRandomElement，确保两端烧毁同一件衣物
                    Apparel clothing = target.apparel == null
                        ? null
                        : MPSafeRandom.SelectFromList(
                            target.apparel.WornApparel, target, "HumanSacrificeBurnApparel", ++clothingPickIndex);
                    if (clothing != null)
                    {
                        clothing.TakeDamage(new DamageInfo(
                            DamageDefOf.Flame, 10f, 0f, -1f,
                            instigator, null, null,
                            DamageInfo.SourceCategory.ThingOrUnknown,
                            null, true, true,
                            QualityCategory.Normal, true, false));
                    }
                } // while 循环体结束（循环条件在上方 while 处）
            }
            catch (Exception ex)
            {
                LogUtil.Error($"处死献祭目标失败: {ex}");
                // 强制回退：直接设置Dead状态
                if (!target.Dead)
                {
                    target.Kill(new DamageInfo(DamageDefOf.Crush, 9999));
                }
            }
        }

        /// <summary>
        /// 尝试消耗指定数量的活铁（Bioferrite）
        /// </summary>
        /// <returns>true=消耗成功, false=库存不足</returns>
        private bool TryConsumeBioferrite(Map map)
        {
            // Anomaly DLC未加载时跳过
            if (!ModsConfig.AnomalyActive)
            {
                LogUtil.Message("Anomaly DLC未加载，跳过活铁消耗");
                return true;
            }

            ThingDef bioferriteDef = DefDatabase<ThingDef>.GetNamedSilentFail(BIOFERRITE_DEF_NAME);
            if (bioferriteDef == null)
            {
                LogUtil.Error($"无法找到 ThingDef: {BIOFERRITE_DEF_NAME}");
                return false;
            }

            int totalAvailable = map.listerThings.ThingsOfDef(bioferriteDef).Sum(t => t.stackCount);

            if (totalAvailable < BIOFERRITE_COST)
            {
                LogUtil.Message($"活铁不足: 需要{BIOFERRITE_COST}, 当前{totalAvailable}");
                return false;
            }

            int remainingToConsume = BIOFERRITE_COST;

            // 注意：ThingsOfDef 返回的是 ListerThings 内部缓存 List 的引用而非副本。
            // 若直接在遍历中销毁物品（SplitOff 清空整堆会触发移除），会修改正在枚举的
            // 集合导致 "Collection was modified" 异常，因此先复制为快照再操作。
            var bioferriteThings = map.listerThings.ThingsOfDef(bioferriteDef).ToList();
            foreach (var thing in bioferriteThings)
            {
                if (thing == null || thing.Destroyed) continue;
                if (remainingToConsume <= 0) break;

                int toTake = Math.Min(thing.stackCount, remainingToConsume);
                thing.SplitOff(toTake).Destroy();
                remainingToConsume -= toTake;
            }

            if (remainingToConsume > 0)
            {
                LogUtil.Warning($"活铁扣除不完整: 还差{remainingToConsume}");
                return false;
            }

            return true;
        }

        /// <summary>
        /// 构建结果信件文本
        /// </summary>
        private string BuildResultLetterText(
            Pawn sacrifice,
            int silverAmount,
            RitualOutcomePossibility outcome,
            float quality,
            float progress,
            LordJob_Ritual jobRitual)
        {
            // 基础描述（来自outcomeDef配置）
            string text = outcome.description.Formatted(jobRitual.Ritual.Label).CapitalizeFirst();

            // 质量分解说明
            text += "\n\n" + base.OutcomeQualityBreakdownDesc(quality, progress, jobRitual);

            // 心情影响说明
            string moodDesc = this.def.OutcomeMoodBreakdown(outcome);
            if (!moodDesc.NullOrEmpty())
            {
                text = text + "\n\n" + moodDesc;
            }

            // 白银产出信息
            // 【1.7 陷阱】必须显式 ToString()：`string + TaggedString` 会走 op_Addition 产出
            // TaggedString，再经 op_Implicit → StripTags() 把 text 里【已有】的 <color> 一并剥掉，
            // 不只是新加的这一行。见 AGENTS.md §2.5 ⑦。
            text += "\n\n" + "QING_Letter_SacrificeComplete_Text".Translate(
                sacrifice.LabelShort,
                silverAmount.ToString(),
                outcome.label
            ).ToString();

            return text;
        }

        #endregion
    }
}

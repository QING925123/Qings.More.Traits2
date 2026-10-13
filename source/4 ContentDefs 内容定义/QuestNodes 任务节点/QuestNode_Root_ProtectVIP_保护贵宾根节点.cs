using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace QING_Traits
{
    /// <summary>
    /// 「保护贵宾」任务根节点
    ///
    /// 任务流程：
    ///   1. 生成一名不属于玩家阵营的贵宾，随机赋予稀有特性（走 QuestTraitGrantUtility），暂住殖民地；
    ///   2. 按配置在暂住期内触发固定波次的敌袭（每波由 QING_GuardTeamDef 描述组成方式/附加特性/武器）；
    ///   3. 暂住到期后掷一次 50%（可配）判定：
    ///      · 中 → 贵宾直接加入玩家阵营，任务成功；
    ///      · 不中 → 贵宾致谢后离开，离开地图时空投一个 SSR 特性数据包作为谢礼。
    ///   4. 贵宾死亡/被绑架/被逮捕/被流放 → 任务失败。
    ///
    /// 信号绑定说明（关键机制）：
    ///   QuestGen_Delay.Delay 的 inner 委托与 QuestGen_Signal.SignalPass 的 action 都在
    ///   「任务生成期」立即执行，运行时通过 QuestGenUtility.RunInner 把当前 slate.inSignal
    ///   临时置为「上位部件的触发信号」；因此 inner/action 内以 inSignal = null 注册的部件，
    ///   会自动绑定到该信号，并在对应时机触发。故 50% 判定在生成期完成并烘焙进任务部件，
    ///   这是原版标准做法（参考原版寄居难民任务）。
    /// </summary>
    public class QuestNode_Root_ProtectVIP : QuestNode
    {
        /// <summary>
        /// 贵宾兵种（为空时回退为普通村民 Villager）。
        /// </summary>
        public PawnKindDef vipKind;

        /// <summary>
        /// 贵宾稀有特性保底档位（池下限，低于 SR 会被工具类回退为 SR）。
        /// </summary>
        public TraitRaritySystem.RarityType vipMinTier = TraitRaritySystem.RarityType.SR;

        /// <summary>
        /// 贵宾各次稀有特性抽取概率（第一项通常为 1.0 保底必中）。
        /// </summary>
        public List<float> vipRollChances = new List<float> { 1.0f, 0.3f };

        /// <summary>
        /// 贵宾暂住天数范围（到期后进行加入判定）。
        /// </summary>
        public IntRange stayDays = new IntRange(8, 15);

        /// <summary>
        /// 首波敌袭相对任务开始的延迟天数范围。
        /// </summary>
        public IntRange firstWaveDelayDays = new IntRange(2, 3);

        /// <summary>
        /// 相邻两波敌袭之间的间隔天数范围。
        /// </summary>
        public IntRange waveIntervalDays = new IntRange(2, 4);

        /// <summary>
        /// 波次队伍配置列表（按顺序逐波触发），引用 QING_GuardTeamDef 的 defName。
        /// </summary>
        public List<QING_GuardTeamDef> waveTeams;

        /// <summary>
        /// 敌袭所属派系（通常由前置 QuestNode 选出敌对派系后经 slate 传入）。
        /// </summary>
        public SlateRef<Faction> enemyFaction;

        /// <summary>
        /// 到期后贵宾选择加入玩家的概率（0~1）。
        /// </summary>
        public float joinChance = 0.5f;

        /// <summary>
        /// 贵宾未加入、离开地图后空投的奖励物品（通常为 SSR 特性数据包）。
        /// </summary>
        public ThingDef rewardThingDef;

        /// <summary>
        /// 空投奖励数量。
        /// </summary>
        public int rewardCount = 1;

        /// <summary>
        /// 敌袭整体点数倍率：每波实际点数 = slate["points"]（叙事者威胁点数）× 本倍率 × 队伍 pointsFactor。
        /// 用于把本任务整体强度提升到 4 星以上（XML 可配，默认 1.5）。
        /// </summary>
        public float pointMultiplier = 1.5f;

        /// <summary>
        /// 实际触发的波次数：从 waveTeams 池中随机抽取的「互不相同」队伍数量（XML 可配，默认 2）。
        /// 抽取数量会被限制在 1 ~ 池内有效队伍数之间。
        /// </summary>
        public int waveCount = 2;

        protected override bool TestRunInt(Slate slate)
        {
            // 需要一张玩家所在地图，且必须已选好敌对派系，否则任务不生成
            return QuestGen_Get.GetMap(false, null, false) != null
                && slate.TryGet<Faction>("enemyFaction", out _);
        }

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map map = QuestGen_Get.GetMap(false, null, false);

            if (map == null)
            {
                LogUtil.Error("[QING贵宾任务] 未能获取玩家地图，任务取消生成。");
                return;
            }

            Faction enemy = enemyFaction.GetValue(slate);
            if (enemy == null)
            {
                LogUtil.Error("[QING贵宾任务] 未取得敌对派系，任务取消生成。");
                return;
            }

            // ---------- 1. 创建贵宾所属的临时中立派系 ----------
            Faction visitorFaction = CreateVisitorFaction();
            if (visitorFaction == null)
            {
                LogUtil.Error("[QING贵宾任务] 临时访客派系创建失败，任务取消生成。");
                return;
            }

            // ---------- 2. 生成贵宾本体并赋予稀有特性 ----------
            PawnKindDef kind = vipKind ?? PawnKindDefOf.Villager;
            Pawn vip = quest.GeneratePawn(kind, visitorFaction, true, null, 0f, true, null, 0f, 0f, false, true, DevelopmentalStage.Adult, true);
            if (vip == null)
            {
                LogUtil.Error("[QING贵宾任务] 贵宾生成失败，任务取消生成。");
                return;
            }
            QuestTraitGrantUtility.GrantRarityTraits(vip, vipMinTier, vipRollChances, "ProtectVIP");
            visitorFaction.leader = vip;

            List<Pawn> vipList = new List<Pawn> { vip };

            // ---------- 3. 各类信号 ----------
            string inSignalRecruited = QuestGenUtility.HardcodedSignalWithQuestID("vip.Recruited");
            string inSignalArrested = QuestGenUtility.HardcodedSignalWithQuestID("vip.Arrested");
            string inSignalDestroyed = QuestGenUtility.HardcodedSignalWithQuestID("vip.Destroyed");
            string inSignalKidnapped = QuestGenUtility.HardcodedSignalWithQuestID("vip.Kidnapped");
            string inSignalLeftMap = QuestGenUtility.HardcodedSignalWithQuestID("vip.LeftMap");
            string inSignalLeftBehind = QuestGenUtility.HardcodedSignalWithQuestID("vip.LeftBehind");
            string inSignalBanished = QuestGenUtility.HardcodedSignalWithQuestID("vip.Banished");

            // ---------- 4. 贵宾入场：揭示派系 + 迷你派系关系 + 边缘走入 ----------
            quest.SetFactionHidden(visitorFaction, false, null);
            quest.ExtraFaction(visitorFaction, vipList, ExtraFactionType.MiniFaction, false,
                new List<string> { inSignalRecruited, inSignalDestroyed, inSignalKidnapped });
            quest.PawnsArrive(vipList, null, map.Parent, PawnsArrivalModeDefOf.EdgeWalkIn, false, null,
                "QING_QuestProtectVIP_ArriveLabel".Translate(),
                "QING_QuestProtectVIP_ArriveText".Translate(vip.Named("PAWN"), map.Parent.Named("MAP")),
                null, null, false, false, true);
            quest.SetAllApparelLocked(vipList, null);

            // 暂住天数（到期后进行加入判定）；提前算好，供「驻留 Lord」与「离开判定」共用
            int stayTicks = MPSafeRandom.RangeInclusive(stayDays.min, stayDays.max, null, "ProtectVIP_Stay") * 60000;

            // ---------- 4.5 给贵宾挂「访客驻留 Lord」 ----------
            // 关键修复：非玩家阵营、且没有任何 LordJob 的 pawn，会被原版 Humanlike 思维树的
            // 兜底分支（ThinkNode_ConditionalColonist 取反 → JobGiver_ExitMapBest）判定为
            // 「无职务、无归属」而立刻掉头离图。原版访客事件（IncidentWorker_VisitorGroup）
            // 正是靠 LordJob_VisitColony 让访客留在殖民地，此处沿用同一机制。
            // durationTicks 设为 stayTicks + 1 天，保证我方离开判定先于 lord 自然离图触发。
            quest.AddPart(new QuestPart_VisitColony
            {
                inSignal = slate.Get<string>("inSignal", null, false), // 与 PawnsArrive 同一「任务开始」信号
                mapParent = map.Parent,
                faction = visitorFaction,
                pawns = vipList,
                durationTicks = stayTicks + 60000
            });

            // ---------- 5. 贵宾交互探测部件（离图/死亡/被逮捕等触发信号） ----------
            QuestPart_RefugeeInteractions interactions = CreateRefugeeInteractions(quest, vip, vipList, visitorFaction, map, slate,
                inSignalRecruited, inSignalArrested, inSignalDestroyed, inSignalKidnapped,
                inSignalLeftMap, inSignalLeftBehind, inSignalBanished);
            quest.AddPart(interactions);

            // 失败线：贵宾死亡/被绑架/被逮捕/被流放
            quest.End(QuestEndOutcome.Fail, 0, null, interactions.outSignalLast_Destroyed, QuestPart.SignalListenMode.OngoingOnly, true, false);
            quest.End(QuestEndOutcome.Fail, 0, null, interactions.outSignalLast_Kidnapped, QuestPart.SignalListenMode.OngoingOnly, true, false);
            quest.End(QuestEndOutcome.Fail, 0, null, interactions.outSignalLast_Arrested, QuestPart.SignalListenMode.OngoingOnly, false, false);
            quest.End(QuestEndOutcome.Fail, 0, null, interactions.outSignalLast_Banished, QuestPart.SignalListenMode.OngoingOnly, false, false);

            // ---------- 6. 波次敌袭（从队伍池随机抽取 waveCount 波，互不相同） ----------
            string allWavesDefeatedSignal = RegisterWaves(quest, slate, map, enemy, visitorFaction, vip);

            // ---------- 7. 结算：暂住到期 或 两波敌人全部被击溃（二者任一先到即结算） ----------
            RegisterDeparture(quest, map, vip, interactions, stayTicks, allWavesDefeatedSignal);

            // ---------- 8. 写入 slate 供任务描述/名称规则引用 ----------
            slate.Set("vip", vip);
            slate.Set("enemyFaction", enemy);
            slate.Set("map", map);
        }

        /// <summary>
        /// 创建贵宾所属的临时中立派系（复用原版难民派系模板，避免额外 Def）。
        /// 与所有非永久敌对派系建立中立关系，随后加入派系管理器并标记为临时派系。
        /// </summary>
        private Faction CreateVisitorFaction()
        {
            FactionDef def = FactionDefOf.OutlanderRefugee;

            // 与所有「不永久敌对该派系」的现存派系建立中立关系
            List<FactionRelation> relations = new List<FactionRelation>();
            foreach (Faction other in Find.FactionManager.AllFactionsListForReading)
            {
                if (other.def != null && !other.def.PermanentlyHostileTo(def))
                {
                    relations.Add(new FactionRelation
                    {
                        other = other,
                        kind = FactionRelationKind.Neutral
                    });
                }
            }

            FactionGeneratorParms parms = new FactionGeneratorParms(def, default(IdeoGenerationParms), new bool?(true));
            if (ModsConfig.IdeologyActive)
            {
                // 与矿帮/乞丐等原版临时派系一致：偏向慈善相关的文化设定
                List<PreceptDef> precepts = DefDatabase<PreceptDef>.AllDefs
                    .Where(p => p.proselytizes || p.approvesOfCharity)
                    .ToList();
                parms.ideoGenerationParms = new IdeoGenerationParms(def, false, precepts, null, null,
                    false, false, false, false, "", null, null, false, "", false);
            }

            Faction faction = FactionGenerator.NewGeneratedFactionWithRelations(parms, relations);
            if (faction == null)
            {
                return null;
            }
            faction.temporary = true;
            Find.FactionManager.Add(faction);
            return faction;
        }

        /// <summary>
        /// 构建贵宾交互探测部件，覆盖死亡/逮捕/手术/精神仪式/招募/绑架/离图等分支信号。
        /// 仅需 outSignalLast_* 与少量 outSignal*_* 参与任务成败判定与谢礼空投。
        /// </summary>
        private QuestPart_RefugeeInteractions CreateRefugeeInteractions(Quest quest, Pawn vip, List<Pawn> vipList,
            Faction faction, Map map, Slate slate,
            string inRecruited, string inArrested, string inDestroyed, string inKidnapped,
            string inLeftMap, string inLeftBehind, string inBanished)
        {
            QuestPart_RefugeeInteractions part = new QuestPart_RefugeeInteractions();
            part.inSignalEnable = slate.Get<string>("inSignal", null, false);
            part.inSignalDestroyed = inDestroyed;
            part.inSignalArrested = inArrested;
            part.inSignalSurgeryViolation = QuestGenUtility.HardcodedSignalWithQuestID("vip.SurgeryViolation");
            part.inSignalPsychicRitualTarget = QuestGenUtility.HardcodedSignalWithQuestID("vip.PsychicRitualTarget");
            part.inSignalKidnapped = inKidnapped;
            part.inSignalRecruited = inRecruited;
            part.inSignalAssaultColony = QuestGen.GenerateNewSignal("VIP_AssaultColony", true);
            part.inSignalLeftMap = inLeftMap;
            part.inSignalLeftBehind = inLeftBehind;
            part.inSignalBanished = inBanished;

            // 复现原版全部输出信号，避免部件内部发信号时命中 null
            part.outSignalDestroyed_AssaultColony = QuestGen.GenerateNewSignal("VIP_Destroyed_AssaultColony", true);
            part.outSignalDestroyed_LeaveColony = QuestGen.GenerateNewSignal("VIP_Destroyed_LeaveColony", true);
            part.outSignalDestroyed_BadThought = QuestGen.GenerateNewSignal("VIP_Destroyed_BadThought", true);
            part.outSignalArrested_AssaultColony = QuestGen.GenerateNewSignal("VIP_Arrested_AssaultColony", true);
            part.outSignalArrested_LeaveColony = QuestGen.GenerateNewSignal("VIP_Arrested_LeaveColony", true);
            part.outSignalArrested_BadThought = QuestGen.GenerateNewSignal("VIP_Arrested_BadThought", true);
            part.outSignalLeftBehind_LeaveColony = QuestGen.GenerateNewSignal("VIP_LeftBehind_LeaveColony", true);
            part.outSignalLeftBehind_BadThought = QuestGen.GenerateNewSignal("VIP_LeftBehind_BadThought", true);
            part.outSignalSurgeryViolation_AssaultColony = QuestGen.GenerateNewSignal("VIP_SurgeryViolation_AssaultColony", true);
            part.outSignalSurgeryViolation_LeaveColony = QuestGen.GenerateNewSignal("VIP_SurgeryViolation_LeaveColony", true);
            part.outSignalSurgeryViolation_BadThought = QuestGen.GenerateNewSignal("VIP_SurgeryViolation_BadThought", true);
            part.outSignalPsychicRitualTarget_AssaultColony = QuestGen.GenerateNewSignal("VIP_PsychicRitualTarget_AssaultColony", true);
            part.outSignalPsychicRitualTarget_LeaveColony = QuestGen.GenerateNewSignal("VIP_PsychicRitualTarget_LeaveColony", true);
            part.outSignalPsychicRitualTarget_BadThought = QuestGen.GenerateNewSignal("VIP_PsychicRitualTarget_BadThought", true);
            part.outSignalLast_Destroyed = QuestGen.GenerateNewSignal("LastVIP_Destroyed", true);
            part.outSignalLast_Arrested = QuestGen.GenerateNewSignal("LastVIP_Arrested", true);
            part.outSignalLast_Kidnapped = QuestGen.GenerateNewSignal("LastVIP_Kidnapped", true);
            part.outSignalLast_Recruited = QuestGen.GenerateNewSignal("LastVIP_Recruited", true);
            part.outSignalLast_LeftMapAllHealthy = QuestGen.GenerateNewSignal("LastVIP_LeftMapAllHealthy", true);
            part.outSignalLast_LeftMapAllNotHealthy = QuestGen.GenerateNewSignal("LastVIP_LeftMapAllNotHealthy", true);
            part.outSignalLast_Banished = QuestGen.GenerateNewSignal("LastVIP_Banished", true);
            part.outSignalLast_LeftBehind = QuestGen.GenerateNewSignal("LastVIP_LeftBehind", true);

            part.pawns.Add(vip);
            part.faction = faction;
            part.mapParent = map.Parent;
            part.signalListenMode = QuestPart.SignalListenMode.Always;
            return part;
        }

        /// <summary>
        /// 从 waveTeams 池中随机抽取「互不相同」的若干队伍。
        /// 抽取数量 = waveCount，并会被限制在 1 ~ 池内有效队伍数之间；
        /// 随机走 MPSafeRandom（context 带 index），保证联机同步且各次抽取不退化。
        /// </summary>
        private List<QING_GuardTeamDef> SelectWaveTeams(int count)
        {
            List<QING_GuardTeamDef> pool = waveTeams == null
                ? new List<QING_GuardTeamDef>()
                : waveTeams.Where(t => t != null).ToList();
            List<QING_GuardTeamDef> result = new List<QING_GuardTeamDef>();

            if (pool.Count == 0)
            {
                return result;
            }

            // 数量钳制：至少 1 波，至多不超过池内队伍数
            if (count < 1)
            {
                count = 1;
            }
            if (count > pool.Count)
            {
                count = pool.Count;
            }

            // 逐次抽走一个元素，保证抽取结果互不相同
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                int idx = MPSafeRandom.Range(0, pool.Count, null, "ProtectVIP_WaveSelect", i);
                result.Add(pool[idx]);
                pool.RemoveAt(idx);
            }
            return result;
        }

        /// <summary>
        /// 注册波次敌袭（从队伍池随机抽取 waveCount 波，互不相同）。
        /// 第 1 波在「任务开始 + 首波延迟」后触发，之后每波在上波完成信号 + 间隔后触发。
        /// 每波生成敌人在生成期完成（含特性与武器施加），运行时由 PawnsArrive 到达并由
        /// raidStrategy 建立对应进攻 Lord。
        ///
        /// 返回值：当所有已注册波次全部被击溃时触发的「全灭信号」；无有效波次时返回 null。
        /// </summary>
        private string RegisterWaves(Quest quest, Slate slate, Map map, Faction enemy, Faction visitor, Pawn vip)
        {
            // 从池中随机抽取本局实际出场的队伍
            List<QING_GuardTeamDef> selectedTeams = SelectWaveTeams(waveCount);
            if (selectedTeams.NullOrEmpty())
            {
                return null;
            }

            float basePoints = slate.Get<float>("points", 0f, false);
            if (basePoints <= 0f)
            {
                basePoints = 350f;
            }
            // 应用任务整体强度倍率，把本任务提升到 4 星以上（XML 可配）
            float multiplier = pointMultiplier > 0f ? pointMultiplier : 1f;
            basePoints *= multiplier;

            // 生成期收集每波预览（兵种构成 + 到达方式），循环结束后写入任务描述规则
            List<string> waveDescriptions = new List<string>();
            // 各波的「击溃信号」，用于后续 PassAll 汇总为「全灭信号」
            List<string> defeatedSignals = new List<string>();

            string previousComplete = null;
            for (int i = 0; i < selectedTeams.Count; i++)
            {
                QING_GuardTeamDef team = selectedTeams[i];
                int waveIndex = i;
                IntRange delayRange = (i == 0) ? firstWaveDelayDays : waveIntervalDays;
                int delayTicks = MPSafeRandom.RangeInclusive(delayRange.min, delayRange.max, null, "ProtectVIP_WaveDelay", waveIndex) * 60000;
                string completeSignal = QuestGen.GenerateNewSignal("ProtectVIP_WaveComplete" + waveIndex, true);
                string defeatedSignal = QuestGen.GenerateNewSignal("ProtectVIP_WaveDefeated" + waveIndex, true);
                defeatedSignals.Add(defeatedSignal);

                // 首波延迟写入 slate，供任务描述中的「追兵将在 X 后抵达」引用
                if (i == 0)
                {
                    slate.Set("firstWaveDelayTicks", delayTicks);
                }

                quest.Delay(delayTicks,
                    // inner 在生成期执行，内部以 null 注册的部件自动绑定到本延时完成信号
                    delegate
                    {
                        List<Pawn> wavePawns = GenerateWavePawns(quest, team, enemy, map, basePoints, waveIndex);

                        // 无论本波是否生成了敌人，都登记「击溃检测」：
                        // 空列表会在启用后的第一个 tick 立即判定为已击溃，
                        // 从而不阻塞「所有波次被击溃 → 提前结算」的汇总信号。
                        quest.AddPart(new QuestPart_PawnsAllGone
                        {
                            inSignalEnable = completeSignal,
                            pawns = wavePawns ?? new List<Pawn>(),
                            outSignalsCompleted = new List<string> { defeatedSignal },
                            signalListenMode = QuestPart.SignalListenMode.OngoingOnly
                        });

                        if (wavePawns.NullOrEmpty())
                        {
                            LogUtil.Warning($"[QING贵宾任务] 第 {waveIndex + 1} 波未生成任何敌人，跳过该波的抵达与建 Lord。");
                            return;
                        }

                        // 到达方式可配：中心空投 / 边缘空投 / 走入等，均由原版到达方式 worker 处理
                        PawnsArrivalModeDef arrival = team.arrivalMode ?? PawnsArrivalModeDefOf.EdgeWalkIn;
                        // sendStandardLetter 传 false：原版 PawnsArrive 的标准信会调用 GenLabel.ThingsLabel，
                        // 其按市场价值排序时会触发 QuestUtility.GetWorkDisabledQuestPart 的空引用异常；
                        // 本任务改由 QuestPart_MakeRaidLord 自行发送「红色威胁信」（LetterDefOf.ThreatBig）。
                        quest.PawnsArrive(wavePawns, null, map.Parent, arrival, false, null,
                            null, null, null, null, false, false, false);

                        // 建 Lord 与发送威胁信均由该部件在「本波完成信号」触发时完成；
                        // raidStrategy 决定冲锋/破墙/工兵等，留空则回退普通冲锋
                        quest.AddPart(new QuestPart_MakeRaidLord
                        {
                            inSignal = completeSignal,
                            mapParent = map.Parent,
                            faction = enemy,
                            vip = vip,
                            pawns = wavePawns,
                            raidStrategy = team.raidStrategy,
                            arrivalMode = arrival,
                            groupKind = team.pawnGroupKind ?? PawnGroupKindDefOf.Combat,
                            points = basePoints * team.pointsFactor,
                            quest = quest,
                            signalListenMode = QuestPart.SignalListenMode.OngoingOnly
                        });

                        // 记录本波预览，供任务描述中的 [QING_guardPreview] 引用
                        waveDescriptions.Add(BuildWavePreviewLine(wavePawns, arrival, enemy));
                    },
                    previousComplete, null, completeSignal, false, null, null, false, null, null,
                    "ProtectVIP_WaveDelay", false, QuestPart.SignalListenMode.OngoingOnly, false);

                // 下一波的启用信号 = 本波完成信号（形成串联链）
                previousComplete = completeSignal;
            }

            // 汇总「敌人规模预览」并作为任务描述规则注入（对齐原版 QuestNode_Raid 的做法）
            StringBuilder previewSb = new StringBuilder();
            if (waveDescriptions.Count > 0)
            {
                previewSb.Append("QING_QuestProtectVIP_PreviewWavesHeader".Translate(waveDescriptions.Count));
                for (int i = 0; i < waveDescriptions.Count; i++)
                {
                    previewSb.Append("\n\n");
                    previewSb.Append("QING_QuestProtectVIP_PreviewWaveLabel".Translate(i + 1));
                    previewSb.Append("\n");
                    previewSb.Append(waveDescriptions[i]);
                }
            }
            QuestGen.AddQuestDescriptionRules(new List<Rule>
            {
                new Rule_String("QING_guardPreview", previewSb.ToString())
            });

            // 汇总：所有已注册波次全部收到「击溃信号」后，发出「全灭信号」
            // （QuestPart_PassAll：需集齐全部 inSignals 才触发，且只会触发一次）
            if (defeatedSignals.Count == 0)
            {
                return null;
            }
            string allWavesDefeatedSignal = QuestGen.GenerateNewSignal("ProtectVIP_AllWavesDefeated", true);
            quest.AddPart(new QuestPart_PassAll
            {
                inSignals = defeatedSignals,
                outSignal = allWavesDefeatedSignal,
                signalListenMode = QuestPart.SignalListenMode.OngoingOnly
            });
            return allWavesDefeatedSignal;
        }

        /// <summary>
        /// 构建单波敌人的预览文本：兵种构成（含数量）+ 到达方式说明。
        /// 与任务描述规则中的 [QING_guardPreview] 配合使用，
        /// 兵种与到达方式文案均复用原版本地化数据。
        /// </summary>
        private string BuildWavePreviewLine(List<Pawn> wavePawns, PawnsArrivalModeDef arrival, Faction enemy)
        {
            string kindsLine = PawnUtility.PawnKindsToLineList(
                wavePawns.Select(p => p.kindDef), "  - ", ColoredText.ThreatColor);
            string arrivalLine = arrival.textWillArrive.Formatted(enemy);
            return kindsLine + "\n" + arrivalLine;
        }

        /// <summary>
        /// 生成一波敌人（生成期执行）：
        /// · forcedKind 有值时：围绕 forcedKind 生成 forcedCount 名敌人；
        /// · 否则：按 faction 的兵种组（pawnGroupKind，默认 Combat）按点数生成。
        /// 生成后统一施加配置的强制特性与武器。
        /// </summary>
        private List<Pawn> GenerateWavePawns(Quest quest, QING_GuardTeamDef team, Faction enemy, Map map, float basePoints, int waveIndex)
        {
            List<Pawn> result = new List<Pawn>();

            if (team.forcedKind != null)
            {
                int count = MPSafeRandom.RangeInclusive(team.forcedCount.min, team.forcedCount.max, null, "ProtectVIP_WaveCount", waveIndex);
                for (int n = 0; n < count; n++)
                {
                    Pawn p = quest.GeneratePawn(team.forcedKind, enemy, true, null, 0f, true, null, 0f, 0f, false, true, DevelopmentalStage.Adult, true);
                    if (p != null)
                    {
                        result.Add(p);
                    }
                }
            }
            else
            {
                PawnGroupMakerParms parms = new PawnGroupMakerParms
                {
                    groupKind = team.pawnGroupKind ?? PawnGroupKindDefOf.Combat,
                    faction = enemy,
                    tile = map.Tile,
                    points = basePoints * team.pointsFactor,
                    generateFightersOnly = true
                    // 【刻意不传 raidStrategy】
                    // 原版 PawnGroupKindWorker_Normal 一旦收到 raidStrategy，就会把
                    // raidStrategy.Worker.CanUsePawn 当作「生成后校验器」塞进 PawnGenerationRequest；
                    // 而工兵等策略的 CanUsePawn 要求首个兵种必须是「好工兵」，否则同一兵种会被
                    // PawnGenerator 重试 120 次，刷出「Could not generate a pawn after 70/100 tries」错误。
                    // 本任务的袭击方式由 QuestPart_MakeRaidLord 在运行时调用
                    // raidStrategy.Worker.MakeLords 施加，生成阶段无需再做策略过滤，故此处留空。
                };
                foreach (Pawn p in PawnGroupMakerUtility.GeneratePawns(parms, true))
                {
                    if (p == null)
                    {
                        continue;
                    }
                    // 兵种组生成的 Pawn 尚未登记为世界 Pawn，需手动登记以免被回收
                    Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Decide);
                    result.Add(p);
                }
            }

            // 施加特性与武器
            string context = "ProtectVIP_Wave" + waveIndex;
            foreach (Pawn p in result)
            {
                QuestTraitGrantUtility.ApplyForcedTraits(p, team.forcedTraits, team.traitApplyMode, team.randomSubsetChance, context);
                if (team.forcedWeapon != null && p.equipment != null)
                {
                    // 指定武器时替换掉原有主武器，确保「全员持同一武器」的配置真正生效
                    if (p.equipment.Primary != null)
                    {
                        p.equipment.DestroyEquipment(p.equipment.Primary);
                    }
                    p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(team.forcedWeapon));
                }
            }
            return result;
        }

        /// <summary>
        /// 注册结算分支（加入 / 离开），含两个触发源：
        ///   触发源一：暂住到期（stayTicks 计时器，纯延时，不再内嵌分支）；
        ///   触发源二：所有波次敌人全部被击溃（allWavesDefeatedSignal，可能为 null）。
        /// 二者任一先到即执行「加入 / 离开」分支——
        ///   · 加入：转为玩家阵营 + 成功信 + 任务成功；
        ///   · 拒绝：致谢信 + 离开地图，离图后空投谢礼，并在谢礼空投后结算为成功。
        /// joinChance 在生成期掷出并烘焙，两条触发源共用同一结果；
        /// 首次结算后任务转入 Ended，第二次信号因部件为 OngoingOnly 而被自动忽略，不会重复结算。
        /// </summary>
        private void RegisterDeparture(Quest quest, Map map, Pawn vip, QuestPart_RefugeeInteractions interactions,
            int stayTicks, string allWavesDefeatedSignal)
        {
            // 触发源一：暂住到期。纯计时器（inner 传 null），完成时发出 stayCompleteSignal
            string stayCompleteSignal = QuestGen.GenerateNewSignal("ProtectVIP_StayComplete", true);
            quest.Delay(stayTicks, null, null, null, stayCompleteSignal, false, null, null, false,
                "QING_QuestProtectVIP_Delay".Translate(), "QING_QuestProtectVIP_DelayTip".Translate(),
                "ProtectVIP_Stay", false, QuestPart.SignalListenMode.OngoingOnly, false);

            // 汇合触发源：SignalPassAny（或门）——任一信号命中即执行下方分支
            List<string> triggers = new List<string> { stayCompleteSignal };
            if (!allWavesDefeatedSignal.NullOrEmpty())
            {
                triggers.Add(allWavesDefeatedSignal);
            }

            quest.SignalPassAny(
                delegate
                {
                    if (MPSafeRandom.Chance(joinChance, vip, "ProtectVIP_Join"))
                    {
                        // 加入玩家阵营
                        quest.JoinPlayer(map.Parent, Gen.YieldSingle(vip), true, false, null);
                        quest.Letter(LetterDefOf.PositiveEvent, null, null, null, null, false,
                            QuestPart.SignalListenMode.OngoingOnly, null, false,
                            "QING_QuestProtectVIP_JoinedText".Translate(vip.Named("PAWN")), null,
                            "QING_QuestProtectVIP_JoinedLabel".Translate(), null, null);
                        quest.End(QuestEndOutcome.Success, 0, null, null, QuestPart.SignalListenMode.OngoingOnly, true, false);
                    }
                    else
                    {
                        // 致谢并离开
                        quest.Letter(LetterDefOf.PositiveEvent, null, null, null, null, false,
                            QuestPart.SignalListenMode.OngoingOnly, null, false,
                            "QING_QuestProtectVIP_ThanksText".Translate(vip.Named("PAWN")), null,
                            "QING_QuestProtectVIP_ThanksLabel".Translate(), null, null);
                        quest.Leave(Gen.YieldSingle(vip), null, false, false, null, true);

                        // 贵宾离图后空投谢礼（显式绑定到 LeftMapAllHealthy 信号）
                        if (rewardThingDef != null && rewardCount > 0)
                        {
                            quest.SignalPass(delegate
                            {
                                Thing reward = ThingMaker.MakeThing(rewardThingDef);
                                reward.stackCount = rewardCount;
                                quest.DropPods(map.Parent, new List<Thing> { reward },
                                    "QING_QuestProtectVIP_RewardLabel".Translate(), null,
                                    "QING_QuestProtectVIP_RewardText".Translate(), null,
                                    new bool?(true), false, false, false, null, null,
                                    QuestPart.SignalListenMode.OngoingOnly, null, false, false, false, false,
                                    Faction.OfPlayer);
                            }, interactions.outSignalLast_LeftMapAllHealthy, null);
                        }

                        // 【方案 A】离开分支补结算：贵宾真正离图（LeftMapAllHealthy，谢礼已空投）后
                        // 任务成功结束。修复此前「贵宾拒绝加入后任务永不结算、长期挂在任务栏」的问题，
                        // 也让「两波被击溃 → 提前结算」在拒绝分支同样可见。
                        // 该结算部件与谢礼部件同绑 LeftMapAllHealthy；谢礼的 SignalPass 先注册，
                        // 故同一信号内先空投谢礼、后结算任务。
                        quest.End(QuestEndOutcome.Success, 0, null, interactions.outSignalLast_LeftMapAllHealthy,
                            QuestPart.SignalListenMode.OngoingOnly, true, false);
                    }
                },
                triggers, null);
        }
    }
}
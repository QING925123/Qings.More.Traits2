using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「保护贵宾」任务的运行期波次生成器 —— 只在追兵真正来袭的那一刻才生成 Pawn。
    ///
    /// 【为什么需要它】
    /// 原实现把「生成敌人」写在 QuestGen_Delay.Delay 的 inner 委托里，而 1.7 的
    /// QuestGenUtility.RunInner 会把这个 inner 在【任务生成期】同步执行 —— 任务卡一出现在
    /// 任务栏，所有波次的敌人就已经全部生成并 PassToWorld 成世界 Pawn，白占玩家的 CPU 与存档。
    /// 本部件把「生成 → 到达 → 建 Lord → 启用击溃检测」整体后移到该波完成信号
    /// （真正的来袭时刻）到来时执行，生成期只剩一个空壳部件。
    ///
    /// 【为什么不用 quest.GeneratePawn】
    /// Quest.GeneratePawn 内部会调用 QuestGen.AddToGeneratedPawns，而后者在
    /// QuestGen.working == false 时直接
    /// Log.Error("Tried to add a pawn to generated pawns while not resolving any quest.")。
    /// 任务生成完毕后 QuestGen 早已结束工作，所以运行期必须自己走
    /// PawnGenerator.GeneratePawn + Find.WorldPawns.PassToWorld，否则每次来袭都会刷红字。
    ///
    /// 【信号设计（重要）】
    /// 本部件挂在该波的 completeSignal 上；生成完成后用一个独立 tag（inSignal + ".Arrive"）
    /// 手动通知新注册的三个部件，而不复用 completeSignal —— 因为
    /// Quest.Notify_SignalReceived 是 for (i &lt; parts.Count) 遍历、Count 动态重算，
    /// 遍历中追加的同 tag 部件会在同一轮被二次触发（到达会被执行两遍）。
    ///
    /// 【public 的原因】
    /// QuestPart 子类由 Scribe 反序列化（Activator.CreateInstance 默认只找 public 构造），
    /// 故与项目内 QuestPart_MakeRaidLord / QuestPart_PawnsAllGone 一样保持 public。
    ///
    /// 【旧存档兼容】
    /// 本类只在新生成的任务里被注册。旧存档中已生成的世界 Pawn 与已注册的
    /// QuestPart_PawnsArrive / QuestPart_MakeRaidLord 继续按原逻辑工作，互不影响。
    /// </summary>
    public class QuestPart_ProtectVIPWaveSpawner : QuestPartActivable
    {
        /// <summary>
        /// 触发本波生成的完成信号（带 questId 前缀的完整 tag，由 QuestGen.GenerateNewSignal 产出）。
        /// </summary>
        public string inSignal;

        /// <summary>
        /// 目标地图所属的地图父对象。
        /// 运行时再解析为 Map（与 QuestPart_PawnsArrive / QuestPart_MakeRaidLord 一致），
        /// 相比直接存 Map 引用更能应对地图移除 / 重定向。
        /// </summary>
        public MapParent mapParent;

        /// <summary>袭击方派系。</summary>
        public Faction faction;

        /// <summary>贵宾引用（仅用于威胁信中的 {PAWN} 文案）。</summary>
        public Pawn vip;

        /// <summary>本波队伍配置（组队方式 / 强制兵种 / 特性 / 武器 / 到达方式 / 袭击策略）。</summary>
        public QING_GuardTeamDef team;

        /// <summary>任务基准点数（已乘任务整体强度倍率，未乘本队 pointsFactor）。</summary>
        public float basePoints;

        /// <summary>波次序号（0 起），仅用于随机上下文与日志定位。</summary>
        public int waveIndex;

        /// <summary>
        /// forcedKind 分支的人数。在生成期定下并存入，预览与实际生成共用同一个值，
        /// 保证任务描述里写的人数＝真正来袭的人数。
        /// </summary>
        public int forcedCount;

        /// <summary>本波击溃信号（生成后交给 QuestPart_PawnsAllGone 发出，再汇总给 PassAll）。</summary>
        public string defeatedSignal;

        /// <summary>是否已经生成过（防止同一信号重复触发 / 读档后重复生成）。</summary>
        public bool spawned;

        /// <summary>
        /// 信号回调：只有本波完成信号到来时才真正生成敌人。
        /// 基类的 inSignalEnable 不参与（此部件不需要 Enable/Disable 生命周期）。
        /// </summary>
        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
            {
                return;
            }

            SpawnWaveNow();
        }

        /// <summary>
        /// 生成一波敌人并立刻完成「到达 → 建 Lord → 启用击溃检测」。
        /// 全程在同一个 tick 内同步完成，因此不存在「生成后、到达前被存档」的中间状态。
        /// </summary>
        private void SpawnWaveNow()
        {
            if (spawned)
            {
                return;
            }
            spawned = true;

            if (quest == null)
            {
                LogUtil.Warning($"[QING贵宾任务] 第 {waveIndex + 1} 波生成器缺少任务引用，跳过。");
                return;
            }

            if (team == null || faction == null)
            {
                LogUtil.Warning($"[QING贵宾任务] 第 {waveIndex + 1} 波队伍配置或派系缺失，跳过该波。");
                SendDefeatedSignal();
                return;
            }

            // 目标地图已不可用（玩家弃基地、地图被移除等）：不生成，直接补发击溃信号，
            // 避免「该波永远等不到」把「全波次击溃 → 提前结算」卡死。
            Map map = mapParent?.Map;
            if (map == null)
            {
                LogUtil.Warning($"[QING贵宾任务] 第 {waveIndex + 1} 波到来时目标地图已不可用，跳过该波。");
                SendDefeatedSignal();
                return;
            }

            List<Pawn> wavePawns;
            try
            {
                wavePawns = GenerateWavePawnsNow(map);
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING贵宾任务] 第 {waveIndex + 1} 波生成异常: {ex}");
                wavePawns = null;
            }

            if (wavePawns.NullOrEmpty())
            {
                LogUtil.Warning($"[QING贵宾任务] 第 {waveIndex + 1} 波未生成任何敌人，跳过该波的抵达与建 Lord。");
                SendDefeatedSignal();
                return;
            }

            // 到达方式可配：中心空投 / 边缘空投 / 走入等，均由原版到达方式 worker 处理
            PawnsArrivalModeDef arrival = team.arrivalMode ?? PawnsArrivalModeDefOf.EdgeWalkIn;

            // 独立信号：既不复用 completeSignal（避免 Quest 遍历中二次触发），
            // 也不会被其它部件误匹配（带 questId 前缀 + ".Arrive" 后缀）。
            string arriveSignal = inSignal + ".Arrive";
            Signal arrive = new Signal(arriveSignal, false);

            // ① 到达：直接复用原版 QuestPart_PawnsArrive，它负责
            //    spawnCenter 解析、到达方式不可用时的随机回退、地图重定向。
            //    sendStandardLetter = false：原版标准信会走 GenLabel.ThingsLabel，
            //    其按市场价值排序时会触发 QuestUtility.GetWorkDisabledQuestPart 的空引用异常；
            //    本任务改由 QuestPart_MakeRaidLord 自行发送红色威胁信。
            QuestPart_PawnsArrive arrivePart = new QuestPart_PawnsArrive
            {
                inSignal = arriveSignal,
                mapParent = mapParent,
                arrivalMode = arrival,
                sendStandardLetter = false,
                signalListenMode = QuestPart.SignalListenMode.OngoingOnly
            };
            arrivePart.pawns.AddRange(wavePawns);
            quest.AddPart(arrivePart);
            arrivePart.Notify_QuestSignalReceived(arrive);

            // ② 建 Lord + 发威胁信：raidStrategy 决定冲锋 / 破墙 / 工兵，留空则回退普通冲锋
            QuestPart_MakeRaidLord lordPart = new QuestPart_MakeRaidLord
            {
                inSignal = arriveSignal,
                mapParent = mapParent,
                faction = faction,
                vip = vip,
                pawns = wavePawns,
                raidStrategy = team.raidStrategy,
                arrivalMode = arrival,
                groupKind = team.pawnGroupKind ?? PawnGroupKindDefOf.Combat,
                points = basePoints * team.pointsFactor,
                quest = quest,
                signalListenMode = QuestPart.SignalListenMode.OngoingOnly
            };
            quest.AddPart(lordPart);
            lordPart.Notify_QuestSignalReceived(arrive);

            // ③ 本波击溃检测：空列表会在启用后的第一个 tick 立即判定为已击溃
            QuestPart_PawnsAllGone gonePart = new QuestPart_PawnsAllGone
            {
                inSignalEnable = arriveSignal,
                pawns = wavePawns,
                outSignalsCompleted = defeatedSignal.NullOrEmpty()
                    ? new List<string>()
                    : new List<string> { defeatedSignal },
                signalListenMode = QuestPart.SignalListenMode.OngoingOnly
            };
            quest.AddPart(gonePart);
            gonePart.Notify_QuestSignalReceived(arrive);

            // ④ 兜底：若到达阶段失败（找不到任何合法到达方式等），这批 Pawn 会留在世界表里
            //    空转（既不在地图上、又不会被回收），这里主动清理，避免留下孤儿。
            if (!wavePawns.Any(p => p != null && p.Spawned))
            {
                LogUtil.Warning($"[QING贵宾任务] 第 {waveIndex + 1} 波抵达失败，清理本波 {wavePawns.Count} 名敌人。");
                CleanupOrphans(wavePawns);
            }
        }

        /// <summary>
        /// 生成一波敌人（运行期执行）：
        /// · forcedKind 有值时：按生成期定下的 forcedCount 生成同名兵种；
        /// · 否则：按 faction 的兵种组（pawnGroupKind，默认 Combat）按点数生成。
        /// 生成后统一施加配置的强制特性与武器。
        /// </summary>
        private List<Pawn> GenerateWavePawnsNow(Map map)
        {
            List<Pawn> result = new List<Pawn>();

            if (team.forcedKind != null)
            {
                int count = forcedCount > 0 ? forcedCount : 1;
                for (int n = 0; n < count; n++)
                {
                    Pawn p = GenerateForcedPawn(team.forcedKind);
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
                    faction = faction,
                    tile = map.Tile,
                    points = basePoints * team.pointsFactor,
                    generateFightersOnly = true
                    // 【刻意不传 raidStrategy】
                    // 原版 PawnGroupKindWorker_Normal 一旦收到 raidStrategy，就会把
                    // raidStrategy.Worker.CanUsePawn 当作「生成后校验器」塞进 PawnGenerationRequest；
                    // 而工兵等策略的 CanUsePawn 要求首个兵种必须是「好工兵」，否则同一兵种会被
                    // PawnGenerator 重试 120 次，刷出「Could not generate a pawn after 70/100 tries」错误。
                    // 本任务的袭击方式由 QuestPart_MakeRaidLord 在到达后调用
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

            // 施加特性与武器（与原生成期实现完全一致）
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
        /// 按强制兵种生成单个 Pawn（运行期等价于原 quest.GeneratePawn 的参数）。
        /// 生成后立即登记为世界 Pawn，入图时由 Spawn 自动移出世界表。
        /// </summary>
        private Pawn GenerateForcedPawn(PawnKindDef kind)
        {
            try
            {
                PawnGenerationRequest request = new PawnGenerationRequest(
                    kind,
                    faction,
                    PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true,
                    allowDead: false,
                    allowDowned: false,
                    canGeneratePawnRelations: true,
                    mustBeCapableOfViolence: true,
                    allowPregnant: true,
                    allowAddictions: true,
                    developmentalStages: DevelopmentalStage.Adult);

                Pawn p = PawnGenerator.GeneratePawn(request);
                if (p != null)
                {
                    Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Decide);
                }
                return p;
            }
            catch (Exception ex)
            {
                LogUtil.Error($"[QING贵宾任务] 第 {waveIndex + 1} 波生成 {kind?.defName} 失败: {ex}");
                return null;
            }
        }

        /// <summary>
        /// 本波未能生成敌人时，直接补发击溃信号，保证 PassAll 汇总不会永远缺这一票。
        /// </summary>
        private void SendDefeatedSignal()
        {
            if (defeatedSignal.NullOrEmpty())
            {
                return;
            }
            Find.SignalManager.SendSignal(new Signal(defeatedSignal, false));
        }

        /// <summary>
        /// 清除「已生成但没能入图」的孤儿 Pawn，防止它们在世界表里长期空转。
        /// </summary>
        private static void CleanupOrphans(List<Pawn> pawns)
        {
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Destroyed || p.Spawned)
                {
                    continue;
                }
                Find.WorldPawns.RemovePawn(p);
                p.Destroy(DestroyMode.Vanish);
            }
        }

        /// <summary>
        /// 存档/读档序列化。任务可能挂单数日才来袭，期间一旦「存档 → 读档」，
        /// 若不完整序列化，读档后字段全为 null，本波将永远无法生成。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref vip, "vip");
            Scribe_Defs.Look(ref team, "team");
            Scribe_Values.Look(ref basePoints, "basePoints", 0f);
            Scribe_Values.Look(ref waveIndex, "waveIndex", 0);
            Scribe_Values.Look(ref forcedCount, "forcedCount", 0);
            Scribe_Values.Look(ref defeatedSignal, "defeatedSignal");
            Scribe_Values.Look(ref spawned, "spawned", false);
        }
    }
}

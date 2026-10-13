using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace QING_Traits
{
    /// <summary>
    /// 按「袭击策略」为一波敌人建立进攻 Lord（运行时执行）。
    ///
    /// 执行顺序（同一信号内）：QuestPart_PawnsArrive 先完成生成/到达，
    /// 本部件随后依据 raidStrategy 调用 RaidStrategyWorker.MakeLords 建立对应 LordJob，
    /// 从而支持破墙、工兵等不同袭击方式；未配置 raidStrategy 时回退为
    /// 普通正面冲锋（LordJob_AssaultColony），与原版任务行为一致。
    ///
    /// 【必须实现 ExposeData】
    /// 任务挂单数日后才来袭，期间一旦发生「存档→读档」，若不序列化
    /// mapParent / faction / pawns 等字段，读档后这些字段会全部变为 null，
    /// 本部件将直接 return 而不建立 Lord；此时敌人命中原版 Humanlike 思维树的
    /// 兜底分支（无 Lord → JobGiver_ExitMapBest）→ 到场后立刻掉头离图。
    /// 这正是「波次敌人直接跑掉」的根因，故此处必须完整存档。
    /// </summary>
    public class QuestPart_MakeRaidLord : QuestPart
    {
        /// <summary>触发信号（通常为对应波次延时部件的完成信号）。</summary>
        public string inSignal;

        /// <summary>
        /// 目标地图所属的地图父对象。
        /// 运行时再解析为 Map（对齐原版 QuestPart_Incident 的做法），
        /// 相比直接存 Map 引用更能应对地图移除/重定向。
        /// </summary>
        public MapParent mapParent;

        /// <summary>袭击方派系。</summary>
        public Faction faction;

        /// <summary>贵宾引用（仅用于威胁信中的 {PAWN} 文案）。</summary>
        public Pawn vip;

        /// <summary>本波敌人（须与 PawnsArrive 使用同一批 Pawn）。</summary>
        public List<Pawn> pawns = new List<Pawn>();

        /// <summary>袭击策略；为空则回退普通冲锋。</summary>
        public RaidStrategyDef raidStrategy;

        /// <summary>到达方式（写入 IncidentParms 供策略判断使用）。</summary>
        public PawnsArrivalModeDef arrivalMode;

        /// <summary>兵种组类型（写入 IncidentParms）。</summary>
        public PawnGroupKindDef groupKind;

        /// <summary>本波点数（写入 IncidentParms）。</summary>
        public float points;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag != inSignal)
            {
                return;
            }
            if (faction == null || pawns.NullOrEmpty())
            {
                return;
            }

            // 运行时解析目标地图：优先取 mapParent 当前地图，其次回退到敌人实际所在地图
            Map map = mapParent?.Map;
            if (map == null)
            {
                map = pawns.FirstOrDefault(p => p != null && p.Map != null)?.Map;
            }
            if (map == null)
            {
                LogUtil.Warning("[QING贵宾任务] 波次敌人目标地图不可用，无法建立 Lord。");
                return;
            }

            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = faction,
                points = points,
                raidStrategy = raidStrategy,
                raidArrivalMode = arrivalMode,
                pawnGroupKind = groupKind,
                canTimeoutOrFlee = true,
                canSteal = true,
                canKidnap = true,
                quest = quest
            };

            // 对齐原版 IncidentWorker_Raid：到达之后立刻按策略建立 Lord。
            // 关键：中心空投时敌人仍在「下降中的空投舱」内，其 Map/Spawned 判定并不可靠，
            // 因此这里绝不能按「是否已入图」过滤——原版同样是拿着刚到达（甚至还在舱中）的
            // 士兵直接 MakeLords。旧版按 Map/Spawned 过滤会漏建 Lord，敌人随即命中原版
            // Humanlike 兜底分支（无 Lord → JobGiver_ExitMapBest）而到场即离图。
            bool madeLord = false;
            if (raidStrategy != null && raidStrategy.Worker != null)
            {
                try
                {
                    // 由原版策略 worker 建立正确的 LordJob（冲锋/破墙/工兵等）
                    raidStrategy.Worker.MakeLords(parms, pawns);
                    madeLord = true;
                }
                catch (Exception e)
                {
                    // 策略驱动失败时回退为普通冲锋，避免任务卡死
                    LogUtil.Error($"[QING贵宾任务] 按策略({raidStrategy.defName})建立 Lord 失败，回退为普通冲锋：{e}");
                }
            }
            if (!madeLord)
            {
                LordMaker.MakeNewLord(faction,
                    new LordJob_AssaultColony(faction, true, false, false, false, true, false, false),
                    map, pawns);
            }

            SendThreatLetter();
        }

        /// <summary>
        /// 发送「红色威胁信」（信封样式 = LetterDefOf.ThreatBig）。
        /// 正文刻意只使用兵种构成（PawnUtility.PawnKindsToLineList），
        /// 不调用 GenLabel.ThingsLabel，以规避其按市场价值排序时触发的
        /// QuestUtility.GetWorkDisabledQuestPart 空引用异常。
        /// </summary>
        private void SendThreatLetter()
        {
            try
            {
                List<Pawn> valid = pawns.Where(p => p != null).ToList();
                if (valid.Count == 0)
                {
                    return;
                }

                // 兵种构成行：复用原版本地化，按威胁色着色（不经过市场价值计算）
                string kindsLine = PawnUtility.PawnKindsToLineList(
                    valid.Select(p => p.kindDef), "  - ", ColoredText.ThreatColor);

                TaggedString label = "QING_QuestProtectVIP_WaveLabel".Translate();
                TaggedString text = "QING_QuestProtectVIP_WaveText".Translate(
                    faction.Named("FACTION"), vip.Named("PAWN")) + "\n\n" + kindsLine;

                Find.LetterStack.ReceiveLetter(label, text, LetterDefOf.ThreatBig, valid, null, quest);
            }
            catch (Exception e)
            {
                LogUtil.Error($"[QING贵宾任务] 发送波次威胁信失败：{e}");
            }
        }

        /// <summary>
        /// 存档/读档序列化。缺少本方法会导致读档后字段全部丢失（详见类注释）。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref vip, "vip");
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
            Scribe_Defs.Look(ref raidStrategy, "raidStrategy");
            Scribe_Defs.Look(ref arrivalMode, "arrivalMode");
            Scribe_Defs.Look(ref groupKind, "groupKind");
            Scribe_Values.Look(ref points, "points", 0f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (pawns == null)
                {
                    pawns = new List<Pawn>();
                }
                pawns.RemoveAll(p => p == null);
            }
        }
    }
}
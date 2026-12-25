using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 「本批敌人已被击溃」检测部件（运行时轮询）。
    ///
    /// 用途：用于「保护贵宾」任务中判定某一波追兵是否已被解决——
    /// 当本波已不存在「仍在场、存活、敌对」的成员时，视为该波被击溃，
    /// 并通过 outSignalsCompleted 发出对应「击溃信号」。
    ///
    /// 判定口径（任一满足即视为不再构成威胁）：
    ///   · pawn 为 null / 已被销毁 Destroyed / 已死亡 Dead；
    ///   · 已离图（Spawned == false，包括逃跑、被带走、空投舱处理等）；
    ///   · 已倒地 Downed（丧失战斗力，通常随后被击杀或俘虏）；
    ///   · 已不再敌对（如被俘虏后派系变为 null）。
    /// 空列表同样立即判定为「已击溃」，避免「本波未生成任何敌人」时阻塞后续结算。
    ///
    /// 【必须实现 ExposeData】
    /// 任务挂单数日后才来袭，期间一旦「存档→读档」，若不序列化 pawns，
    /// 读档后列表为空 → 会被立即误判为已击溃，从而提前结算。故此处必须完整存档。
    /// </summary>
    public class QuestPart_PawnsAllGone : QuestPartActivable
    {
        /// <summary>本波敌人（须与 PawnsArrive / MakeRaidLord 使用同一批 Pawn）。</summary>
        public List<Pawn> pawns = new List<Pawn>();

        /// <summary>
        /// 每 tick 轮询（仅在本部件处于 Enabled 且任务处于 Ongoing 时被调用）。
        /// 一旦确认本波已全部被击溃，则调用 Complete() 发出 outSignalsCompleted。
        /// </summary>
        public override void QuestPartTick()
        {
            base.QuestPartTick();

            // 未启用时不做任何判定（正常由 inSignalEnable 触发启用）
            if (State != QuestPartState.Enabled)
            {
                return;
            }

            if (!pawns.NullOrEmpty())
            {
                for (int i = 0; i < pawns.Count; i++)
                {
                    Pawn p = pawns[i];
                    // 只要还存在「在场上、活着、且敌对」的成员，就继续等待
                    if (p != null && !p.Destroyed && !p.Dead && p.Spawned && !p.Downed && p.HostileTo(Faction.OfPlayer))
                    {
                        return;
                    }
                }
            }

            // 本波已无可战之敌（含空列表）→ 判定为已击溃
            Complete();
        }

        /// <summary>
        /// 存档/读档序列化。缺少本方法会导致读档后 pawns 丢失（详见类注释）。
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref pawns, "pawns", LookMode.Reference);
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
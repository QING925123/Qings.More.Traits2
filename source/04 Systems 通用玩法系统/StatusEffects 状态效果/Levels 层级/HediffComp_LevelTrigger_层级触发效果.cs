using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 层级触发效果 —— 组件
    ///
    /// 监听宿主（Hediff_QING_Level）的层级变化：
    ///   - 层数上升并达到配置的 level 时，执行该条配置的通用奖励 + 可选消息
    ///   - triggerOnce 控制该层级是否只触发一次（触发记录随存档保存）
    /// 奖励通过 QING_TraitRewardExecutor 统一执行，与全模组奖励体系无缝对接。
    /// </summary>
    public class HediffComp_QING_LevelTrigger : HediffComp, IHediffCompLevelChanged
    {
        /// <summary>强类型配置引用</summary>
        public HediffCompProperties_QING_LevelTrigger Props => (HediffCompProperties_QING_LevelTrigger)props;

        /// <summary>已触发过的层级（用于 triggerOnce）</summary>
        private List<int> triggeredLevels;

        /// <summary>
        /// 层级变化回调（IHediffCompLevelChanged）：
        /// 仅处理层数上升，检查是否达到/跨过某个触发层级。
        /// </summary>
        public void OnLevelChanged(int oldLevel, int newLevel)
        {
            // 防御性检查
            if (Props?.triggers == null || Props.triggers.Count == 0) return;
            // 仅层数上升时判定（下降不算"达到"）
            if (newLevel <= oldLevel) return;
            if (Pawn == null) return;

            for (int i = 0; i < Props.triggers.Count; i++)
            {
                LevelTriggerConfig trigger = Props.triggers[i];
                // 防御性空值检查
                if (trigger == null) continue;
                // 尚未达到该层级
                if (newLevel < trigger.level) continue;
                // 已触发过（仅当 triggerOnce 开启）
                if (trigger.triggerOnce && IsTriggered(trigger.level)) continue;

                // ── 桥接通用奖励系统 ──
                if (trigger.rewards != null && trigger.rewards.Count > 0 && Pawn.Spawned)
                {
                    QING_TraitRewardExecutor.ExecuteRewardListSimple(trigger.rewards, Pawn);
                }

                // ── 可选触发消息 ──
                if (!trigger.messageKey.NullOrEmpty() && Pawn.Spawned)
                {
                    Messages.Message(
                        trigger.messageKey.Translate(Pawn.LabelShort),
                        Pawn,
                        trigger.messageType ?? MessageTypeDefOf.NeutralEvent);
                }

                // 记录已触发
                MarkTriggered(trigger.level);
            }
        }

        /// <summary>是否已触发过指定层级</summary>
        private bool IsTriggered(int level)
        {
            return triggeredLevels != null && triggeredLevels.Contains(level);
        }

        /// <summary>记录某层级已触发</summary>
        private void MarkTriggered(int level)
        {
            triggeredLevels ??= new List<int>();
            if (!triggeredLevels.Contains(level))
            {
                triggeredLevels.Add(level);
            }
        }

        /// <summary>存档/读档：保存已触发层级记录</summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Collections.Look(ref triggeredLevels, "triggeredLevels", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && triggeredLevels == null)
            {
                triggeredLevels = new List<int>();
            }
        }
    }
}

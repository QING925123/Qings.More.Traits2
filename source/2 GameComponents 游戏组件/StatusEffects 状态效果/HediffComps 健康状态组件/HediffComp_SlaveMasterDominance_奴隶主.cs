using RimWorld;
using Verse;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 仅殖民地奴隶获得加成，同地图共享自由殖民者中的有效奴隶主人数。
    /// 每 60 刻同步一次，数量不变时不重写严重度。
    /// </summary>
    public class HediffComp_SlaveMasterDominance : HediffComp, ISelfManagedHediffComp
    {
        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_SlaveMasterDominance Props =>
            (HediffCompProperties_SlaveMasterDominance)this.props;

        /// <summary>
        /// 奴隶主特性名称
        /// </summary>
        private const string SLAVE_MASTER_TRAIT = "QING_NLZ";

        /// <summary>
        /// 上次检查的游戏刻
        /// </summary>
        private int lastCheckTick = -1;

        /// <summary>
        /// 当前奴隶主数量
        /// </summary>
        private int slaveMasterCount = 0;

        /// <summary>
        /// 缓存的奴隶主TraitDef - 避免重复的DefDatabase查找
        /// </summary>
        private TraitDef cachedSlaveMasterTrait = null;

        private bool IsValidPawn => Pawn is { Dead: false, Spawned: true, IsSlaveOfColony: true };

        /// <summary>
        /// 组件标签 - 使用翻译键
        /// </summary>
        public override string CompLabelInBracketsExtra
        {
            get
            {
                int maxStage = Props?.maxStage ?? 5;
                int currentStage = Mathf.Min(slaveMasterCount, maxStage);
                return "QING.SlaveMasterDominance.Display".Translate(currentStage, maxStage);
            }
        }

        /// <summary>
        /// 组件描述
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                int maxStage = Props?.maxStage ?? 5;
                float bonusPerStage = Props?.bonusPerStage ?? 0.15f;

                int currentStage = Mathf.Min(slaveMasterCount, maxStage);
                int workSpeedBonus = Mathf.RoundToInt(currentStage * bonusPerStage * 100);
                return "QING.SlaveMasterDominance.Tip".Translate(currentStage, slaveMasterCount, workSpeedBonus);
            }
        }

        /// <summary>
        /// 定期同步共享的奴隶主人数
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 如果Pawn无效，直接返回
            if (!IsValidPawn)
                return;

            // 使用可配置的检查间隔
            int checkInterval = System.Math.Min(60, Props?.checkIntervalTicks ?? 5000);

            // 跟随地图共享计数刷新
            if (Find.TickManager.TicksGame - lastCheckTick >= checkInterval || lastCheckTick == -1)
            {
                UpdateSlaveMasterCount();
                UpdateHediffStage();
                lastCheckTick = Find.TickManager.TicksGame;
            }
        }

        /// <summary>
        /// 初始化TraitDef缓存
        /// </summary>
        private void InitializeCache()
        {
            if (cachedSlaveMasterTrait != null)
                return;

            cachedSlaveMasterTrait = DefDatabase<TraitDef>.GetNamedSilentFail(SLAVE_MASTER_TRAIT);

            if (cachedSlaveMasterTrait == null)
            {
                LogUtil.Warning($"QING_Traits: 未找到奴隶主特性Def: {SLAVE_MASTER_TRAIT}");
            }
        }

        /// <summary>
        /// 高效计算奴隶主数量
        /// </summary>
        private int CalculateSlaveMasterCount()
        {
            if (!IsValidPawn) return 0;
            InitializeCache();
            return cachedSlaveMasterTrait == null ? 0 :
                MapTraitCache.CountPeers(Pawn, cachedSlaveMasterTrait, true);
        }

        /// <summary>
        /// 更新奴隶主数量
        /// </summary>
        private void UpdateSlaveMasterCount()
        {
            slaveMasterCount = CalculateSlaveMasterCount();
        }

        /// <summary>
        /// 更新健康状态阶段
        /// </summary>
        private void UpdateHediffStage()
        {
            if (this.parent == null)
                return;

            // 获取配置参数
            int maxStage = Props?.maxStage ?? 5;
            float severityPerStage = 1.0f / maxStage; // 动态计算每阶段的严重度

            // 计算当前阶段 (0-5)
            int targetStage = Mathf.Min(slaveMasterCount, maxStage);

            // 设置严重程度：每个阶段对应 severityPerStage
            float targetSeverity = targetStage * severityPerStage;

            // 确保严重程度在0-1之间
            targetSeverity = Mathf.Clamp(targetSeverity, 0f, 1f);

            // 设置严重程度
            if (this.parent.Severity != targetSeverity) this.parent.Severity = targetSeverity;
        }

        /// <summary>
        /// 当组件被添加到健康状态时调用
        /// </summary>
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);

            // 延迟一帧更新，确保所有殖民者已加载
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                // 初始化缓存
                InitializeCache();

                // 更新数量
                UpdateSlaveMasterCount();

                // 更新严重度
                UpdateHediffStage();

                // 设置初始检查时间
                lastCheckTick = Find.TickManager.TicksGame;
            });
        }

        /// <summary>
        /// 检查组件是否应该被移除
        /// </summary>
        public override bool CompShouldRemove
        {
            get
            {
                // 如果Pawn不再是殖民地奴隶，移除组件
                if (!IsValidPawn)
                {
                    return true;
                }

                return base.CompShouldRemove;
            }
        }

        /// <summary>
        /// 保存和加载游戏数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref slaveMasterCount, "slaveMasterCount", 0);
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick", -1);

            // cachedSlaveMasterTrait不需要保存，它可以从常量字符串重新生成
        }
    }
}
using RimWorld;
using Verse;
using UnityEngine;

namespace QING_Traits
{
    /// <summary>
    /// 奴隶主宰者组件 - 高度优化版本
    /// 优化要点：
    /// 1. 检查频率从2500刻降低到5000刻
    /// 2. 缓存TraitDef对象避免重复查找
    /// 3. 添加智能缓存机制
    /// 4. 只对友方殖民者生效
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

        /// <summary>
        /// 缓存上一次计算的结果
        /// </summary>
        private int lastColonistCount = 0;
        private int lastColonistTick = -1;
        private int cachedSlaveMasterCount = 0;

        /// <summary>
        /// 只对友方殖民者生效：检查Pawn是否符合条件
        /// </summary>
        private bool IsValidPawn
        {
            get
            {
                // 检查1：Pawn必须存在
                if (this.Pawn == null)
                    return false;

                // 检查2：Pawn必须是友方殖民者
                if (!this.Pawn.IsColonist)
                    return false;

                // 检查3：Pawn必须在某个地图上
                if (this.Pawn.MapHeld == null)
                    return false;

                // 检查4：Pawn必须是活着的
                if (this.Pawn.Dead)
                    return false;

                return true;
            }
        }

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
        /// 每5000游戏刻检查一次（优化频率）
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 如果Pawn无效，直接返回
            if (!IsValidPawn)
                return;

            // 使用可配置的检查间隔
            int checkInterval = Props?.checkIntervalTicks ?? 5000;

            // 每5000游戏刻检查一次（降低频率以优化性能）
            if (Find.TickManager.TicksGame - lastCheckTick > checkInterval || lastCheckTick == -1)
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
            // 如果Pawn无效或不在任何地图上，返回0
            if (!IsValidPawn || this.Pawn.MapHeld == null)
                return 0;

            var map = this.Pawn.MapHeld;

            // 只获取友方殖民者
            var colonists = map.mapPawns.FreeColonists;
            if (colonists == null || colonists.Count == 0)
                return 0;

            int colonistCount = colonists.Count;

            // 检查是否可以复用缓存结果
            if (colonistCount == lastColonistCount &&
                Find.TickManager.TicksGame - lastColonistTick < 2500) // 2.5小时内
            {
                return cachedSlaveMasterCount;
            }

            // 确保缓存已初始化
            InitializeCache();
            if (cachedSlaveMasterTrait == null)
                return 0;

            int count = 0;

            // 直接遍历计数，避免LINQ和List分配
            for (int i = 0; i < colonists.Count; i++)
            {
                var colonist = colonists[i];

                // 快速检查：殖民者必须有故事组件和特性组件
                if (colonist?.story?.traits == null)
                    continue;

                // 检查是否拥有奴隶主特性
                if (colonist.story.traits.HasTrait(cachedSlaveMasterTrait))
                {
                    count++;
                }
            }

            // 更新缓存
            lastColonistCount = colonistCount;
            cachedSlaveMasterCount = count;
            lastColonistTick = Find.TickManager.TicksGame;

            return count;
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
            this.parent.Severity = targetSeverity;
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
                // 如果Pawn不再是有效的殖民者，移除组件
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
            Scribe_Values.Look(ref lastColonistCount, "lastColonistCount", 0);
            Scribe_Values.Look(ref cachedSlaveMasterCount, "cachedSlaveMasterCount", 0);
            Scribe_Values.Look(ref lastColonistTick, "lastColonistTick", -1);

            // cachedSlaveMasterTrait不需要保存，它可以从常量字符串重新生成
        }
    }
}
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 护卫队伍特性施加模式
    /// All：全员统一施加；RandomSubset：每个个体按概率决定是否施加
    /// </summary>
    public enum QING_TraitApplyMode
    {
        /// <summary>全员统一施加</summary>
        All,

        /// <summary>随机子集：逐个体按 randomSubsetChance 判定</summary>
        RandomSubset
    }

    /// <summary>
    /// 护卫队伍配置
    /// 一份 Def 描述「一波敌人」的组成方式、附加特性与武器。
    /// 通过 defName 被任务引用，从而支持「同一任务配置多套不同队伍」并跨任务复用。
    /// </summary>
    public class QING_GuardTeamDef : Def
    {
        /// <summary>
        /// 组队方式（兵种组）；为空时回退为 Combat。
        /// 仅在 forcedKind 为空时生效。
        /// </summary>
        public PawnGroupKindDef pawnGroupKind;

        /// <summary>
        /// 本波点数系数（相对任务基准点数）。
        /// 用于调节该波敌人的总体规模，1.0 表示与基准一致。
        /// </summary>
        public float pointsFactor = 1f;

        /// <summary>
        /// 可选：强制全员使用同一兵种。
        /// 设置后忽略 pawnGroupKind，直接生成 forcedCount 名该兵种（便于"全员狙击手"之类的配置）。
        /// </summary>
        public PawnKindDef forcedKind;

        /// <summary>
        /// forcedKind 生效时的固定人数范围。
        /// </summary>
        public IntRange forcedCount = new IntRange(3, 5);

        /// <summary>
        /// 强制施加的特性列表（如 QING_XB 殉爆、QING_CSJ 超视距）。
        /// </summary>
        public List<TraitDef> forcedTraits;

        /// <summary>
        /// 特性施加模式，默认全员统一。
        /// </summary>
        public QING_TraitApplyMode traitApplyMode = QING_TraitApplyMode.All;

        /// <summary>
        /// RandomSubset 模式下，单个敌人被施加特性的概率（0~1）。
        /// </summary>
        public float randomSubsetChance = 0.5f;

        /// <summary>
        /// 可选：强制装备的武器（如 Gun_SniperRifle）。
        /// </summary>
        public ThingDef forcedWeapon;

        /// <summary>
        /// 到达方式（空投 / 走入等），默认边缘走入 EdgeWalkIn。
        /// 例：CenterDrop=中心空投、EdgeDrop=边缘空投、RandomDrop=随机空投、EdgeWalkInGroups=分组走入。
        /// 由原版 QuestPart_PawnsArrive 内部按到达方式 worker 处理，无需额外逻辑。
        /// </summary>
        public PawnsArrivalModeDef arrivalMode;

        /// <summary>
        /// 可选：袭击策略，决定为本波敌人建立何种 LordJob。
        /// 例：ImmediateAttack=正面冲锋、ImmediateAttackBreaching=破墙、ImmediateAttackSappers=工兵。
        /// 留空时回退为普通冲锋（LordJob_AssaultColony）。
        /// </summary>
        public RaidStrategyDef raidStrategy;
    }
}
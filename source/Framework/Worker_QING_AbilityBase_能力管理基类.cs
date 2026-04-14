using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 能力管理型 Worker 基类 — QING_Traits v2.0
    /// 
    /// 职责：
    /// 为需要赋予/移除灵能能力的特性提供通用的能力管理编排逻辑
    /// 采用模板方法模式，将"能力赋予/移除"的通用流程封装在基类中，
    /// 子类只需重写扩展点即可添加特性特有的额外效果
    /// 
    /// 设计原则：
    /// - 底层复用：调用 TraitAbilityUtility 的静态方法进行实际操作（GiveAbility/TryRemoveAbility/CleanupOrphanedAbilities）
    /// - 模板方法：OnAddTrait/OnRemoveTrait 有默认完整实现，子类按需重写
    /// - 扩展点明确：每个可自定义的环节都有 protected virtual 方法
    /// - 零配置：只要 XML 中有 TraitAbilityExtension 且 Worker 继承此类，自动获得完整能力管理能力
    /// 
    /// 使用方式：
    /// [TraitWorkerFor("QING_某个有能力的特性")]
    /// public class Worker_QING_某特性 : Worker_QING_AbilityBase
    /// {
    ///     protected override void OnGrantExtraEffects(Pawn pawn, Trait trait)
    ///     {
    ///         // 此特性特有的赋予后效果（如：添加 Hediff、修改状态等）
    ///     }
    /// }
    /// 
    /// 默认流程：
    /// OnAddTrait:  克隆体检查 → GrantAbilities → OnGrantExtraEffects → ShowAddedMessage
    /// OnRemoveTrait: RemoveAbilities → OnRemoveExtraEffects → CleanupOrphanedAbilities
    /// </summary>
    public abstract class Worker_QING_AbilityBase : TraitWorkerBase
    {

        #region 核心生命周期（模板方法）

        public override void OnAddTrait(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            if (ShouldSkipOnAdd(pawn, trait))
                return;

            GrantAbilities(pawn, trait);
            OnGrantExtraEffects(pawn, trait);
            ShowAddedMessage(pawn, trait);
        }

        public override void OnRemoveTrait(Pawn pawn, Trait trait)
        {
            if (pawn == null || trait == null) return;

            RemoveAbilities(pawn, trait);
            OnRemoveExtraEffects(pawn, trait);
            CleanupOrphanedAbilities(pawn);
        }

        #endregion

        #region 子类可重写的扩展点

        /// <summary>
        /// 是否跳过特性添加时的处理（默认检查克隆体）
        /// 返回 true 则整个 OnAddTrait 流程不会执行
        /// </summary>
        protected virtual bool ShouldSkipOnAdd(Pawn pawn, Trait trait)
        {
            return CompAbilityEffect_SelfClone.ClonePawnIDs.Contains(pawn.thingIDNumber);
        }

        /// <summary>
        /// 赋予能力（默认从 TraitAbilityExtension.abilities 列表获取）
        /// 子类可重写以实现动态能力列表或条件性赋予
        /// </summary>
        protected virtual void GrantAbilities(Pawn pawn, Trait trait)
        {
            var ext = GetAbilityExtension(trait);
            if (ext == null || ext.abilities == null) return;

            foreach (var abilityDef in ext.abilities)
            {
                if (abilityDef != null)
                    TraitAbilityUtility.GiveAbility(pawn, abilityDef);
            }
        }

        /// <summary>
        /// 移除能力（默认从 TraitAbilityExtension.abilities 列表获取）
        /// 子类可重写以实现条件性移除或部分移除
        /// </summary>
        protected virtual void RemoveAbilities(Pawn pawn, Trait trait)
        {
            var ext = GetAbilityExtension(trait);
            if (ext == null || ext.abilities == null) return;

            foreach (var abilityDef in ext.abilities)
            {
                if (abilityDef != null)
                    TraitAbilityUtility.TryRemoveAbility(pawn, abilityDef);
            }
        }

        /// <summary>
        /// 特性添加后的额外效果（子类主要重写此方法）
        /// 典型用途：添加 Hediff、修改 Pawn 状态、触发一次性效果等
        /// </summary>
        protected virtual void OnGrantExtraEffects(Pawn pawn, Trait trait) { }

        /// <summary>
        /// 特性移除后的额外清理（子类主要重写此方法）
        /// 典型用途：移除 Hediff、恢复 Pawn 状态、清理自定义数据等
        /// </summary>
        protected virtual void OnRemoveExtraEffects(Pawn pawn, Trait trait) { }

        /// <summary>
        /// 显示能力赋予消息（默认读取 TraitAbilityExtension.customAddedMessage）
        /// 子类可重写以自定义消息逻辑或完全禁用消息
        /// </summary>
        protected virtual void ShowAddedMessage(Pawn pawn, Trait trait)
        {
            var ext = GetAbilityExtension(trait);
            if (ext?.customAddedMessage == null || ext.customAddedMessage.NullOrEmpty()) return;
            if (pawn.Map == null || pawn.Map != Find.CurrentMap) return;
            if (!Qing_Mod.Settings.ShowTraitNotifications) return;

            Messages.Message(ext.customAddedMessage.Translate(pawn.Named("PAWN")), pawn, MessageTypeDefOf.NeutralEvent);
        }

        #endregion

        #region 工具方法

        /// <summary>
        /// 获取特性的能力扩展配置
        /// 如果特性没有配置 TraitAbilityExtension 则返回 null
        /// </summary>
        protected static TraitAbilityExtension GetAbilityExtension(Trait trait)
        {
            return trait?.def?.GetModExtension<TraitAbilityExtension>();
        }

        /// <summary>
        /// 清理孤儿技能（委托给 TraitAbilityUtility）
        /// 在特性移除后调用，确保没有残留的无主技能
        /// </summary>
        protected static void CleanupOrphanedAbilities(Pawn pawn)
        {
            TraitAbilityUtility.CleanupOrphanedAbilities(pawn);
        }

        #endregion
    }
}

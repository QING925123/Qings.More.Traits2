using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>在原版扣除灵能、启动冷却和施加第一个组件之前复核读条期间可能改变的条件。</summary>
    public sealed class Verb_RecheckTraitAbility : Verb_CastAbility
    {
        protected override bool TryCastShot()
        {
            if (ability?.pawn is not { Spawned: true, Dead: false } caster ||
                (CurrentTarget.HasThing && (!CurrentTarget.Thing.Spawned || CurrentTarget.Thing.Map != caster.Map)))
                return false;
            try
            {
                foreach (var comp in ability.EffectComps)
                    if (!comp.Valid(CurrentTarget, true)) return false;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce($"[QING_Ability] 施法结算前检查失败: {ability.def.defName} {ex}",
                    Gen.HashCombineInt(ability.def.shortHash, 1904585));
                return false;
            }
            return base.TryCastShot();
        }
    }

    /// <summary>
    /// QING_ 自定义技能运行时基类（继承原版 Ability）
    /// 
    /// 职责：
    /// 1. 作为 <QING_Traits.QING_AbilityDef> 的默认 abilityClass，由原版 AbilityUtility.MakeAbility 实例化。
    /// 2. 在施法（Activate）时，把 modExtensions 中挂载的所有 QING_AbilityExtension 扩展按 XML 顺序驱动一遍，
    ///    实现"一个技能 = 多个可堆叠效果"的 VPE 式扩展模型。
    /// 3. 提供目标解析辅助（Self/Pawn/Location/AoE）给各扩展复用。
    /// 4. 提供范围环预览（鼠标悬停/圈选时，按 def 的 radius 绘制 AoE 范围）。
    /// 
    /// 注意：必须保留 Ability(Pawn, AbilityDef) 构造函数签名，原版通过反射按此签名创建实例。
    /// </summary>
    public class QING_Ability : Ability
    {
        /// <summary>
        /// 便捷访问：强转 def 为 QING_AbilityDef，便于读取 targetMode/radius 等扩展字段。
        /// 使用 safe cast：存档损坏导致 def 类型不符时返回 null 而非抛 InvalidCastException。
        /// </summary>
        public QING_AbilityDef QDef => def as QING_AbilityDef;

        /// <summary>
        /// 无参构造：仅供存档反序列化（Scribe）使用。
        /// 原版 Ability 同样保留无参构造，缺少时 Scribe 无法实例化对象。
        /// </summary>
        public QING_Ability()
        {
        }

        /// <summary>
        /// 存档反序列化构造（关键修复）：
        /// 原版 Pawn_AbilityTracker.ExposeData 通过
        /// Scribe_Collections.Look(ref abilities, "abilities", LookMode.Deep, pawn)
        /// 保存/加载技能列表，加载时以 ctorArg=pawn 调用 Activator.CreateInstance(type, pawn)。
        /// 缺少此构造函数会导致 MissingMethodException（Constructor not found），
        /// 使技能反序列化失败并在 abilities 列表留下 null，进而引发连锁 NRE 崩溃。
        /// </summary>
        /// <param name="pawn">施法者</param>
        public QING_Ability(Pawn pawn) : base(pawn)
        {
        }

        /// <summary>
        /// 原版反射构造：Ability(Pawn, AbilityDef)。
        /// 【重要】原版 AbilityUtility.MakeAbility 通过 Activator.CreateInstance(def.abilityClass, pawn, def) 创建，
        /// 因此本构造函数签名不可删除或更改。
        /// </summary>
        /// <param name="pawn">施法者</param>
        /// <param name="def">技能定义</param>
        public QING_Ability(Pawn pawn, AbilityDef def) : base(pawn, def)
        {
        }

        /// <summary>
        /// 原版反射构造：Ability(Pawn, Precept, AbilityDef)。
        /// 文化仪式来源的技能（sourcePrecept）会走此构造。
        /// </summary>
        /// <param name="pawn">施法者</param>
        /// <param name="sourcePrecept">来源戒律</param>
        /// <param name="def">技能定义</param>
        public QING_Ability(Pawn pawn, Precept sourcePrecept, AbilityDef def) : base(pawn, sourcePrecept, def)
        {
        }

        /// <summary>
        /// 缓存的扩展列表（首次访问时构建）。
        /// [Unsaved] 防止被 Scribe 序列化（扩展列表由 def 提供，无需存档）；
        /// 原实现每次 getter 都 new List + 全量遍历，会造成不必要的 GC 压力。
        /// </summary>
        [Unsaved(false)]
        private List<QING_AbilityExtension> qingExtensionsCache;

        /// <summary>
        /// 获取 def.modExtensions 中所有 QING_AbilityExtension 扩展（保持 XML 顺序）。
        /// 原版 Def 只提供 GetModExtension&lt;T&gt;()（返回单个），这里自行遍历以支持"多扩展堆叠"。
        /// 惰性缓存：首次访问构建后直接复用（def 在存档加载后才有效，首次访问发生在运行期，安全）。
        /// </summary>
        public List<QING_AbilityExtension> QINGExtensions
        {
            get
            {
                if (qingExtensionsCache == null)
                {
                    qingExtensionsCache = [];
                    if (def != null && def.modExtensions != null)
                    {
                        for (int i = 0; i < def.modExtensions.Count; i++)
                        {
                            if (def.modExtensions[i] is QING_AbilityExtension ext)
                            {
                                qingExtensionsCache.Add(ext);
                            }
                        }
                    }
                }
                return qingExtensionsCache;
            }
        }

        /// <summary>
        /// 施法可用性门禁（原版 UI/施法流程会调用）。
        /// 流程：
        /// 1. 先执行原版判定（冷却/倒地等），不通过直接返回原版原因。
        /// 2. 遍历扩展的 IsEnabledForPawn（施法者状态门禁）：任一扩展拒绝则拒绝施法。
        /// 3. 全部通过则放行。
        /// </summary>
        public override AcceptanceReport CanCast
        {
            get
            {
                // 先走原版判定（冷却/倒地/资源等）
                AcceptanceReport baseReport = base.CanCast;
                if (!baseReport.Accepted)
                {
                    return baseReport;
                }

                // 再叠加扩展的施法者状态门禁
                List<QING_AbilityExtension> extensions = QINGExtensions;
                for (int i = 0; i < extensions.Count; i++)
                {
                    QING_AbilityExtension ext = extensions[i];
                    if (ext == null)
                    {
                        continue;
                    }
                    try
                    {
                        if (!ext.IsEnabledForPawn(this, out string reason))
                        {
                            // 无原因说明时直接拒绝（避免空文本提示）
                            if (reason.NullOrEmpty())
                            {
                                return false;
                            }
                            return (AcceptanceReport)reason;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.ErrorOnce($"[QING_Ability] IsEnabledForPawn 异常: defName={def?.defName}, ext={ext.GetType().Name}, 异常={ex}",
                            Gen.HashCombineInt(def?.shortHash ?? 0, ext.GetType().GetHashCode()));
                        return false;
                    }
                }
                return true;
            }
        }

        /// <summary>
        /// 施法激活入口（原版 Verb_CastAbility.TryCastShot 会调用本方法）。
        /// 
        /// 流程：
        /// 0. 先执行扩展目标校验拦截链（ValidateTarget）：任一扩展拒绝目标则放弃施法，不消耗资源。
        /// 1. 调用 base.Activate：执行原版 comps 机制（如果有），并触发 PreActivate（冷却/日志/使用次数）。
        /// 2. 遍历 modExtensions 中的 QING_AbilityExtension，逐个执行 Apply（按 XML 书写顺序）。
        /// 
        /// 这样的叠加方式保证：既有原版 comps 兼容（现有技能不受影响），又能享受 QING_ 扩展堆叠。
        /// </summary>
        /// <param name="target">圈选目标</param>
        /// <param name="dest">目标（一般与 target 相同，部分技能有双目标）</param>
        /// <returns>是否施法成功</returns>
        public override bool Activate(LocalTargetInfo target, LocalTargetInfo dest)
        {
            // 施法前目标校验拦截链：任一扩展拒绝该目标则放弃施法（在 base.Activate 之前，避免消耗资源）
            List<QING_AbilityExtension> extensions = QINGExtensions;
            for (int i = 0; i < extensions.Count; i++)
            {
                QING_AbilityExtension ext = extensions[i];
                if (ext == null)
                {
                    continue;
                }
                try
                {
                    if (!ext.ValidateTarget(this, target, false))
                    {
                        if (Qing_Mod.Settings?.ShowDebugLog == true)
                            LogUtil.Message($"[QING_Ability] 施法被扩展拦截: defName={def?.defName}, ext={ext.GetType().Name}");
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    // 不能确认目标合法时，在原版结算前中止。
                    Log.ErrorOnce($"[QING_Ability] ValidateTarget 异常: defName={def?.defName}, ext={ext.GetType().Name}, 异常={ex}",
                        Gen.HashCombineInt(def?.shortHash ?? 0, ext.GetType().GetHashCode()));
                    return false;
                }
            }

            if (!base.Activate(target, dest)) return false;
            bool result = true;

            // 防御性检查：def 必须存在且已成功加载
            if (def == null)
            {
                LogUtil.Warning("[QING_Ability] Activate: def 为 null，无法驱动扩展");
                return result;
            }

            // 依次驱动所有 QING 效果扩展
            if (extensions == null || extensions.Count == 0)
            {
                return result;
            }

            for (int i = 0; i < extensions.Count; i++)
            {
                QING_AbilityExtension ext = extensions[i];
                if (ext == null)
                {
                    continue;
                }
                try
                {
                    ext.Apply(this, target, dest);
                }
                catch (Exception ex)
                {
                    // 其余扩展仍可完成清理，失败时不发出成功反馈。
                    result = false;
                    LogUtil.Error($"[QING_Ability] 扩展执行异常: defName={def?.defName}, ext={ext.GetType().Name}, 异常={ex}");
                }
            }

            // 出手瞬间反馈：在前摇四件套（warmupEffecter/warmupStartSound）之外，
            // 补上「效果真正生效那一刻」的视觉与听觉反馈。默认无扩展配置此项 → 零副作用。
            if (result) PlayCastFeedbackOnce(extensions, target);

            return result;
        }

        /// <summary>
        /// 驱动「出手瞬间反馈」，全技能只播一次。
        /// 
        /// 设计意图：
        /// - AbilityDef 原生字段只覆盖前摇读条阶段，出手瞬间没有引擎入口；
        /// - 反馈参数声明在 QING_AbilityExtension 基类上，因此任何扩展子类的 XML 节点都能携带；
        /// - 一个技能通常挂多个扩展（如状态 + 消息 + 外观），若每个都播会导致音效叠放，
        ///   故这里只取「第一个配置了反馈的扩展」执行一次。
        /// </summary>
        /// <param name="extensions">本技能的扩展列表</param>
        /// <param name="target">本次圈选目标</param>
        private void PlayCastFeedbackOnce(List<QING_AbilityExtension> extensions, LocalTargetInfo target)
        {
            if (extensions == null)
            {
                return;
            }
            for (int i = 0; i < extensions.Count; i++)
            {
                QING_AbilityExtension ext = extensions[i];
                if (ext == null || !ext.HasCastFeedback)
                {
                    continue;
                }
                try
                {
                    ext.PlayCastFeedback(this, target);
                }
                catch (Exception ex)
                {
                    // 反馈失败绝不能影响技能本体效果（此时效果已经执行完毕）
                    LogUtil.Error($"[QING_Ability] 出手反馈异常: defName={def?.defName}, ext={ext.GetType().Name}, 异常={ex}");
                }
                return;
            }
        }

        /// <summary>
        /// 每 Tick 更新（原版 AbilityTick 驱动音效/粒子/冷却等）。
        /// 重写用途：Self 模式技能不进入目标圈选，圈选时的范围预览（DrawEffectPreview）不会触发，
        /// 因此在施法前摇（Casting）阶段持续绘制以自身为中心的范围圈，给玩家"可治疗/可影响范围"的反馈。
        /// </summary>
        public override void AbilityTick()
        {
            base.AbilityTick();

            DrawSelfCastRangeRing();
        }

        /// <summary>
        /// 在施法前摇阶段绘制以施法者自身为中心的范围圈。
        /// 仅当：showRadiusRing=true 且存在 displayRadius（纯显示圈）或 radius（AoE 半径）时生效。
        /// 用于 Self 模式的范围类技能（如舍己救人：显示可治疗范围）。
        /// </summary>
        private void DrawSelfCastRangeRing()
        {
            if (def == null || !pawn.Spawned || !Casting)
            {
                return;
            }

            QING_AbilityDef qDef = QDef;
            if (qDef == null || !qDef.showRadiusRing)
            {
                return;
            }

            // 优先使用 displayRadius（纯显示圈，不触发原版 AoE）；否则回退到 radius（AoE 半径）
            float displayRadius = qDef.displayRadius > 0f ? qDef.displayRadius : qDef.radius;
            if (displayRadius <= 0f)
            {
                return;
            }

            // 以施法者自身为中心绘制范围圈
            GenDraw.DrawRadiusRing(pawn.Position, displayRadius, Verb_CastAbility.RadiusHighlightColor);
        }

        /// <summary>
        /// 鼠标悬停技能按钮/圈选目标时的预览绘制。
        /// 若 def.showRadiusRing 为 true 且存在范围（displayRadius 优先，其次 radius），则在施法者周围绘制范围环。
        /// 注意：targetMode=Self 时原版不进入圈选，此方法仍会被 gizmo 悬停调用，用于提示范围。
        /// </summary>
        public override void OnGizmoUpdate()
        {
            base.OnGizmoUpdate();

            if (def == null || !pawn.Spawned)
            {
                return;
            }

            QING_AbilityDef qDef = QDef;
            if (qDef == null || !qDef.showRadiusRing)
            {
                return;
            }

            // 优先使用 displayRadius（纯显示圈，不触发原版 AoE）；否则回退到 radius（AoE 半径）
            float displayRadius = qDef.displayRadius > 0f ? qDef.displayRadius : qDef.radius;
            if (displayRadius <= 0f)
            {
                return;
            }

            // AoE 技能：以鼠标悬停的目标格为中心绘制半径环；Self 无目标则以自身为中心
            IntVec3 center = pawn.Position;
            LocalTargetInfo currentTarget = verb?.CurrentTarget ?? LocalTargetInfo.Invalid;
            if (currentTarget.IsValid && qDef.targetMode == QING_AbilityTargetMode.AoE)
            {
                center = currentTarget.Cell;
            }
            GenDraw.DrawRadiusRing(center, displayRadius, Verb_CastAbility.RadiusHighlightColor);
        }

        /// <summary>
        /// 解析本次施法实际影响的目标 Pawn 列表（供 QING_AbilityExtension 复用）。
        /// 
        /// 规则（按 def.targetMode）：
        /// - Self：仅返回施法者自身
        /// - Pawn：返回圈选目标（若目标是 Pawn）
        /// - Location：不返回 Pawn（位置型技能由扩展自行处理格子）
        /// - AoE：返回目标格 radius 范围内的所有存活 Pawn（可再按扩展配置过滤敌我）
        /// 
        /// 使用 mapPawns.AllPawnsSpawned 遍历，避免 GC 分配临时列表。
        /// </summary>
        /// <param name="target">圈选目标</param>
        /// <returns>受影响的小人列表（可能为空）</returns>
        public List<Pawn> ResolveTargetPawns(LocalTargetInfo target)
        {
            List<Pawn> resultList = [];

            if (pawn == null || pawn.Dead)
            {
                return resultList;
            }

            QING_AbilityDef qDef = QDef;
            if (qDef == null)
            {
                return resultList;
            }

            switch (qDef.targetMode)
            {
                case QING_AbilityTargetMode.Self:
                    // 目标始终是自身
                    if (pawn.Spawned)
                    {
                        resultList.Add(pawn);
                    }
                    break;

                case QING_AbilityTargetMode.Pawn:
                    Pawn targetPawn = target.Pawn;
                    if (targetPawn != null && !targetPawn.Dead)
                    {
                        resultList.Add(targetPawn);
                    }
                    break;

                case QING_AbilityTargetMode.AoE:
                    // 范围影响：目标格 + radius 内的所有存活小人
                    Map map = pawn.Map;
                    if (map == null || !target.IsValid || qDef.radius <= 0f)
                    {
                        return resultList;
                    }
                    IntVec3 centerCell = target.Cell;
                    float radius = qDef.radius;
                    foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
                    {
                        if (p == null || p.Dead || !p.Spawned)
                        {
                            continue;
                        }
                        if (p.Position.DistanceTo(centerCell) <= radius)
                        {
                            resultList.Add(p);
                        }
                    }
                    break;

                // Location 与 None：不解析小人，交给扩展自行处理
                default:
                    break;
            }

            return resultList;
        }
    }
}

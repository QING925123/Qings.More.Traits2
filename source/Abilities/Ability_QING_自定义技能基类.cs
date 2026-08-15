using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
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
        /// </summary>
        public QING_AbilityDef QDef => (QING_AbilityDef)def;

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
        /// 获取 def.modExtensions 中所有 QING_AbilityExtension 扩展（保持 XML 顺序）。
        /// 原版 Def 只提供 GetModExtension&lt;T&gt;()（返回单个），这里自行遍历以支持"多扩展堆叠"。
        /// </summary>
        public List<QING_AbilityExtension> QINGExtensions
        {
            get
            {
                List<QING_AbilityExtension> result = [];
                if (def == null || def.modExtensions == null)
                {
                    return result;
                }
                for (int i = 0; i < def.modExtensions.Count; i++)
                {
                    if (def.modExtensions[i] is QING_AbilityExtension ext)
                    {
                        result.Add(ext);
                    }
                }
                return result;
            }
        }

        /// <summary>
        /// 施法激活入口（原版 Verb_CastAbility.TryCastShot 会调用本方法）。
        /// 
        /// 流程：
        /// 1. 先调用 base.Activate：执行原版 comps 机制（如果有），并触发 PreActivate（冷却/日志/使用次数）。
        /// 2. 遍历 modExtensions 中的 QING_AbilityExtension，逐个执行 Apply（按 XML 书写顺序）。
        /// 
        /// 这样的叠加方式保证：既有原版 comps 兼容（现有技能不受影响），又能享受 QING_ 扩展堆叠。
        /// </summary>
        /// <param name="target">圈选目标</param>
        /// <param name="dest">目标（一般与 target 相同，部分技能有双目标）</param>
        /// <returns>是否施法成功</returns>
        public override bool Activate(LocalTargetInfo target, LocalTargetInfo dest)
        {
            bool result = base.Activate(target, dest);

            // 防御性检查：def 必须存在且已成功加载
            if (def == null)
            {
                LogUtil.Warning("[QING_Ability] Activate: def 为 null，无法驱动扩展");
                return result;
            }

            // 依次驱动所有 QING 效果扩展
            List<QING_AbilityExtension> extensions = QINGExtensions;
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
                    // 单个扩展异常不影响其他扩展执行
                    LogUtil.Error($"[QING_Ability] 扩展执行异常: defName={def.defName}, ext={ext.GetType().Name}, 异常={ex}");
                }
            }

            return result;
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

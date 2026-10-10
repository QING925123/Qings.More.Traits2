using System;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 污骸血脉特性效果组件属性
    /// 为拥有污骸血脉特性的角色提供通过击杀敌人回复饱食度和休息值的特殊效果
    /// </summary>
    public class CompProperties_WuHaiXueMai : CompProperties
    {
        /// <summary>
        /// 每次击杀回复的百分比（默认2%）
        /// </summary>
        public float healPercentPerKill = 0.02f;

        /// <summary>
        /// 最小击杀间隔（ticks，防止短时间内多次击杀）
        /// </summary>
        public int minKillInterval = 60; // 1秒

        /// <summary>
        /// 是否显示击杀回复消息
        /// </summary>
        public bool showMessage = true;

        public CompProperties_WuHaiXueMai()
        {
            this.compClass = typeof(CompWuHaiXueMai);
        }
    }

    /// <summary>
    /// 污骸血脉特性效果实现
    /// </summary>
    public class CompWuHaiXueMai : ThingComp
    {
        private CompProperties_WuHaiXueMai Props => (CompProperties_WuHaiXueMai)this.props;

        /// <summary>
        /// 上次击杀时间（ticks）
        /// </summary>
        private int lastKillTick = -999999;

        /// <summary>
        /// 检查是否应该处理击杀
        /// </summary>
        private bool ShouldProcessKill()
        {
            // 检查击杀间隔
            if (Find.TickManager.TicksGame - lastKillTick < Props.minKillInterval)
                return false;

            return true;
        }

        /// <summary>
        /// 处理击杀事件
        /// </summary>
        public void OnPawnKilled(Pawn victim)
        {
            if (!ShouldProcessKill()) return;

            if (this.parent is Pawn killer)
            {
                // 更新最后击杀时间
                lastKillTick = Find.TickManager.TicksGame;

                // 应用回复效果
                ApplyHealingEffects(killer);

                // 显示消息
                if (Props.showMessage && killer.IsColonistPlayerControlled)
                {
                    Messages.Message(
                        "QING.WuHaiXueMai.KillHealMessage".Translate(killer.LabelShort, victim.LabelShort),
                        killer,
                        MessageTypeDefOf.PositiveEvent
                    );
                }
            }
        }

        /// <summary>
        /// 应用回复效果
        /// </summary>
        private void ApplyHealingEffects(Pawn killer)
        {
            try
            {
                // 1. 回复饱食度
                RestoreNeed(killer, NeedDefOf.Food, "Food");

                // 2. 回复休息值
                RestoreNeed(killer, NeedDefOf.Rest, "Rest");

                // 可选：添加视觉特效
                if (killer.Spawned)
                {
                    FleckMaker.ThrowLightningGlow(killer.DrawPos, killer.Map, 1.5f);
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"污骸血脉效果应用失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 回复需求值
        /// </summary>
        private void RestoreNeed(Pawn pawn, NeedDef needDef, string needType)
        {
            var need = pawn.needs?.TryGetNeed(needDef);
            if (need != null)
            {
                float maxLevel = need.MaxLevel;
                float healAmount = maxLevel * Props.healPercentPerKill;

                // 使用反射调用受保护的方法或使用公共API
                if (need is Need_Food foodNeed)
                {
                    foodNeed.CurLevel = Mathf.Min(foodNeed.CurLevel + healAmount, foodNeed.MaxLevel);
                }
                else if (need is Need_Rest restNeed)
                {
                    restNeed.CurLevel = Mathf.Min(restNeed.CurLevel + healAmount, restNeed.MaxLevel);
                }
                else
                {
                    // 通用方法
                    need.CurLevelPercentage = Mathf.Min(need.CurLevelPercentage + Props.healPercentPerKill, 1f);
                }

                LogUtil.Message($"污骸血脉: {pawn.LabelShort} 的{needType}回复了{healAmount:F2}点");
            }
        }

        /// <summary>
        /// 组件描述
        /// </summary>
        public override string CompInspectStringExtra()
        {
            if (this.parent is Pawn pawn && pawn.story?.traits != null &&
                pawn.story.traits.HasTrait(TraitDef.Named("QING_WHXM")))
            {
                return "QING.WuHaiXueMai.InspectString".Translate(Props.healPercentPerKill.ToStringPercent());
            }
            return null;
        }

        /// <summary>
        /// 保存数据
        /// </summary>
        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref lastKillTick, "lastKillTick", -999999);
        }
    }

    /// <summary>
    /// 污骸血脉特性补丁类（使用Harmony）
    /// </summary>
    [StaticConstructorOnStartup]
    public static class WuHaiXueMaiPatcher
    {
        static WuHaiXueMaiPatcher()
        {
            try
            {
                // 走总线申请分线通道。原因判定（见 PatchFallbackReason 的判定顺序）：
                // 本类是 [StaticConstructorOnStartup] 里用反射手工 harmony.Patch 打补丁的，
                // 不经 [HarmonyPatch] 装配器，生命周期与主干那批补丁类不同步，
                // 需要能单独摘除而不波及主干。
                var harmony = QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                    "QING_Traits.WuHaiXueMai",
                    QING_Traits.PatchSystem.PatchFallbackReason.IndependentLifecycle,
                    "CompWuHaiXueMai_污骸血脉.cs");

                // 补丁击杀事件
                var original = typeof(Pawn).GetMethod("Kill", [typeof(DamageInfo?), typeof(Hediff)]);
                var prefix = typeof(WuHaiXueMaiPatcher).GetMethod("Prefix_PawnKill");

                if (original != null && prefix != null)
                {
                    harmony.Patch(original, new HarmonyLib.HarmonyMethod(prefix));
                }
                else
                {
                    LogUtil.Warning("无法找到Pawn.Kill方法进行补丁");
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"污骸血脉特性补丁失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 击杀前置补丁
        /// </summary>
        public static void Prefix_PawnKill(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit = null)
        {
            try
            {
                // 查找击杀者
                Pawn killer = null;
                if (dinfo.HasValue && dinfo.Value.Instigator is Pawn instigatorPawn)
                {
                    killer = instigatorPawn;
                }
                else if (exactCulprit?.pawn != null)
                {
                    killer = exactCulprit.pawn;
                }

                // 检查击杀者是否有污骸血脉特性
                if (killer != null && killer.story?.traits != null &&
                    killer.story.traits.HasTrait(TraitDef.Named("QING_WHXM")))
                {
                    // 获取污骸血脉组件
                    var comp = killer.GetComp<CompWuHaiXueMai>();
                    if (comp != null)
                    {
                        // 调用击杀处理
                        comp.OnPawnKilled(__instance);
                    }
                    else
                    {
                        // 如果没有组件，直接应用效果
                        ApplyDirectEffect(killer, __instance);
                    }
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error($"污骸血脉击杀处理错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 直接应用效果（备用方法）
        /// </summary>
        private static void ApplyDirectEffect(Pawn killer, Pawn victim)
        {
            // 简化的直接效果应用
            float healPercent = 0.02f; // 2%

            // 回复饱食度
            if (killer.needs?.TryGetNeed(NeedDefOf.Food) is Need_Food foodNeed)
            {
                foodNeed.CurLevel = Mathf.Min(foodNeed.CurLevel + foodNeed.MaxLevel * healPercent, foodNeed.MaxLevel);
            }

            // 回复休息值
            if (killer.needs?.TryGetNeed(NeedDefOf.Rest) is Need_Rest restNeed)
            {
                restNeed.CurLevel = Mathf.Min(restNeed.CurLevel + restNeed.MaxLevel * healPercent, restNeed.MaxLevel);
            }

            // 显示消息
            if (killer.IsColonistPlayerControlled)
            {
                Messages.Message(
                    "QING.WuHaiXueMai.DirectKillHeal".Translate(killer.LabelShort, victim.LabelShort),
                    killer,
                    MessageTypeDefOf.PositiveEvent
                );
            }
        }
    }
}

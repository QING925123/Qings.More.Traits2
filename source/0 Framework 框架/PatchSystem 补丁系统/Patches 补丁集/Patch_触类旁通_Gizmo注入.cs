using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace QING_Traits.PatchSystem
{
    /// <summary>
    /// 「触类旁通」特性 —— Gizmo 注入
    ///
    /// 【为什么打 Pawn.GetGizmos 而不是写 Hediff】
    /// 旧实现靠静默 Hediff 的 <c>GetGizmos()</c> 挂按钮，代价是健康面板多一行假病。
    /// 现在数据改由 <see cref="GameComponent_QING_CLPTManager"/> 持有，没有 Hediff 可用，
    /// 所以直接在 <c>Pawn.GetGizmos()</c> 上追加一个按钮 —— 先例见
    /// <c>Gizmo_ShieldBar_护盾HUD.cs</c> 的 <c>ShieldGizmoPatch</c>。
    ///
    /// 【调用面体检】
    /// <c>Pawn.GetGizmos()</c> 是 1.7 原版收集角色指令的唯一入口（由
    /// <c>Pawn.GetGizmos</c> → <c>Pawn_HealthTracker.GetGizmos()</c> 等多处汇总），
    /// 每帧被选中的角色都会走一遍。这里用 Postfix 追加，不改动原有序列，
    /// 且用「是否有特性」做最前置短路，对没有本特性的角色只有一次
    /// <c>HasTrait</c> 的线性查找开销。
    ///
    /// 【注意】1.7 的 <c>GetGizmos</c> 返回 <c>IEnumerable&lt;Gizmo&gt;</c>，
    /// 必须用 <c>ref</c> 参数改写 <c>__result</c>，不能用 <c>__result.Add</c>。
    /// </summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    [QingPatchOwner("Trait")]
    internal static class Patch_CLPT_PawnGetGizmos
    {
        /// <summary>
        /// Postfix：在角色指令列表末尾追加「触类旁通」按钮。
        /// </summary>
        [HarmonyPostfix]
        private static void Postfix(Pawn __instance, ref IEnumerable<Gizmo> __result)
        {
            if (__instance == null || __result == null) return;
            if (__instance.Dead) return;

            // 只给玩家自己操控的殖民者：敌人、野生动物、访客不该弹这个按钮
            if (!__instance.IsColonistPlayerControlled) return;

            if (!QING_CLPTTraitCache.Has(__instance)) return;

            __result = __result.Concat(new[] { CreateGizmo(__instance) });
        }

        /// <summary>
        /// 构造按钮。动作里再取一次 pool，避免把数据快照闭包进 Gizmo 导致读到过期值。
        /// </summary>
        private static Gizmo CreateGizmo(Pawn pawn)
        {
            return new Command_Action
            {
                defaultLabel = "QING_CLPT_Gizmo_Label".Translate().ToString(),
                defaultDesc = "QING_CLPT_Gizmo_Desc".Translate().ToString(),
                icon = TexButton.Info,
                action = delegate
                {
                    if (pawn == null || pawn.Dead) return;
                    CLPTPoolData pool = GameComponent_QING_CLPTManager.Instance?.GetOrCreate(pawn);
                    if (pool == null) return;
                    Find.WindowStack.Add(new Window_QING_CLPT(pawn));
                }
            };
        }
    }
}

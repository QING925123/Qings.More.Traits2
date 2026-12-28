using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
        private static readonly CachedTexture SkillTransferIcon = new("UI/Commands/SkillTransfer");

        /// <summary>
        /// Pawn → 缓存的 Gizmo 条目（键为弱引用，Pawn 被回收后自动消失）
        /// </summary>
        private static readonly ConditionalWeakTable<Pawn, GizmoCacheEntry> gizmoCache = new();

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

            if (__instance.story?.traits?.HasTrait(StarDefs.QING_WXGX) == true ||
                __instance.health.hediffSet.HasHediff(StarDefs.QING_StarAvatar))
                __result = __result.Concat(StarWindow.Commands(__instance));

            if (!QING_CLPTTraitCache.Has(__instance)) return;

            // 按钮按 Pawn 缓存：GetGizmos 每帧都会被选中角色调用，
            // 旧实现每次都 new Command_Action + 两次 Translate + 一次 Concat。
            if (!gizmoCache.TryGetValue(__instance, out GizmoCacheEntry entry))
            {
                entry = CreateEntry(__instance);
                gizmoCache.Remove(__instance);
                gizmoCache.Add(__instance, entry);
            }
            entry.EnsureLocalization();

            // 使用缓存好的单元素数组，Concat 不再每帧分配数组
            __result = __result.Concat(entry.SingleGizmoArray);
        }

        /// <summary>
        /// 初始构造按钮。动作里再取一次 pool，避免把数据快照闭包进 Gizmo 导致读到过期值。
        /// </summary>
        private static GizmoCacheEntry CreateEntry(Pawn pawn)
        {
            Command_Action gizmo = new Command_Action
            {
                icon = SkillTransferIcon.Texture,
                action = delegate
                {
                    if (pawn == null || pawn.Dead) return;
                    CLPTPoolData pool = GameComponent_QING_CLPTManager.Instance?.GetOrCreate(pawn);
                    if (pool == null) return;
                    Find.WindowStack.Add(new Window_QING_CLPT(pawn));
                }
            };
            return new GizmoCacheEntry(gizmo);
        }

        /// <summary>
        /// 单个 Pawn 的 Gizmo 缓存条目
        /// </summary>
        private sealed class GizmoCacheEntry
        {
            internal readonly Command_Action Gizmo;

            /// <summary>缓存好的单元素数组，避免 Concat 时每帧 new[]</summary>
            internal readonly Gizmo[] SingleGizmoArray;

            private string cachedLanguageFolder;

            internal GizmoCacheEntry(Command_Action gizmo)
            {
                Gizmo = gizmo;
                SingleGizmoArray = new Gizmo[] { gizmo };
                EnsureLocalization();
            }

            /// <summary>
            /// 语言切换时刷新按钮文本（窗口设置里改语言后不用重启即可生效）
            /// </summary>
            internal void EnsureLocalization()
            {
                string folder = LanguageDatabase.activeLanguage?.folderName;
                if (Gizmo.defaultLabel != null && folder == cachedLanguageFolder) return;

                cachedLanguageFolder = folder;
                Gizmo.defaultLabel = "QING_CLPT_Gizmo_Label".Translate().ToString();
                Gizmo.defaultDesc = "QING_CLPT_Gizmo_Desc".Translate().ToString();
            }
        }
    }
}

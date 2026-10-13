using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    // ====================================================================
    //  行为锁 · 征召补丁
    //  用途：持有"行为锁"特性的角色在进食期间，玩家无法征兆他们。
    //  Patch目标：Pawn_DraftController.GetGizmos
    //  Patch类型：Postfix（后置包装）
    //  说明：
    //    1. 原版 GetGizmos 是 internal 方法，跨程序集无法用 nameof，
    //       因此此处必须用字符串 "GetGizmos" 指定目标。
    //    2. 原版 GetGizmos 是迭代器方法（yield return），Harmony 的 Postfix
    //       拿到的是尚未枚举的枚举器，因此这里用惰性包装逐个改写 Gizmo，
    //       不能在 Postfix 里直接枚举（否则会改变原版执行时机）。
    //    3. 原版 Command 在 disabled 时会自行拒绝鼠标点击与快捷键，
    //       并在 tooltip 与消息栏显示 disabledReason（见 Verse/Command.cs），
    //       所以这里只要调用 Disable 就够了，不需要额外写消息代码。
    // ====================================================================

    /// <summary>
    /// 进食期间禁止征兆：在征召按钮上写入禁用原因。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_DraftController), "GetGizmos")]
    [QingPatchOwner("Trait")]
    public static class ActionLock_征召按钮禁用补丁
    {
        /// <summary>异常日志去重 key（避免每帧刷日志）</summary>
        private const int 异常日志Key = 91726041;

        /// <summary>
        /// Postfix：包装原版返回的 Gizmo 序列。
        /// 未命中行为锁时直接返回原枚举器（零额外分配，避免影响每帧 UI 性能）。
        /// </summary>
        [HarmonyPostfix]
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn_DraftController __instance)
        {
            try
            {
                // === 防御性空值检查 ===
                if (__result == null)
                {
                    return __result;
                }

                Pawn pawn = __instance?.pawn;
                if (pawn == null)
                {
                    return __result; // 无法取到角色，放行原版结果
                }

                // === 核心判定：是否因进食而禁止征召 ===
                if (!ActionLockUtility.TryGetDraftBlockWhileEating(
                        pawn, out QingActionLockEntry entry, out _))
                {
                    return __result;
                }

                // === 命中：生成禁用原因并惰性包装枚举器 ===
                string reason = ActionLockUtility.BuildDraftBlockedReason(pawn, entry);
                return 禁用征召按钮(__result, reason);
            }
            catch (Exception ex)
            {
                // 异常安全：只记日志，绝不因为本补丁让 UI 崩掉
                LogUtil.ErrorOnce(
                    string.Format("[QING_Traits] 行为锁征召补丁执行异常: {0}", ex),
                    异常日志Key
                );
                return __result;
            }
        }

        /// <summary>
        /// 惰性包装：逐个检查原版 Gizmo，命中"征召"按钮时写入禁用原因。
        /// 判定依据为原版征召按钮绑定的快捷键 Command_ColonistDraft，
        /// 比按标签或图标判断更稳妥（不受翻译影响）。
        /// 已被原版禁用的按钮不覆盖其原有原因（例如倒地、机械体不可征召）。
        /// </summary>
        private static IEnumerable<Gizmo> 禁用征召按钮(IEnumerable<Gizmo> 原版按钮, string 禁用原因)
        {
            foreach (Gizmo gizmo in 原版按钮)
            {
                // 注意：Gizmo.disabled 字段是 protected，外部读取必须走公开虚属性 Disabled
                if (gizmo is Command command
                    && !command.Disabled
                    && command.hotKey == KeyBindingDefOf.Command_ColonistDraft)
                {
                    command.Disable(禁用原因);
                }

                yield return gizmo;
            }
        }
    }
}

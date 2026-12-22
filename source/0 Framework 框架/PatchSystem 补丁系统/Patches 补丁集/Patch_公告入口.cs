using System;
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 公告系统入口补丁 ①：主菜单左下角「更新公告」按钮。
    ///
    /// ── 挂点为什么是 MainMenuOnGUI 的后缀 ──
    /// 1.7 全程序集里只有 <see cref="UIRoot_Entry.DoMainMenu"/> 调用它，且它内部已经按顺序画完
    /// 版本信息（左上）、翻译信息（左侧 8,100,300,400）、扩展图标（底部 screenHeight-104）。
    /// 用 Postfix 可以确保我们的按钮画在这些原版元素之后，不会被它们盖住。
    ///
    /// ── 位置 ──
    /// 左下角、扩展图标区正上方。原版 <see cref="MainMenuDrawer.DoExpansionIcons"/> 的图标区
    /// 占底部 104px（顶边 y=screenHeight-104），按钮底边留 8px 间隙再向上 36px，
    /// 所以顶边 = UI.screenHeight - 148；与左侧翻译信息面板（底边 y=500）也不重叠。
    ///
    /// ── 为什么要保存/恢复全局 IMGUI 状态 ──
    /// Postfix 返回后 <see cref="UIRoot_Entry.UIRootOnGUI"/> 还会继续画教程、
    /// 窗口栈与 WidgetsOnGUI。自绘控件会临时改 GUI.color / Text.Font / Text.Anchor 等全局量，
    /// 这里统一在 finally 里还原，保证不污染后续绘制。
    /// </summary>
    [QingPatchOwner("Framework")]
    [HarmonyPatch(typeof(MainMenuDrawer), nameof(MainMenuDrawer.MainMenuOnGUI))]
    internal static class Patch_NoticeMainMenuButton
    {
        private const float ButtonX = 10f;
        private const float ButtonBottomReserve = 148f; // 扩展图标 104 + 底边间隙 8 + 按钮高 36
        private const float ButtonW = 200f;
        private const float ButtonH = 36f;

        [HarmonyPostfix]
        private static void Postfix()
        {
            Color oldGuiColor = GUI.color;
            Color oldBgColor = GUI.backgroundColor;
            Color oldContentColor = GUI.contentColor;
            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            bool oldWordWrap = Text.WordWrap;

            try
            {
                NoticeRepository.EnsureLoaded();
                int unread = NoticeRepository.UnreadCount;

                // 1.7 的 TaggedString 隐式转 string 会 StripTags，显式 ToString() 保留富文本
                string label = "QING_Notice_MainMenuButton".Translate().ToString();
                if (unread > 0)
                {
                    label += " (" + unread + ")";
                }

                float buttonY = UI.screenHeight - ButtonBottomReserve;
                Rect rect = new(ButtonX, buttonY, ButtonW, ButtonH);
                bool clicked = QingUIControls.Button(rect, label, primary: unread > 0,
                    tipKey: "QING_Notice_MainMenuButtonTip");

                if (clicked)
                {
                    Window_NoticeBoard.Open();
                }
            }
            catch (Exception ex)
            {
                LogUtil.Error("[QING Notices] 绘制主菜单公告按钮失败：" + ex);
            }
            finally
            {
                GUI.color = oldGuiColor;
                GUI.backgroundColor = oldBgColor;
                GUI.contentColor = oldContentColor;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
                Text.WordWrap = oldWordWrap;
            }
        }
    }

    /// <summary>
    /// 公告系统入口补丁 ②：进入游戏时自动弹出未读公告 —— 布防。
    ///
    /// <see cref="Game.FinalizeInit"/> 只在 Game.InitNewGame 与 Game.LoadGame 末尾被调用
    /// （1.7 反编译确认调用方只有这两处），拿它当「这是一次新的进盘」的信号。
    /// 这里只置标志，真正的弹窗检查放在 <see cref="Patch_NoticeAutoPopupCheck"/>：
    /// FinalizeInit 执行时加载事件可能还没结束，窗口栈也常被开局对话框占着。
    /// </summary>
    [QingPatchOwner("Framework")]
    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    internal static class Patch_NoticeAutoPopupArm
    {
        internal static bool PendingCheck;

        [HarmonyPostfix]
        private static void Postfix()
        {
            PendingCheck = true;
        }
    }

    /// <summary>
    /// 公告系统入口补丁 ② 的检查半段：每帧在 UIRootUpdate 后缀里等一个干净时机。
    ///
    /// 条件：正在游玩、有当前地图、没有加载/过场事件、窗口栈为空。
    /// 满足后本次进盘只检查一次（无论开关是否开启、有没有未读，都清掉标志），
    /// 因此不会重复打扰；有未读且开关开启时才调 <see cref="Window_NoticeBoard.Open"/>。
    /// </summary>
    [QingPatchOwner("Framework")]
    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootUpdate))]
    internal static class Patch_NoticeAutoPopupCheck
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            if (!Patch_NoticeAutoPopupArm.PendingCheck)
            {
                return;
            }

            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            if (Find.CurrentMap == null)
            {
                return;
            }

            if (LongEventHandler.AnyEventNowOrWaiting)
            {
                return;
            }

            WindowStack stack = Find.WindowStack;
            if (stack == null || stack.Count > 0)
            {
                return;
            }

            // 本次进盘只检查一次
            Patch_NoticeAutoPopupArm.PendingCheck = false;

            try
            {
                Qing_ModSettings settings = Qing_Mod.Settings;
                if (settings == null || !settings.NoticeAutoPopupOnStart)
                {
                    return;
                }

                NoticeRepository.EnsureLoaded();
                if (NoticeRepository.UnreadCount <= 0)
                {
                    return;
                }

                // true：关闭这次自动弹窗时整批标读并落盘，下次进存档不再重复弹
                Window_NoticeBoard.Open(markAllReadOnClose: true);
            }
            catch (Exception ex)
            {
                LogUtil.Error("[QING Notices] 自动弹出公告失败：" + ex);
            }
        }
    }
}

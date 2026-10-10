using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性监视控制台 - 快捷键监听补丁
    ///
    /// 在游戏运行中每帧检测按键绑定（KeyBindingDef: QING_OpenTraitMonitorConsole），
    /// 命中则对「特性监视窗口」做开关切换：已打开则关闭，未打开则打开。
    ///
    /// 打开前提：当前地图上必须存在一台「已建成并通电」的特性监视控制台，
    /// 否则即使设置了快捷键也不会呼出（与原建筑 Gizmo 的无电禁用逻辑保持一致）。
    ///
    /// 快捷键本身由原版按键设置界面配置（窗口内「编辑快捷键」按钮可直达该界面），
    /// 默认未绑定，需玩家自行设置。
    ///
    /// ── 实现说明 ──
    /// 1. 挂载在 UIRoot_Play.UIRootUpdate（每帧调用）的 Postfix，但「每帧」只做一次
    ///    `KeyBindingDef.JustPressed` 判断，扫描建筑仅在按键命中的那一帧发生；
    /// 2. 快捷键定义用「已解析」标志缓存，且解析失败也只尝试一次 ——
    ///    原来的 `??=` 写法在 Def 缺失时每帧都会重查 DefDatabase，属于隐性每帧开销；
    /// 3. 打开窗口时把命中的控制台登记给窗口，断电 / 被拆除后窗口能自行提示「信号中断」。
    /// </summary>
    [QingPatchOwner("Framework")]
    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootUpdate))]
    public static class Patch_TraitMonitorConsoleHotkey
    {
        /// <summary>本模组快捷键 DefName</summary>
        private const string HotkeyDefName = "QING_OpenTraitMonitorConsole";

        /// <summary>缓存的快捷键定义（首次访问时解析）</summary>
        private static KeyBindingDef hotkeyDef;

        /// <summary>是否已尝试解析过快捷键定义：解析失败同样算「已尝试」，避免每帧重查</summary>
        private static bool hotkeyDefResolved;

        [HarmonyPostfix]
        private static void Postfix()
        {
            // 仅在游戏运行中、且存在当前地图时响应
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            Map map = Find.CurrentMap;
            if (map == null)
            {
                return;
            }

            if (!hotkeyDefResolved)
            {
                hotkeyDef = DefDatabase<KeyBindingDef>.GetNamedSilentFail(HotkeyDefName);
                hotkeyDefResolved = true;
            }

            if (hotkeyDef == null)
            {
                return;
            }

            // 仅在按键被按下的那一帧处理
            if (!hotkeyDef.JustPressed)
            {
                return;
            }

            // 1) 窗口已打开 → 关闭（开关式：按一下呼出，再按一下关闭）
            if (Find.WindowStack.IsOpen<Window_TraitMonitorConsole>())
            {
                Find.WindowStack.TryRemove(typeof(Window_TraitMonitorConsole));
                return;
            }

            // 2) 当前地图上没有「已建成并通电」的监控台 → 不响应快捷键
            Building_TraitMonitorConsole console = FindPoweredConsole(map);
            if (console == null)
            {
                return;
            }

            // 3) 打开窗口并绑定这台控制台
            Window_TraitMonitorConsole window = new();
            window.BindConsole(console);
            Find.WindowStack.Add(window);
        }

        /// <summary>
        /// 找出地图上第一台已通电的特性监视控制台；没有则返回 null。
        /// 使用 listerBuildings 的枚举器（只在按键命中时遍历一次），
        /// 不再走 ColonistsHaveBuilding 的谓词版本 —— 那个版本只回答「有没有」，
        /// 拿不到具体实例，会让窗口失去断电自检所需的建筑引用。
        /// </summary>
        private static Building_TraitMonitorConsole FindPoweredConsole(Map map)
        {
            if (map?.listerBuildings == null)
            {
                return null;
            }

            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (building is not Building_TraitMonitorConsole console)
                {
                    continue;
                }

                if (console.Destroyed)
                {
                    continue;
                }

                CompPowerTrader power = console.TryGetComp<CompPowerTrader>();
                // 无电力组件视为可用（与原版 ColonistsHaveBuildingWithPowerOn 的判定一致）
                if (power == null || power.PowerOn)
                {
                    return console;
                }
            }

            return null;
        }
    }
}

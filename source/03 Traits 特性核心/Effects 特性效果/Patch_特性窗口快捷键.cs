using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 本模组「数据贸易通讯台」与「特性监视控制台」两个建筑窗口的快捷键监听补丁。
    ///
    /// ── 为什么合并成一个类 ──
    /// 原实现是两个各自独立的 <c>[HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootUpdate))]</c>
    /// 静态类，每个都挂一个 Postfix。UIRootUpdate 每帧调用一次，等于每帧要为
    /// 同一个目标方法走两遍 Harmony 的 wrapper 调度与参数搬运。
    /// 合并后每帧只走一遍，且「两个快捷键的响应顺序」由本文件显式决定，
    /// 不再依赖补丁类的装配顺序（PatchOwnershipAuditor 按全名排序，改个文件名就可能变）。
    ///
    /// ── 行为语义（与合并前逐条对齐）──
    /// 1. 仅 <see cref="ProgramState.Playing"/> 且 <see cref="Find.CurrentMap"/> 非空时响应；
    /// 2. 两个快捷键**互相独立**：同帧同时按下时两个窗口都会打开，
    ///    唯一差别是压栈顺序固定为「贸易站 → 监视台」（与原两个 Postfix 的现行次序一致）；
    /// 3. 快捷键 Def 首次访问时解析并缓存，解析失败同样置「已尝试」标志 ——
    ///    避免 Def 缺失时每帧重查 DefDatabase（原注释里踩过的 `??=` 坑）；
    /// 4. 快捷键命中但地图上没有「已建成并通电」的对应建筑时静默不响应，
    ///    与建筑自身 Gizmo 的断电禁用逻辑保持一致。
    ///
    /// ── 开销 ──
    /// 每帧固定成本 = 一次 ProgramState 比较 + 一次 CurrentMap 判空 + 两次
    /// <c>KeyBindingDef.JustPressed</c>。扫描建筑、开窗口都只发生在按键命中的那一帧。
    /// </summary>
    [QingPatchOwner("Framework")]
    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootUpdate))]
    internal static class Patch_TraitWindowHotkeys
    {
        /// <summary>数据贸易通讯台快捷键 DefName</summary>
        private const string TradeStationHotkeyDefName = "QING_OpenTraitTradeStation";

        /// <summary>特性监视控制台快捷键 DefName</summary>
        private const string MonitorConsoleHotkeyDefName = "QING_OpenTraitMonitorConsole";

        /// <summary>贸易站快捷键定义（首次访问时解析）</summary>
        private static KeyBindingDef tradeStationHotkey;

        /// <summary>贸易站快捷键是否已尝试解析（解析失败也算，避免每帧重查）</summary>
        private static bool tradeStationHotkeyResolved;

        /// <summary>监视台快捷键定义（首次访问时解析）</summary>
        private static KeyBindingDef monitorConsoleHotkey;

        /// <summary>监视台快捷键是否已尝试解析（解析失败也算，避免每帧重查）</summary>
        private static bool monitorConsoleHotkeyResolved;

        /// <summary>
        /// UIRootUpdate 的后缀补丁：每帧检查两个快捷键。
        ///
        /// 注意这里**不能**在处理完贸易站后 return —— 两个快捷键是互相独立的开关，
        /// 同帧同时按下时应当两个窗口都开（合并前的两个独立 Postfix 就是这个行为）。
        /// 顺序只决定 WindowStack 里的压栈次序，不决定「要不要执行第二个」。
        /// </summary>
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

            // 顺序固定：贸易站优先（与合并前两个补丁类的装配次序一致）
            HandleTradeStationHotkey(map);
            HandleMonitorConsoleHotkey(map);
        }

        /// <summary>
        /// 处理「数据贸易通讯台」快捷键。
        /// 窗口已开 → 关闭；未开且地图上有已通电的贸易站 → 打开。
        /// </summary>
        private static void HandleTradeStationHotkey(Map map)
        {
            if (!tradeStationHotkeyResolved)
            {
                tradeStationHotkey = DefDatabase<KeyBindingDef>.GetNamedSilentFail(TradeStationHotkeyDefName);
                tradeStationHotkeyResolved = true;
            }

            if (tradeStationHotkey == null || !tradeStationHotkey.JustPressed)
            {
                return;
            }

            // 1) 窗口已打开 → 关闭（开关式：按一下呼出，再按一下关闭）
            if (Find.WindowStack.IsOpen<Window_TraitTradeStation>())
            {
                Find.WindowStack.TryRemove(typeof(Window_TraitTradeStation));
                return;
            }

            // 2) 当前地图上没有「已建成并通电」的贸易通讯台 → 不响应快捷键
            if (!HasPoweredTradeStation(map))
            {
                return;
            }

            // 3) 打开贸易窗口
            Find.WindowStack.Add(new Window_TraitTradeStation());
        }

        /// <summary>
        /// 处理「特性监视控制台」快捷键。
        /// 窗口已开 → 关闭；未开且地图上有已通电的监控台 → 打开并绑定该控制台。
        /// </summary>
        private static void HandleMonitorConsoleHotkey(Map map)
        {
            if (!monitorConsoleHotkeyResolved)
            {
                monitorConsoleHotkey = DefDatabase<KeyBindingDef>.GetNamedSilentFail(MonitorConsoleHotkeyDefName);
                monitorConsoleHotkeyResolved = true;
            }

            if (monitorConsoleHotkey == null || !monitorConsoleHotkey.JustPressed)
            {
                return;
            }

            // 1) 窗口已打开 → 关闭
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

            // 3) 打开窗口并绑定这台控制台（断电 / 被拆除后窗口能自行提示「信号中断」）
            Window_TraitMonitorConsole window = new();
            window.BindConsole(console);
            Find.WindowStack.Add(window);
        }

        /// <summary>
        /// 判断地图上是否存在至少一台已通电的数据贸易通讯台；没有则返回 false。
        /// 使用 listerBuildings 的枚举器（只在按键命中时遍历一次）。
        /// 无电力组件视为可用（与原版 ColonistsHaveBuildingWithPowerOn 的判定一致）。
        /// </summary>
        private static bool HasPoweredTradeStation(Map map)
        {
            if (map?.listerBuildings == null)
            {
                return false;
            }

            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (building is not Building_TraitTradeStation station)
                {
                    continue;
                }

                if (station.Destroyed)
                {
                    continue;
                }

                CompPowerTrader power = station.TryGetComp<CompPowerTrader>();
                if (power == null || power.PowerOn)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 找出地图上第一台已通电的特性监视控制台；没有则返回 null。
        /// 使用 listerBuildings 的枚举器（只在按键命中时遍历一次），
        /// 不走 ColonistsHaveBuilding 的谓词版本 —— 那个版本只回答「有没有」，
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

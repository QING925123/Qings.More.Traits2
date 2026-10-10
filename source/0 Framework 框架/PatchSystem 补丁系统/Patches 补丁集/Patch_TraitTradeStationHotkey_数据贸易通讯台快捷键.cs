using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 数据贸易通讯台 - 快捷键监听补丁
    ///
    /// 与「特性监视控制台」的快捷键补丁结构保持一致：
    /// 游戏运行中每帧检测按键绑定（KeyBindingDef: QING_OpenTraitTradeStation），
    /// 命中则对「数据贸易窗口」做开关切换：已打开则关闭，未打开则打开。
    ///
    /// 呼出前提（与监视控制台一致）：当前地图上至少拥有一台「已建成并通电」的
    /// 数据贸易通讯台；否则即使设置了快捷键也不会呼出（与原建筑 Gizmo 的断电禁用逻辑对齐）。
    ///
    /// 快捷键本身由原版按键设置界面配置（窗口内「编辑快捷键」按钮可直达该界面），
    /// 默认未绑定，需玩家自行设置。
    ///
    /// ── 实现说明 ──
    /// 1. 挂载在 UIRoot_Play.UIRootUpdate（每帧调用）的 Postfix，但「每帧」只做一次
    ///    `KeyBindingDef.JustPressed` 判断，扫描建筑仅在按键命中的那一帧发生；
    /// 2. 快捷键定义用「已解析」标志缓存，且解析失败也只尝试一次 —— 避免 Def 缺失时
    ///    每帧重查 DefDatabase 带来的隐性开销；
    /// 3. 使用与监视控制台相同的「先关后开」开关语义，重复按下不会叠加多个窗口。
    /// </summary>
    [QingPatchOwner("Framework")]
    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootUpdate))]
    public static class Patch_TraitTradeStationHotkey
    {
        /// <summary>本模组快捷键 DefName</summary>
        private const string HotkeyDefName = "QING_OpenTraitTradeStation";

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
    }
}

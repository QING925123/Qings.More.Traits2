using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;   // ConditionalWeakTable / StrongBox：兜底键的引用映射（阶段四用）
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using QING_Traits.CacheSystem;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 生体发电机电力输出补丁
    /// 劫持 CompPowerTrader 的 PowerOutput 属性，让每个建筑独立计算输出
    /// 解决多个发电机互相影响的问题
    /// </summary>
    [HarmonyPatch(typeof(CompPowerTrader), nameof(CompPowerTrader.PowerOutput), MethodType.Getter)]
    [QingPatchOwner("Content")]
    internal static class Patch_CompPowerTrader_PowerOutput
    {
        /// <summary>
        /// 存储每个生体发电机的独立输出值
        /// Key: 宿主建筑的 thingIDNumber（存档内唯一、稳定、可读）
        /// Value: 当前输出功率（W）
        ///
        /// 为什么不再用 comp.GetHashCode()：CompPowerTrader 未重写 GetHashCode，
        /// 走的是 Object 默认实现（sync block index 派生），不是值语义 ——
        /// 对象销毁后索引会被复用，新组件可能拿到与旧记录相同的键，
        /// 从而读到上一个存档（或上一个建筑）的功率值。
        ///
        /// 【阶段四修复】主键（thingIDNumber）本来就稳定，但兜底路径原先仍退回 comp.GetHashCode()，
        /// 等于把上面这段问题原样留在「组件尚未 spawn」的分支里。现在兜底也改为按引用分配
        /// 本地唯一负序号，本文件全链路不再出现 GetHashCode。
        /// </summary>
        private static readonly Dictionary<int, float> bioGeneratorOutputs = [];

        /// <summary>
        /// 未 spawn 组件的兜底键分配器（阶段四新增）
        ///
        /// 以实例引用为键映射到本地唯一负序号：
        ///   - 同一实例在 Set / Get 两次调用中拿到同一个键，读写不会错位；
        ///   - ConditionalWeakTable 持弱引用，组件被回收后条目自动消失，不会泄漏；
        ///   - 序号只需在本进程内唯一 —— 本字典是纯本地缓存，键不参与同步，
        ///     真正参与同步的是写入的功率值本身。
        /// </summary>
        private static readonly ConditionalWeakTable<CompPowerTrader, StrongBox<int>> _unspawnedCompKeys = new();

        /// <summary>兜底键计数器，从 -2 起（-1 已被 thingIDNumber 用作「未分配」语义）</summary>
        private static int _nextUnspawnedCompKey = -2;

        #region ICacheManager 桥接实现

        /// <summary>
        /// ICacheManager 接口实现的嵌套类
        /// 让本字典接入 CacheRegistry 的统一生命周期（读档 / 开新档时随其它缓存一起清空）
        ///
        /// 说明：本字典是「值存储」而不是典型的命中型缓存 —— 每次查询都应当命中，
        /// 命中率没有意义，因此不做 RecordHit / RecordMiss 打点，统计面板上显示 N/A。
        /// </summary>
        private sealed class CacheManagerImpl : QingCacheManagerBase
        {
            /// <summary>
            /// ICacheManager 单例实例（必须在嵌套类自身，供 CacheRegistry 反射发现）
            /// </summary>
            public static CacheManagerImpl Instance { get; } = new CacheManagerImpl();

            public override string CacheName => "BioGeneratorOutputCache";

            public override int ItemCount => bioGeneratorOutputs.Count;

            /// <summary>
            /// 作用域：GameState —— 记录的是游戏内建筑，读档后整套作废
            /// </summary>
            public override CacheScope Scope => CacheScope.GameState;

            /// <summary>
            /// 清理优先级：101 —— 建筑级小字典，紧跟 Qing_TraitManager(100) 之后
            /// </summary>
            public override int ClearPriority => 101;

            /// <summary>
            /// 状态存储型缓存：数据由发电机自身写入，读取不存在「命中缓存」与「重算」的二选一
            /// </summary>
            public override bool TracksStatistics => false;

            public override void Initialize()
            {
                // 无需预热：记录由发电机自身 Tick 时写入
            }

            public override void Clear()
            {
                ClearAll();
            }
        }

        #endregion

        /// <summary>
        /// 清空全部输出记录
        ///
        /// 由 CacheRegistry 在读档 / 开新档时调用（GameState 作用域）。
        /// 必须清空的原因：本字典是 static，不属于任何存档 ——
        /// 读档时旧地图对象被整体丢弃，Building.Destroy 补丁不会触发，旧记录会永久残留；
        /// 一旦新组件拿到与残留记录相同的键，就会读到上一个存档的功率值。
        /// </summary>
        public static void ClearAll()
        {
            bioGeneratorOutputs.Clear();
        }

        /// <summary>
        /// 计算字典键
        ///
        /// 优先使用宿主建筑的 thingIDNumber（存档内唯一、稳定、可读）；
        /// 若组件尚未 spawn（thingIDNumber 仍为 -1），退回「按实例引用分配的本地唯一负序号」兜底，
        /// 避免多个未 spawn 实例共用同一个键（-1）而互相覆盖。
        /// 【阶段四】兜底键不再使用 comp.GetHashCode()，理由见 _unspawnedCompKeys 的注释。
        /// </summary>
        private static int GetCompKey(CompPowerTrader comp)
        {
            Thing parent = comp.parent;
            if (parent != null && parent.thingIDNumber >= 0)
            {
                return parent.thingIDNumber;
            }

            // 【阶段四修复】兜底不再用身份哈希：它跨进程不稳定，且对象销毁后索引复用会串数据。
            // 改为按引用分配本地唯一负序号（同一实例的 Set / Get 必然拿到同一个键）。
            return _unspawnedCompKeys.GetValue(comp, _ => new StrongBox<int>(_nextUnspawnedCompKey--)).Value;
        }

        /// <summary>
        /// 设置生体发电机的输出功率
        /// </summary>
        /// <param name="comp">电力组件实例</param>
        /// <param name="watts">输出功率（W）</param>
        public static void SetBioGeneratorOutput(CompPowerTrader comp, float watts)
        {
            if (comp == null) return;
            int key = GetCompKey(comp);
            if (watts > 0)
            {
                bioGeneratorOutputs[key] = watts;
            }
            else if (bioGeneratorOutputs.ContainsKey(key))
            {
                bioGeneratorOutputs.Remove(key);
            }
        }

        /// <summary>
        /// 获取生体发电机的输出功率
        /// </summary>
        public static float GetBioGeneratorOutput(CompPowerTrader comp)
        {
            if (comp == null) return 0f;
            int key = GetCompKey(comp);
            return bioGeneratorOutputs.TryGetValue(key, out float output) ? output : 0f;
        }

        /// <summary>
        /// 清理生体发电机的输出记录（建筑销毁时调用）
        /// </summary>
        public static void ClearBioGeneratorOutput(CompPowerTrader comp)
        {
            if (comp == null) return;
            int key = GetCompKey(comp);
            bioGeneratorOutputs.Remove(key);
        }

        /// <summary>
        /// 劫持 PowerOutput 属性获取
        /// 如果是生体发电机组件，返回独立计算的输出值
        /// </summary>
        public static bool Prefix(CompPowerTrader __instance, ref float __result)
        {
            // 检查是否为生体发电机或基础生体电池
            if (__instance.parent is Building building)
            {
                // 生体发电机
                if (building is Building_BioGenerator)
                {
                    float output = GetBioGeneratorOutput(__instance);
                    __result = output;
                    return false; // 跳过原版逻辑
                }
                // 基础生体电池
                if (building is Building_BasicBioBattery)
                {
                    float output = GetBioGeneratorOutput(__instance);
                    __result = output;
                    return false; // 跳过原版逻辑
                }
            }
            return true; // 继续原版逻辑
        }
    }

    /// <summary>
    /// 生体发电机建筑销毁时清理输出记录
    /// </summary>
    [HarmonyPatch(typeof(Building), nameof(Building.Destroy))]
    [QingPatchOwner("Content")]
    internal static class Patch_Building_Destroy
    {
        public static void Prefix(Building __instance)
        {
            if (__instance is Building_BioGenerator or Building_BasicBioBattery)
            {
                CompPowerTrader comp = __instance.GetComp<CompPowerTrader>();
                Patch_CompPowerTrader_PowerOutput.ClearBioGeneratorOutput(comp);
            }
        }
    }
}

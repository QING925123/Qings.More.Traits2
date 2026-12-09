using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits.Patches
{
    /// <summary>
    /// 殖民者栏容器角色过滤器 —— 共享状态与判定逻辑
    ///
    /// 【要解决的原始问题】
    /// 原版 ColonistBar.CheckRecacheEntries() 取名单的来源是 map.mapPawns.FreeColonists，
    /// 而 FreeColonists 底层遍历的是 MapPawns.AllPawns = pawnsSpawned + AllPawnsUnspawned。
    /// AllPawnsUnspawned 会扫描「地图上所有 IThingHolder 建筑（ThingRequestGroup.ThingHolder）」
    /// 所持有的 Pawn —— 也就是说：只要角色被 QING 的容器建筑装走（despawn 后仍躺在容器里），
    /// 它就依然算作 FreeColonists，殖民者栏就会继续绘制它的头像，白白占用顶部栏位空间。
    ///
    /// 生体发电机 / 基础生体电池等 Building_ContainerBase&lt;Pawn&gt; 子类正是这种容器建筑。
    ///
    /// 【为什么用「作用域标记」而不是直接改写 FreeColonists】
    /// mapPawns.FreeColonists 被警报、饮食、意识形态等大量系统共用，
    /// 若在属性层面做全局过滤，会连带影响这些系统，风险不可控。
    /// 因此这里只在「殖民者栏重算名单」的那一瞬间开启过滤，
    /// 把影响面严格锁死在 ColonistBar.CheckRecacheEntries 内部，
    /// 其余任何时刻的 FreeColonists 调用都原样返回，零副作用。
    ///
    /// 【刷新时机】
    /// 角色进/出容器时，原版会走 MapPawns.RegisterPawn / DeRegisterPawn
    /// → DoListChangedNotifications() → Find.ColonistBar.MarkColonistsDirty()，
    /// 于是殖民者栏会自动重算，过滤效果立即生效（进容器头像消失、出容器头像恢复）。
    /// </summary>
    internal static class Qing_ColonistBarContainerFilter
    {
        /// <summary>
        /// 是否正处于「殖民者栏重算名单」的作用域内。
        /// 仅在 ColonistBar.CheckRecacheEntries 执行期间为 true。
        /// </summary>
        internal static bool InColonistBarRecache;

        /// <summary>
        /// 判定该角色是否被 QING 的容器建筑（Building_ContainerBase&lt;Pawn&gt; 子类）持有。
        ///
        /// Pawn.ParentHolder 返回的是角色当前所在的 IThingHolder，
        /// 被装入容器后即为容器建筑本身（其 innerContainer 的 Owner）。
        /// 使用基类泛型判定而非枚举具体类型：日后新增任何装 Pawn 的容器建筑都会自动命中。
        /// </summary>
        internal static bool IsHeldByQingContainer(Pawn pawn)
        {
            // 防御性空值检查：FreeColonists 理论上不含 null，但绝不冒 NullReferenceException 的险
            if (pawn == null) return false;
            return pawn.ParentHolder is Building_ContainerBase<Pawn>;
        }
    }

    /// <summary>
    /// 补丁一：在殖民者栏重算名单期间打开/关闭过滤作用域标记。
    ///
    /// 用 Prefix 置 true、Finalizer 置 false：
    /// 之所以不用 Postfix 复位的，是因为一旦 CheckRecacheEntries 内部抛异常，
    /// Postfix 不会执行，标记会永久留在 true 上，导致此后所有 FreeColonists 调用都被过滤
    /// —— 那就是彻头彻尾的全局副作用。Finalizer 在 finally 语义下必定执行，可杜绝这一残留。
    /// </summary>
    [HarmonyPatch(typeof(ColonistBar), "CheckRecacheEntries")]
    [QingPatchOwner("UI")]
    internal static class Patch_ColonistBar_RecacheScopeFlag
    {
        /// <summary>进入方法体前开启作用域</summary>
        [HarmonyPrefix]
        public static void Prefix()
        {
            Qing_ColonistBarContainerFilter.InColonistBarRecache = true;
        }

        /// <summary>无论正常返回还是异常抛出，都在此关闭作用域</summary>
        [HarmonyFinalizer]
        public static void Finalizer()
        {
            Qing_ColonistBarContainerFilter.InColonistBarRecache = false;
        }
    }

    /// <summary>
    /// 补丁二：在作用域内过滤掉「躺在 QING 容器建筑里」的角色。
    ///
    /// 仅当作用域标记为 true 时才替换返回值；其余时刻直接原样返回，
    /// 因此本补丁对游戏其他任何系统都不产生影响。
    /// </summary>
    [HarmonyPatch(typeof(MapPawns), nameof(MapPawns.FreeColonists), MethodType.Getter)]
    [QingPatchOwner("UI")]
    internal static class Patch_MapPawns_FreeColonists_Filter
    {
        public static void Postfix(ref List<Pawn> __result)
        {
            // 非殖民者栏重算场景 → 完全不干预
            if (!Qing_ColonistBarContainerFilter.InColonistBarRecache) return;
            if (__result == null || __result.Count == 0) return;

            // 绝大部分地图上并没有角色躺在容器里，先做一次廉价探测，
            // 命中前不分配任何集合，避免给每次殖民者栏重算都带来无谓的 GC
            int firstHidden = -1;
            for (int i = 0; i < __result.Count; i++)
            {
                if (Qing_ColonistBarContainerFilter.IsHeldByQingContainer(__result[i]))
                {
                    firstHidden = i;
                    break;
                }
            }
            if (firstHidden < 0) return;

            // 确实存在隐藏目标 → 构建过滤后的新列表（不就地修改共享缓存列表）
            List<Pawn> filtered = new List<Pawn>(__result.Count);
            for (int i = 0; i < __result.Count; i++)
            {
                Pawn pawn = __result[i];
                if (!Qing_ColonistBarContainerFilter.IsHeldByQingContainer(pawn))
                {
                    filtered.Add(pawn);
                }
            }

            __result = filtered;
        }
    }
}

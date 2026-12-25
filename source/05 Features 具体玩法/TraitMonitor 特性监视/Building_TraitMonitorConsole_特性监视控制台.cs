using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 特性监视控制台 - 建筑
    ///
    /// 玩家建造后，与建筑交互会打开「特性监视窗口」，
    /// 窗口中按 殖民者 / 敌人 / 访客 三个标签分类展示地图上角色的
    /// 头像、姓名、最高稀有度与所携带的特性，支持稀有度筛选、关键字搜索与 ⭐ 标记。
    /// 点击条目可跳转定位。
    ///
    /// 电力消耗 300W 由 XML（CompProperties_Power）配置；
    /// 无电力时禁用交互按钮。
    ///
    /// ── 性能与健壮性约定 ──
    /// 1. Gizmo 图标走静态缓存，不再每帧调用 ContentFinder（该调用在 GetGizmos 每帧执行路径上）；
    /// 2. 断电时的按钮文字与提示区分开：按钮显示「无电力」，description 里给出断电原因，
    ///    避免玩家把「不可点」误判成模组 bug；
    /// 3. 打开窗口时把本建筑登记到窗口上，建筑被拆除 / 断电时窗口能自行关闭并给出提示。
    /// </summary>
    [StaticConstructorOnStartup]
    public class Building_TraitMonitorConsole : Building
    {
        /// <summary>
        /// Gizmo 图标静态缓存。
        /// ContentFinder 每次调用都会做一次字典查找与路径解析，而 GetGizmos 是每帧被选中的建筑都会走一遍的路径，
        /// 因此这里只解析一次；纹理不存在时返回 null，Gizmo 会自动省略图标而不是抛异常。
        /// </summary>
        private static readonly Texture2D GizmoIcon = ContentFinder<Texture2D>.Get("UI/Icons/Telescope", false);

        #region Gizmo交互

        public override IEnumerable<Gizmo> GetGizmos()
        {
            // 先输出原版基础 Gizmo（选中、拆除等）
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            // 供电检查：无 CompPowerTrader（例如未配置）时视为可用的连通状态
            CompPowerTrader power = GetComp<CompPowerTrader>();
            bool hasPower = power == null || power.PowerOn;

            Command_Action cmd = new()
            {
                defaultLabel = hasPower
                    ? "QING_TraitMonitorConsole_OpenLabel".Translate()
                    : "QING_TraitMonitorConsole_NoPowerLabel".Translate(),
                defaultDesc = BuildGizmoDescription(hasPower),
                icon = GizmoIcon,
                action = OpenMonitorWindow,
            };

            if (!hasPower)
            {
                // 无电时禁用并给出原因提示
                cmd.Disable("QING_TraitMonitorConsole_NoPower".Translate());
            }

            yield return cmd;
        }

        /// <summary>
        /// 拼接 Gizmo 描述：基础说明 + 本图范围内已标记角色数量。
        /// 计数只遍历「已标记集合」（通常个位数）而非全图角色，开销可忽略。
        /// </summary>
        private string BuildGizmoDescription(bool hasPower)
        {
            string desc = hasPower
                ? "QING_TraitMonitorConsole_OpenDesc".Translate()
                : "QING_TraitMonitorConsole_NoPowerDesc".Translate();

            int markedCount = CountMarkedPawnsOnSameMap();

            if (markedCount > 0)
            {
                // 【1.7 陷阱】显式 ToString()：`string + TaggedString` 的 op_Addition 会连带
                // 把 desc 里原有的富文本标签一起 StripTags()。当前翻译无标签，但注释模板一旦
                // 加 <color> 就会整体掉色，此处按规范先堵住。见 AGENTS.md §2.5 ⑦。
                desc += "\n\n" + "QING_TraitMonitorConsole_MarkedOnMap".Translate(markedCount).ToString();
            }

            return desc;
        }

        /// <summary>统计本建筑所在地图上「属于本建筑阵营一侧」的已标记角色数量</summary>
        private int CountMarkedPawnsOnSameMap()
        {
            Map map = Map;
            if (map == null)
            {
                return 0;
            }

            GameComponent_PawnMark manager = GameComponent_PawnMark.Get();
            if (manager == null || manager.Count == 0)
            {
                return 0;
            }

            List<Pawn> buffer = [];
            int total = manager.GetAll(buffer);
            if (total == 0)
            {
                return 0;
            }

            Faction selfFaction = Faction;
            int count = 0;

            for (int i = 0; i < buffer.Count; i++)
            {
                Pawn pawn = buffer[i];
                if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned || pawn.Map != map)
                {
                    continue;
                }

                // 阵营为空（例如野化动物）时按「玩家一侧」处理，与窗口的分类口径保持一致
                if (selfFaction == null || pawn.Faction == selfFaction)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>打开特性监视窗口（避免重复打开同一窗口，并把本建筑登记给窗口用于失效自检）</summary>
        private void OpenMonitorWindow()
        {
            if (Find.CurrentMap == null)
            {
                return;
            }

            // 已打开则把控制台切换到当前这台，而不是叠加第二个窗口
            Window_TraitMonitorConsole existing = Find.WindowStack.WindowOfType<Window_TraitMonitorConsole>();
            if (existing != null)
            {
                existing.BindConsole(this);
                return;
            }

            Window_TraitMonitorConsole window = new();
            window.BindConsole(this);
            Find.WindowStack.Add(window);
        }

        #endregion
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 任务人口判定空引用防护
    ///
    /// 修复问题（玩家实测崩溃链，1.7 反编译逐帧核对）：
    ///   NaturalRandomQuestChooser.ChooseNaturalRandomQuest
    ///   → StorytellerUtilityPopulation.get_AdjustedPopulationIncludingQuests   // 无条件遍历所有任务
    ///   → Quest.get_IncreasesPopulation
    ///   → QuestPart_PawnsArrive.get_IncreasesPopulation
    ///   → PawnsArriveQuestPartUtility.IncreasesPopulation                      // 对 null 集合 / null 元素零防御
    ///
    /// 结论：只要存档里存在一个 pawns 为 null（或列表内含 null 元素）的任务 part，
    /// 整条「自然随机任务」选择通路都会抛 NullReferenceException。
    /// 这不只影响本 Mod 的「清剿令」（密文猎手），原版叙事者自己的自然随机任务同样会崩，
    /// 本 Mod 只是恰好从这条路径经过、把异常记录成了「奖励执行异常」。
    ///
    /// 防护分四层，全部只读/自愈，不删除、不改写玩家的任务：
    ///   ① get_IncreasesPopulation 前缀：就地自愈（补空表 / 清 null 元素）—— 覆盖判定路径
    ///   ② get_QuestLookTargets 前缀：同一份脏数据也会喂给任务 UI / 地图标记，提前清理
    ///   ③ PawnsArriveQuestPartUtility.IncreasesPopulation 前缀：数据健康时放行原版，
    ///      仅在检测到空引用时接管并复刻原版判定（覆盖 SpawnThing / DropPods / GiveNearPawn /
    ///      GiveToCaravan / JoinPlayer 这几个 pawns 为 private 字段、无法就地清理的 part）
    ///   ④ ExposeData 终结器：读档 PostLoadInit 阶段原版 pawns.RemoveAll(...) 遇到 null 列表同样会崩，
    ///      这里吞掉该空引用异常并顺手修复，保证存档能正常载入
    ///
    /// 注意：本补丁不修 1.6（1.6 分支已冻结），也不碰 1.7 里任何 XML/Def。
    /// </summary>
    public static class Patch_任务人口判定空引用防护
    {
        /// <summary>
        /// 一次性日志标记：同一局里只警告一次，避免每 tick 刷屏
        /// </summary>
        private static bool warnedOnce;

        /// <summary>
        /// 把 QuestPart_PawnsArrive.pawns 恢复成「非 null 且不含 null 元素」的干净列表。
        /// 列表健康时只做一次快扫，不产生任何分配；只有发现脏数据才 RemoveAll。
        /// </summary>
        private static void RepairPawnsList(QuestPart_PawnsArrive part)
        {
            if (part == null) return;

            List<Pawn> pawns = part.pawns;
            if (pawns == null)
            {
                // 原版字段初始化器保证新实例非 null，走到这里说明是加载/第三方 Mod 遗留的脏数据
                part.pawns = new List<Pawn>();
                return;
            }

            if (pawns.Count == 0) return;

            // 快扫：绝大多数任务列表是健康的，先判断再清理
            bool hasNull = false;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (pawns[i] == null)
                {
                    hasNull = true;
                    break;
                }
            }

            if (hasNull)
            {
                pawns.RemoveAll(p => p == null);
            }
        }

        /// <summary>
        /// 记录一次警告：告诉玩家（和维护者）这是存档里既有任务的数据问题，不是新生成的错误
        /// </summary>
        private static void WarnOnce()
        {
            if (warnedOnce) return;
            warnedOnce = true;
            LogUtil.Warning(
                "[QING_Traits] 检测到任务数据含空引用（某个任务的 PawnsArrive / DropPods 等 part 的小人列表里有 null）。" +
                "该数据来自存档中既有任务（原版或其它 Mod 遗留），原版自然随机任务选择器会因此抛出 " +
                "NullReferenceException；本 Mod 已按「不增加人口」安全处理，任务生成继续。");
        }

        /// <summary>
        /// ① 人口判定前先修好 QuestPart_PawnsArrive 自己的公开列表
        /// </summary>
        [HarmonyPatch(typeof(QuestPart_PawnsArrive), "get_IncreasesPopulation")]
        [QingPatchOwner("Core")]
        private static class PawnsArriveIncreasesPopulation_Prefix_Patch
        {
            [HarmonyPrefix]
            private static void Prefix(QuestPart_PawnsArrive __instance)
            {
                RepairPawnsList(__instance);
            }
        }

        /// <summary>
        /// ② 任务 UI / 地图标记枚举 QuestLookTargets 前同样先修列表
        /// （属性 getter 返回的是迭代器，前缀在进入 getter 时即执行，早于内部枚举）
        /// </summary>
        [HarmonyPatch(typeof(QuestPart_PawnsArrive), "get_QuestLookTargets")]
        [QingPatchOwner("Core")]
        private static class PawnsArriveQuestLookTargets_Prefix_Patch
        {
            [HarmonyPrefix]
            private static void Prefix(QuestPart_PawnsArrive __instance)
            {
                RepairPawnsList(__instance);
            }
        }

        /// <summary>
        /// ③ 原版人口判定工具方法兜底
        ///
        /// 原版实现（1.7 实测）：
        ///   foreach (Pawn current in pawns)
        ///     if (current.RaceProps.Humanlike &amp;&amp; !current.Destroyed &amp;&amp;
        ///         (current.Faction == Faction.OfPlayer || current.IsPrisonerOfColony ||
        ///          current.Downed || joinPlayer || makePrisoners))
        ///       return true;
        ///   return false;
        ///
        /// 这里只在「集合为 null」或「列表含 null / RaceProps 为 null 的元素」时接管，
        /// 健康数据一律 return true 放行原版，正常局零行为差异。
        /// </summary>
        [HarmonyPatch(typeof(PawnsArriveQuestPartUtility), nameof(PawnsArriveQuestPartUtility.IncreasesPopulation))]
        [QingPatchOwner("Core")]
        private static class IncreasesPopulation_Prefix_Patch
        {
            [HarmonyPrefix]
            private static bool Prefix(
                IEnumerable<Pawn> pawns,
                bool joinPlayer,
                bool makePrisoners,
                ref bool __result)
            {
                // 集合本身是空引用：原版会在这里直接 NRE，按「不增加人口」处理
                if (pawns == null)
                {
                    __result = false;
                    return false;
                }

                // 快扫：数据健康就完全交回原版
                bool hasBroken = false;
                foreach (Pawn p in pawns)
                {
                    if (p == null || p.RaceProps == null)
                    {
                        hasBroken = true;
                        break;
                    }
                }

                if (!hasBroken) return true;

                // 异常数据才接管：复刻原版判定顺序，仅跳过空元素，保持结果语义一致
                foreach (Pawn p in pawns)
                {
                    if (p == null || p.RaceProps == null) continue;

                    if (p.RaceProps.Humanlike && !p.Destroyed &&
                        (p.Faction == Faction.OfPlayer || p.IsPrisonerOfColony ||
                         p.Downed || joinPlayer || makePrisoners))
                    {
                        __result = true;
                        WarnOnce();
                        return false;
                    }
                }

                __result = false;
                WarnOnce();
                return false;
            }
        }

        /// <summary>
        /// ④ 读档收尾防护
        ///
        /// 原版 QuestPart_PawnsArrive.ExposeData 在 PostLoadInit 直接调用
        ///   pawns.RemoveAll(x => x == null);
        /// 没有 null 列表检查，脏存档会在这里崩、整局读不进去。
        /// 终结器只吞 NullReferenceException，修复列表后让读档流程继续；
        /// 其它异常原样抛回，不掩盖真正的问题。
        /// </summary>
        [HarmonyPatch(typeof(QuestPart_PawnsArrive), "ExposeData")]
        [QingPatchOwner("Core")]
        private static class PawnsArriveExposeData_Finalizer_Patch
        {
            [HarmonyFinalizer]
            private static Exception Finalizer(Exception __exception, QuestPart_PawnsArrive __instance)
            {
                if (__exception == null) return null;

                // 仅处理空引用异常，其余异常正常抛出
                if (__exception is NullReferenceException && __instance != null)
                {
                    RepairPawnsList(__instance);
                    return null; // 返回 null 表示吞掉异常，让存档初始化继续
                }

                return __exception;
            }
        }
    }
}

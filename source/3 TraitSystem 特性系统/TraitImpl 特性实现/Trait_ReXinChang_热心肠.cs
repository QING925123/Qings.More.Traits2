using System;
using HarmonyLib;
using RimWorld;
using Verse;
using QING_Traits.PatchSystem;

namespace QING_Traits
{
    /// <summary>
    /// 特性：热心肠
    /// 
    /// 效果：
    /// 1. 每天自动找殖民地中关系最差的友方角色深谈一次
    /// 2. 如果还不够熟悉，尝试建立交情（好感度 >= 80 或已有亲密关系时跳过）
    /// 3. 被交谈者获得 +3 心情，持续 1 天（可叠加 3 层）
    /// 
    /// 实现方式：Harmony Postfix 挂接 Pawn_InteractionsTracker.InteractionsTrackerTickInterval
    /// </summary>
    public static class Trait_ReXinChang
    {
        // ── 缓存区 ──────────────────────────────────────────────

        /// <summary>
        /// 从 InterationsTracker 获取 Pawn 的 FieldRef（零反射开销）
        /// </summary>
        private static readonly AccessTools.FieldRef<Pawn_InteractionsTracker, Pawn> pawnRef =
            AccessTools.FieldRefAccess<Pawn_InteractionsTracker, Pawn>("pawn");

        /// <summary>
        /// 缓存热心肠特性定义，避免运行时反复查 DefDatabase
        /// </summary>
        private static readonly TraitDef rxcTraitDef;

        /// <summary>
        /// 判定"已结交"的好感度阈值
        /// RimWorld 中好感度范围 -100 ~ 100，80 以上视为深厚友谊
        /// </summary>
        private const int FriendOpinionThreshold = 80;

        static Trait_ReXinChang()
        {
            rxcTraitDef = QING_TraitsDefOf.QING_RXC;
        }

        // ── 高性能预检 ──────────────────────────────────────────

        /// <summary>
        /// 快速判断殖民地是否有热心肠
        /// 使用 QING_TraitCache 的殖民地级缓存，避免遍历所有角色
        /// </summary>
        private static bool HasTraitInColony()
        {
            return QING_TraitCache.HasTraitInColony("QING_RXC");
        }

        // ── Harmony 补丁 ───────────────────────────────────────

        /// <summary>
        /// 挂接 InterationsTrackerTickInterval（每 ~60 帧触发一次）
        /// 用 IsHashIntervalTick 控制为每天（60000 帧）执行一次
        /// </summary>
        [HarmonyPatch(typeof(Pawn_InteractionsTracker), "InteractionsTrackerTickInterval")]
        [QingPatchOwner("Trait")]
        public static class InteractionsTrackerTickInterval_Patch
        {
            /// <summary>
            /// 热心肠的日常社交行为：每天一次深谈 + 结交 + 赠予心情
            /// </summary>
            [HarmonyPostfix]
            public static void Postfix(Pawn_InteractionsTracker __instance, int delta)
            {
                try
                {
                    // ── 第 1 层过滤：全局快速跳过 ──
                    if (!HasTraitInColony() || rxcTraitDef == null) return;

                    // ── 第 2 层过滤：获取 Pawn 并检查特性 ──
                    Pawn pawn = pawnRef(__instance);
                    if (pawn == null || pawn.story?.traits == null) return;
                    if (!pawn.story.traits.HasTrait(rxcTraitDef)) return;

                    // ── 第 3 层过滤：频率控制（每天最多一次） ──
                    if (!pawn.IsHashIntervalTick(60000, delta)) return;

                    // ── 第 4 层过滤：状态检查 ──
                    if (!pawn.Spawned || pawn.Map == null) return;
                    if (pawn.Downed || pawn.Dead) return;
                    if (pawn.IsSlave || pawn.IsPrisoner) return;

                    // ── 核心逻辑 ──

                    // 找关系最差的友方人类角色
                    Pawn target = FindWorstFriend(pawn);
                    if (target == null) return;

                    // 1. 深谈 —— 谈心本身就有社交价值
                    bool talked = pawn.interactions.TryInteractWith(target, InteractionDefOf.DeepTalk);
                    if (!talked) return; // 深谈未成功（对方忙碌/距离等）则跳过本次

                    // 2. 如果还不够熟悉，尝试建立交情
                    if (!IsAlreadyCloseFriend(pawn, target))
                    {
                        pawn.interactions.TryInteractWith(target, InteractionDefOf.BuildRapport);
                    }

                    // 3. 给目标添加临时心情增益（+3，持续 1 天）
                    if (target.needs?.mood?.thoughts?.memories != null)
                    {
                        Thought_Memory thought = (Thought_Memory)ThoughtMaker.MakeThought(
                            QING_TraitsDefOf.QING_T_WarmHeart);
                        target.needs.mood.thoughts.memories.TryGainMemory(thought);
                    }
                }
                catch (Exception ex)
                {
                    LogUtil.Error($"[QING_Traits] 热心肠特性发生错误: {ex.Message}\n{ex.StackTrace}");
                }
            }

            // ── 辅助方法 ───────────────────────────────────────

            /// <summary>
            /// 遍历地图上所有己方角色，找到与热心肠关系最差的那个
            /// </summary>
            /// <param name="pawn">热心肠角色</param>
            /// <returns>关系最差的友方角色，若无可选则返回 null</returns>
            private static Pawn FindWorstFriend(Pawn pawn)
            {
                Pawn worstPawn = null;
                int worstOpinion = 101; // 初始值超过 RimWorld 好感度上限（100）

                foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
                {
                    // 自我排除
                    if (other == pawn) continue;
                    // 必须是人类
                    if (!other.RaceProps.Humanlike) continue;
                    // 必须同一阵营（友方）
                    if (other.Faction != pawn.Faction) continue;
                    // 不能是倒地或死亡
                    if (other.Downed || other.Dead) continue;
                    // 必须有自己的故事组件（防止无story的异常pawn）
                    if (other.story == null) continue;

                    int opinion = pawn.relations.OpinionOf(other);
                    if (opinion < worstOpinion)
                    {
                        worstOpinion = opinion;
                        worstPawn = other;
                    }
                }

                return worstPawn;
            }

            /// <summary>
            /// 判断两人是否已经是密友关系
            /// 
            /// 判定条件（满足任一即可）：
            /// 1. 好感度 ≥ 80
            /// 2. 存在恋人/配偶/羁绊等直接关系
            /// </summary>
            private static bool IsAlreadyCloseFriend(Pawn pawn, Pawn target)
            {
                // 好感度足够高
                if (pawn.relations.OpinionOf(target) >= FriendOpinionThreshold)
                    return true;

                // 存在直接亲密关系
                // 注意：原版 PawnRelationDefOf 并没有"朋友(Friend)"这个 Def
                // （"朋友"只是基于好感度的概念，不是 DirectRelation），
                // 上面的好感度阈值判断已经覆盖了"密友"语义，
                // 因此这里只检查真实存在的关系 Def：恋人 / 配偶 / 羁绊
                if (pawn.relations.DirectRelationExists(PawnRelationDefOf.Lover, target))
                    return true;
                if (pawn.relations.DirectRelationExists(PawnRelationDefOf.Spouse, target))
                    return true;
                if (pawn.relations.DirectRelationExists(PawnRelationDefOf.Bond, target))
                    return true;

                return false;
            }
        }
    }
}

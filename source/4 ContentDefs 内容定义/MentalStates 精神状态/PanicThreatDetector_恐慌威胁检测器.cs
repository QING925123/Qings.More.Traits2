using RimWorld;
using Verse;
using Verse.AI;

namespace QING_Traits.MentalStates
{
    /// <summary>
    /// 恐慌威胁类型：描述「什么样的事物会让角色恐慌」。
    /// 以后要新增一种恐慌，先在这里追加一个成员，再到 PanicThreatDetector.Detect 里补上对应分支。
    /// </summary>
    public enum PanicThreatKind
    {
        /// <summary>野生动物：附近的无阵营野兽，或正处于激怒状态的动物。</summary>
        WildAnimal = 0,

        /// <summary>战斗威胁：自己正在攻击，或半径内存在敌对且尚能战斗的角色。</summary>
        Combat = 1,

        /// <summary>异象实体：Anomaly DLC 的金属怪形、蹒跚者等（需要 DLC 激活）。</summary>
        AnomalyEntity = 2,

        /// <summary>明火：视线可达范围内存在燃烧的火焰（口径与原版恐火基因完全一致）。</summary>
        Fire = 3,

        /// <summary>幽闭空间：身处狭小且完全封闭的室内。本类型不使用检测半径，房间大小由常量决定。</summary>
        Confinement = 4,
    }

    /// <summary>
    /// 恐慌威胁检测器（静态工具类）。
    ///
    /// 【为什么独立成一个类】
    /// 改造前，「附近有没有威胁」这段判断在 MentalState 与 MentalStateWorker 里各存了一份，
    /// 三个恐慌合计 6 份逐字重复的代码。现在全部收敛到这里，
    /// 状态类与工作器类共享同一个检测结果，不会再出现两处条件写歪、触发与维持判据对不上的情况。
    ///
    /// 【性能约定】
    /// 所有检测都只在角色的 200 tick 周期（约 3.3 秒）里被调用，不在逐帧热路径上。
    /// 内部刻意避开 LINQ：GenRadial.RadialDistinctThingsAround 返回的序列本身已经对多格物体去重，
    /// 再套一层 .OfType&lt;Pawn&gt;().Distinct&lt;Pawn&gt;() 只会白白多出两个迭代器和一个 HashSet 的堆分配。
    ///
    /// 唯一显著更贵的是火焰检测：它照抄原版恐火基因的口径，要在 19.9 格（约 1245 个格子）内
    /// 逐格做视线判定。这是原版恐火基因自己的既定成本，且同样只在 200 tick 周期里跑。
    /// 若将来发现性能吃紧，优先调小它的半径或降低调用频率。
    /// </summary>
    public static class PanicThreatDetector
    {
        /// <summary>
        /// 「幽闭空间」的房间格数上限。
        /// 30 格约等于内部 5×6 的房间，连原版标准卧室（内部约 20 格以上）也会被判为幽闭，
        /// 只有真正宽敞的空间才不至于让人喘不过气。
        /// 想让幽闭恐惧更难触发，把这个值调小即可。
        /// </summary>
        public const int ConfinedCellThreshold = 30;

        /// <summary>
        /// 统一的威胁检测入口。
        /// </summary>
        /// <param name="kind">要检测的威胁类型</param>
        /// <param name="pawn">待检测的角色</param>
        /// <param name="radius">检测半径（单位：格）</param>
        /// <returns>该角色周围是否存在这类威胁</returns>
        public static bool Detect(PanicThreatKind kind, Pawn pawn, float radius)
        {
            // 防御性检查：任何一环缺失都直接判为「没有威胁」。
            // 恐慌是纯负面状态，宁可不触发，也不要抛 NullReferenceException 把整局游戏拖垮。
            if (pawn == null || !pawn.SpawnedOrAnyParentSpawned)
            {
                return false;
            }

            switch (kind)
            {
                case PanicThreatKind.WildAnimal:
                    return NearWildAnimal(pawn, radius);

                case PanicThreatKind.Combat:
                    return InCombat(pawn, radius);

                case PanicThreatKind.AnomalyEntity:
                    return NearAnomalyEntity(pawn, radius);

                case PanicThreatKind.Fire:
                    return NearFire(pawn, radius);

                case PanicThreatKind.Confinement:
                    return InConfinement(pawn, radius);

                default:
                    // 走到这里说明有人往枚举里加了成员却忘了补分支。
                    // 打一条警告而不是静默返回 false，方便在日志里当场发现。
                    LogUtil.Warning($"[QING_Traits] 恐慌威胁检测器未实现该类型：{kind}，已按「无威胁」处理。");
                    return false;
            }
        }

        /// <summary>
        /// 附近是否有野生动物。
        ///
        /// 判定标准（与改造前保持一致）：
        /// 种族必须是动物，且「没有阵营」或「正处于激怒精神状态」。
        /// 也就是说玩家自己驯化的、安分守己的动物不会触发恐慌。
        /// </summary>
        public static bool NearWildAnimal(Pawn pawn, float radius)
        {
            Map map = pawn?.MapHeld;
            if (map == null)
            {
                return false;
            }

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, map, radius, true))
            {
                if (thing is Pawn other
                    && other.RaceProps != null
                    && other.RaceProps.Animal
                    && (other.Faction == null || other.InAggroMentalState))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 角色是否身处战斗之中。
        ///
        /// 判定标准（与改造前保持一致）：
        /// 1. 当前工作就是近战攻击或定点攻击；或
        /// 2. 半径内存在「与自己敌对、已生成、未倒地、未死亡」的角色。
        /// </summary>
        public static bool InCombat(Pawn pawn, float radius)
        {
            Map map = pawn?.MapHeld;
            if (map == null)
            {
                return false;
            }

            // 正在抡拳头或者正在瞄准，这本身就是最直接的「在战斗」证据
            Job curJob = pawn.CurJob;
            if (curJob != null && (curJob.def == JobDefOf.AttackMelee || curJob.def == JobDefOf.AttackStatic))
            {
                return true;
            }

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, map, radius, true))
            {
                if (thing is Pawn other
                    && other.HostileTo(pawn)
                    && other.Spawned
                    && !other.Downed
                    && !other.Dead)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 附近是否有异象实体（Anomaly DLC）。
        ///
        /// 判定标准（与改造前保持一致）：RaceProps.IsAnomalyEntity 为真。
        /// 覆盖金属怪形、蹒跚者、嵌合兽等全部异象实体。
        /// </summary>
        public static bool NearAnomalyEntity(Pawn pawn, float radius)
        {
            Map map = pawn?.MapHeld;
            if (map == null)
            {
                return false;
            }

            // DLC 没激活时 IsAnomalyEntity 恒为 false，
            // 提前返回可以省掉一次整圈的半径遍历
            if (!QING_Traits.Utilities.ModDetectionUtility.IsAnomalyActive)
            {
                return false;
            }

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(pawn.PositionHeld, map, radius, true))
            {
                if (thing is Pawn other && other.RaceProps != null && other.RaceProps.IsAnomalyEntity)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 视线范围内是否有明火。
        ///
        /// 【口径来源】本方法逐行照搬原版恐火基因（Biotech 的 FireTerror）的判定，
        /// 见 Verse/RimWorld 的 ThoughtWorker_Pyrophobia.NearFire：
        ///   1. 以角色所在格为中心，取半径以内全部格子（GenRadial.NumCellsInRadius + RadialPattern）；
        ///   2. 每个格子必须同时满足：在地图内、没有被迷雾遮住、
        ///      以及从角色位置到该格「视线可达」（GenSight.LineOfSight，skipFirstCell: true）
        ///      —— 隔着墙的火不算数，角色得真的能看见才会怕；
        ///   3. 用原版 FireUtility.ContainsStaticFire 判断该格有没有火。
        ///
        /// 之所以严丝合缝地抄原版，是为了让「火焰恐惧」特质和「恐火基因」对同一堆火的反应范围一致：
        /// 原版恐火基因的半径常量为 FireRadius = 19.9f，注册表里填的就是这个数。
        /// </summary>
        /// <param name="radius">检测半径；火焰恐惧传 19.9f 以对齐恐火基因</param>
        public static bool NearFire(Pawn pawn, float radius)
        {
            Map map = pawn?.MapHeld;
            if (map == null)
            {
                return false;
            }

            IntVec3 position = pawn.PositionHeld;
            int cellCount = GenRadial.NumCellsInRadius(radius);

            for (int i = 0; i < cellCount; i++)
            {
                // RadialPattern[0] 就是角色脚下这一格，所以贴脸的火同样会被算进来
                IntVec3 cell = position + GenRadial.RadialPattern[i];

                if (cell.InBounds(map)
                    && !cell.Fogged(map)
                    && GenSight.LineOfSight(position, cell, map, skipFirstCell: true)
                    && cell.ContainsStaticFire(map))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 角色是否身处幽闭空间。
        ///
        /// 四个条件同时满足才算数：
        /// 1. 所在格属于一个「正经房间」（Room.ProperRoom：不贴地图边缘、且含有普通区域），
        ///    以此排除地图边缘的露天区域和尚未成形的小角落；
        /// 2. 房间不是门洞（Room.IsDoorway）——站在门口张望不算被关起来；
        /// 3. 房间格数不超过 <see cref="ConfinedCellThreshold"/>（当前为 30 格）；
        /// 4. 房间完全有顶（Room.OpenRoofCount == 0）——没有屋顶的围墙小院是露天的，不构成幽闭。
        ///
        /// 两个实现细节：
        /// - 格数检查刻意排在 OpenRoofCount 之前：后者需要统计整个房间的屋顶，
        ///   大房间应当尽早返回，省掉这次遍历；
        /// - 本检测与距离无关，<paramref name="radius"/> 只是为统一签名而保留。
        /// </summary>
        public static bool InConfinement(Pawn pawn, float radius)
        {
            // 本检测不依赖距离，显式丢弃参数，表明这是有意为之而不是漏用
            _ = radius;

            if (pawn == null || !pawn.Spawned)
            {
                return false;
            }

            Room room = pawn.Position.GetRoom(pawn.Map);
            if (room == null || !room.ProperRoom || room.IsDoorway)
            {
                return false;
            }

            if (room.CellCount > ConfinedCellThreshold)
            {
                return false;
            }

            // 必须完全有顶：露天的围墙小院不该让人产生幽闭恐惧
            return room.OpenRoofCount == 0;
        }
    }
}

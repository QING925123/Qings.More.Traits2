using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 病娇执念全局管理器
    /// 附加在游戏上的组件（GameComponent级别）
    /// 
    /// 核心职责：
    /// 1. 全局定期检测所有执念状态的有效性
    /// 2. 被执念目标死亡时：清理Hediff + 刷新施法者技能
    /// 3. 施法者（病娇）死亡时：清理其施加的所有执念
    /// </summary>
    public class GameComponent_BJ_执念管理器 : GameComponent
    {
        public GameComponent_BJ_执念管理器() { }

        public GameComponent_BJ_执念管理器(Game _) { }

        #region 单例模式：自动注册与获取

        // 不静态持有上一局的管理器及其目标集合。
        public static GameComponent_BJ_执念管理器 Instance
        {
            get
            {
                var game = Current.Game;
                if (game == null) return null;
                var manager = game.GetComponent<GameComponent_BJ_执念管理器>();
                if (manager != null) return manager;
                manager = new GameComponent_BJ_执念管理器(game);
                game.components.Add(manager);
                return manager;
            }
        }

        #endregion

        #region 执念反向索引（O(1) 查询：病娇 → 执念目标）

        /// <summary>
        /// 执念反向索引：病娇（施法者） → 执念目标
        ///
        /// 为什么需要它？
        /// 原实现中 ThoughtWorker_BJ_Proximity.CurrentStateInternal 每次被调用，
        /// 都要遍历 Find.Maps × map.mapPawns.AllPawns 才能找到"谁被我执念"；
        /// 而情境心情每 100 tick 就会重算一次，多地图大殖民地时开销随规模线性增长。
        ///
        /// 现在的策略：
        /// - 施放技能时写入索引（O(1)）
        /// - 查询时先查索引（O(1) + 少量有效性校验）
        /// - 按目标维护标记集合，读档和每日扫描补齐遗漏
        ///
        /// 使用 ConditionalWeakTable 承载 Pawn 键，避免静态强引用阻止 GC 回收角色。
        /// </summary>
        private static readonly ConditionalWeakTable<Pawn, ObsessionLink> obsessionLinks = new();

        /// <summary>
        /// 索引条目：目标 + 写入时间 + 版本号
        /// target 允许为 null，表示"该时间窗内确认没有执念目标"（负结果缓存，
        /// 避免角色尚无执念目标时每 tick 都做一次全图扫描）
        /// </summary>
        private sealed class ObsessionLink
        {
            public Pawn target;
            public int tick;
            public int version;
        }

        /// <summary>
        /// 只有无目标的查询按时间过期。有效关系每次核对来源。
        /// </summary>
        private const int LINK_CACHE_INTERVAL = 600;

        /// <summary>
        /// 索引版本号：每次新游戏/读档 +1，使所有旧条目自动失效
        /// </summary>
        private static int _linkVersion;

        /// <summary>
        /// 重置执念反向索引（新游戏 / 读档时调用）
        /// </summary>
        public static void ResetObsessionLinks()
        {
            _linkVersion++;
        }

        /// <summary>
        /// 写入/更新索引：记录"caster 的执念目标是 target"
        /// 由执念标记在绑定来源时调用
        /// </summary>
        public static void RegisterObsession(Pawn caster, Pawn target)
        {
            if (caster == null)
                return;

            if (target != null)
                Current.Game?.GetComponent<GameComponent_BJ_执念管理器>()?.holders.Add(target);
            CacheLink(caster, target);
        }

        /// <summary>
        /// 清除指定施法者的执念索引（执念解除、目标死亡时调用）
        /// </summary>
        public static void UnregisterObsession(Pawn caster)
        {
            if (caster == null)
                return;

            obsessionLinks.Remove(caster);
        }

        internal static void MarkRemoved(Pawn caster, Pawn holder)
        {
            if (caster != null && obsessionLinks.TryGetValue(caster, out var link) && link.target == holder)
                UnregisterObsession(caster);
            // 同一目标可能绑定多个施法者。最后一个标记消失才移出维护集合。
            if (holder != null && !HediffComp_BJ_执念标记.HasObsessionMark(holder))
                Current.Game?.GetComponent<GameComponent_BJ_执念管理器>()?.holders.Remove(holder);
        }

        /// <summary>
        /// 命中索引时直接校验目标身上的标记。
        ///
        /// 未命中时只在已登记的目标中按来源查找。
        /// </summary>
        /// <param name="caster">病娇角色</param>
        /// <returns>执念目标，没有则返回 null</returns>
        public static Pawn GetObsessionTarget(Pawn caster)
        {
            using var sample = PerfMonitor.Measure(PerfModule.ObsessionQuery);
            if (caster == null || caster.Destroyed)
                return null;

            int now = GenTicks.TicksGame;

            if (obsessionLinks.TryGetValue(caster, out ObsessionLink link))
            {
                if (link.version == _linkVersion)
                {
                    if (link.target == null && (uint)(now - link.tick) < LINK_CACHE_INTERVAL)
                        return null;

                    // 正结果：校验关系是否仍然有效
                    if (IsLinkStillValid(caster, link.target))
                        return link.target;
                }

                // 过期或已失效 → 移除后重建
                obsessionLinks.Remove(caster);
            }

            var manager = Current.Game?.GetComponent<GameComponent_BJ_执念管理器>();
            if (manager == null) return null;
            Pawn found = manager.FindIndexedTarget(caster);
            CacheLink(caster, found);
            return found;
        }

        /// <summary>
        /// 写入索引条目（内部方法，统一处理版本号与时间戳）
        /// </summary>
        private static void CacheLink(Pawn caster, Pawn target)
        {
            // ConditionalWeakTable 不支持索引器赋值，必须先移除再添加
            obsessionLinks.Remove(caster);
            obsessionLinks.Add(caster, new ObsessionLink
            {
                target = target,
                tick = GenTicks.TicksGame,
                version = _linkVersion
            });
        }

        /// <summary>
        /// 校验索引中的关系是否仍然有效
        /// 判据与全图扫描完全一致：目标身上有执念Hediff 且 执念来源 == 本施法者
        /// </summary>
        private static bool IsLinkStillValid(Pawn caster, Pawn target)
        {
            if (target == null || target.Destroyed || target.Dead)
                return false;

            if (target.health?.hediffSet == null)
                return false;

            HediffDef def = EnsureObsessionDef();
            if (def == null)
                return false;

            if (!target.health.hediffSet.HasHediff(def))
                return false;

            // 按来源精确匹配：目标身上若有残留的其他来源标记，不能误判为"关系仍有效"
            HediffComp_BJ_执念标记 mark = HediffComp_BJ_执念标记.GetObsessionMark(target, caster);
            return mark != null;
        }

        private Pawn FindIndexedTarget(Pawn caster)
        {
            if (!indexReady) DiscoverHolders();
            foreach (Pawn holder in holders)
                if (IsLinkStillValid(caster, holder)) return holder;
            return null;
        }

        /// <summary>
        /// 执念Hediff定义的静态缓存（供不依赖管理器实例的静态查询使用）
        /// 只有解析成功才锁定，避免 Defs 尚未加载时把 null 永久缓存
        /// </summary>
        private static HediffDef cachedObsessionDef;

        private static bool obsessionDefResolved;

        /// <summary>
        /// 获取执念Hediff定义（带静态缓存，只做一次字符串查找）
        /// </summary>
        public static HediffDef EnsureObsessionDef()
        {
            if (!obsessionDefResolved)
            {
                cachedObsessionDef = DefDatabase<HediffDef>.GetNamedSilentFail("QING_Hediff_Obsession");
                obsessionDefResolved = cachedObsessionDef != null;
            }

            return cachedObsessionDef;
        }

        #endregion

        private const int DiscoveryInterval = 60000;
        private readonly HashSet<Pawn> holders = [];
        private readonly List<Pawn> checkBuffer = [];
        private bool indexReady;
        private int lastDiscoveryTick;

        /// <summary>
        /// 执念Hediff定义缓存
        /// </summary>
        private HediffDef obsessionDef;

        /// <summary>
        /// 游戏初始化完成时调用
        /// 缓存Hediff定义
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            // 使用静态缓存获取定义，避免重复的字符串查找
            obsessionDef = EnsureObsessionDef();
        }

        /// <summary>
        /// 新游戏开始时重置运行时索引
        /// </summary>
        public override void StartedNewGame()
        {
            base.StartedNewGame();
            // 新游戏开局：旧存档的索引条目必须失效（thingIDNumber 会重用）
            ResetObsessionLinks();
            DiscoverHolders();
        }

        /// <summary>
        /// 存档加载时重新获取定义引用
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            obsessionDef = EnsureObsessionDef();
            // 读档：索引中的 Pawn 引用与关系需要重建，旧条目一律失效
            ResetObsessionLinks();
            DiscoverHolders();
        }

        #region 统一调度器入口

        /// <summary>
        /// 由 UnifiedTickScheduler 每2500tick调用
        /// 替代原来的 GameComponentTick
        /// </summary>
        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_BJ_执念管理器>()?.DoTickInternal();
        }

        #endregion

        /// <summary>
        /// 内部Tick逻辑
        /// </summary>
        private void DoTickInternal()
        {
            if (!indexReady || (uint)(GenTicks.TicksGame - lastDiscoveryTick) >= DiscoveryInterval)
                DiscoverHolders();
            if (holders.Count == 0) return;

            // 移除 Hediff 会同步回调 MarkRemoved，遍历快照避免修改集合。
            checkBuffer.AddRange(holders);
            try
            {
                foreach (Pawn holder in checkBuffer)
                {
                    if (holder.Destroyed || !HediffComp_BJ_执念标记.HasObsessionMark(holder))
                        holders.Remove(holder);
                    else
                        CheckObsessionHolder(holder);
                }
            }
            finally { checkBuffer.Clear(); }
        }

        #region 核心逻辑：执念状态检测

        private void TrackIfMarked(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed || pawn.health?.hediffSet?.HasHediff(obsessionDef) != true)
                return;
            holders.Add(pawn);
            // 发现外部新增的标记时也覆盖此前缓存的“无目标”。
            foreach (var hediff in pawn.health.hediffSet.hediffs)
            {
                var source = hediff.TryGetComp<HediffComp_BJ_执念标记>()?.ObsessionSource;
                if (source != null && !pawn.Dead)
                    CacheLink(source, pawn);
            }
        }

        // 读档和低频兜底只发现标记，维护仍由 2500 tick 调度，不在读档时移除状态。
        private void DiscoverHolders()
        {
            using var sample = PerfMonitor.Measure(PerfModule.ObsessionDiscovery);
            obsessionDef ??= EnsureObsessionDef();
            if (obsessionDef == null) return;
            lastDiscoveryTick = GenTicks.TicksGame;
            indexReady = true;

            // 1. 已加载的地图
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map?.mapPawns == null)
                    continue;

                List<Pawn> allPawns = map.mapPawns.AllPawns;
                for (int i = 0; i < allPawns.Count; i++)
                    TrackIfMarked(allPawns[i]);
            }

            // 2. 远行队
            List<WorldObject> worldObjects = Find.WorldObjects?.AllWorldObjects;
            if (worldObjects != null)
            {
                for (int i = 0; i < worldObjects.Count; i++)
                {
                    if (!(worldObjects[i] is Caravan caravan))
                        continue;

                    List<Pawn> members = caravan.PawnsListForReading;
                    if (members == null)
                        continue;

                    for (int j = 0; j < members.Count; j++)
                        TrackIfMarked(members[j]);
                }
            }

            // 3. 世界 Pawn 池兜底
            List<Pawn> worldPawns = Find.WorldPawns?.AllPawnsAlive;
            if (worldPawns != null)
            {
                for (int i = 0; i < worldPawns.Count; i++)
                    TrackIfMarked(worldPawns[i]);
            }
        }

        /// <summary>
        /// 检查单个 Pawn 身上的执念关系是否仍然有效
        ///
        /// 注意：这里遍历「所有」执念标记，而不是只取第一条。
        /// 同一目标身上历史上可能残留多条同 def 的 Hediff（旧存档 / 异常重复施放），
        /// 只查第一条会漏掉第二条的失效来源，清理不干净。
        /// </summary>
        private void CheckObsessionHolder(Pawn holder)
        {
            if (holder == null || holder.Destroyed)
                return;

            if (holder.health?.hediffSet == null)
                return;

            var hediffs = holder.health.hediffSet.hediffs;

            // 倒序遍历：清理过程中 RemoveHediff 会改变集合
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                HediffComp_BJ_执念标记 mark = hediffs[i].TryGetComp<HediffComp_BJ_执念标记>();
                if (mark == null)
                    continue;

                // 目标已死亡但 Hediff 尚未移除：先断来源，再移除（避免清理期间被查询到）
                if (holder.Dead)
                {
                    mark.ClearObsessionSource();
                    holder.health.RemoveHediff(hediffs[i]);
                    continue;
                }

                Pawn caster = mark.GetObsessionSource();

                // 施法者已失效（死亡 / 销毁 / 已不再是病娇）
                if (caster == null || caster.Dead || caster.Destroyed
                    || !QING_TraitCache.HasTrait(caster, "QING_BJ"))
                {
                    LogUtil.Message($"[QING_BJ] 施法者{(caster != null ? caster.LabelShort : "未知")}已失效，清理{holder.LabelShort}身上的执念");

                    // 先断开来源引用，再移除 Hediff
                    mark.ClearObsessionSource();
                    holder.health.RemoveHediff(hediffs[i]);
                }
            }
        }

        #endregion

        #region 处理方法

        /// <summary>
        /// 刷新指定施法者的病娇执念技能冷却
        /// 让技能立即可用
        /// </summary>
        /// <param name="caster">施法者</param>
        private void RefreshCasterAbility(Pawn caster)
        {
            if (caster?.abilities == null || caster.Dead || caster.Destroyed)
                return;

            // 使用统一的工具方法查找并重置冷却（包含标准API+反射双重保险）
            bool success = AbilityUtility.FindAndResetCooldown(caster, "QING_Ability_Obsession", "QING_BJ.GameComponent");
            
            if (success)
            {
                LogUtil.Message($"[QING_BJ] {caster.LabelShort}的病娇执念技能已刷新");
            }
        }

        #endregion

        #region 存档支持

        /// <summary>
        /// 存档数据暴露（此组件不需要持久化数据）
        /// 所有执念状态都存储在Pawn的Hediff中
        /// GameComponent仅负责运行时检测
        /// </summary>
        public override void ExposeData()
        {
            base.ExposeData();
        }

        #endregion
    }
}

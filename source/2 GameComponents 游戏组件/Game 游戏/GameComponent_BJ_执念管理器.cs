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

        /// <summary>
        /// 单例实例缓存
        /// </summary>
        private static GameComponent_BJ_执念管理器 instance;

        /// <summary>
        /// 获取管理器实例（线程安全）
        /// 如果不存在则自动创建并注册到游戏组件中
        /// </summary>
        public static GameComponent_BJ_执念管理器 Instance
        {
            get
            {
                if (instance == null || instance.destroyed)
                {
                    // 主菜单 / 加载界面阶段 Current.Game 可能尚未建立，
                    // 此时直接访问 Current.Game.GetComponent 会抛 NullReferenceException
                    if (Current.Game == null)
                    {
                        LogUtil.Warning("[QING_BJ] Current.Game 尚未就绪，执念管理器暂不可用");
                        return null;
                    }

                    // 尝试从已注册的游戏组件中获取
                    instance = Current.Game.GetComponent<GameComponent_BJ_执念管理器>();
                    
                    // 如果仍未找到，则创建并注册
                    if (instance == null)
                    {
                        instance = new GameComponent_BJ_执念管理器(Current.Game);
                        Current.Game.components.Add(instance);
                        
                        LogUtil.Message("[QING_BJ] 执念管理器已自动注册到游戏组件");
                    }
                }
                return instance;
            }
        }

        /// <summary>
        /// 标记是否已被销毁
        /// </summary>
        private bool destroyed;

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
        /// - 索引过期或失效时兜底做一次全图扫描并回填，保证结果永远正确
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
        /// 索引有效期（tick）：600 tick ≈ 游戏内 10 秒
        /// 过期后重新校验/重扫，确保关系变化能被及时感知
        /// </summary>
        private const int LINK_CACHE_INTERVAL = 600;

        /// <summary>
        /// 索引版本号：每次新游戏/读档 +1，使所有旧条目自动失效
        /// （ConditionalWeakTable 没有 Clear 方法，thingIDNumber 又会跨存档重用，
        ///   因此必须用版本号做逻辑清空，否则旧存档残留会串味）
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
        /// 由技能 Apply 阶段在 SetObsessionSource 之后调用
        /// </summary>
        public static void RegisterObsession(Pawn caster, Pawn target)
        {
            if (caster == null)
                return;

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

        /// <summary>
        /// O(1) 查询指定病娇的执念目标
        ///
        /// 查询流程：
        /// 1. 索引命中、版本匹配且未过期 → 校验关系仍然有效 → 直接返回
        /// 2. 索引过期或已失效 → 兜底全图扫描一次并回填索引
        /// 3. 扫描不到 → 缓存"无目标"负结果，避免每次都全图扫描
        /// </summary>
        /// <param name="caster">病娇角色</param>
        /// <returns>执念目标，没有则返回 null</returns>
        public static Pawn GetObsessionTarget(Pawn caster)
        {
            if (caster == null || caster.Destroyed)
                return null;

            int now = GenTicks.TicksGame;

            if (obsessionLinks.TryGetValue(caster, out ObsessionLink link))
            {
                // 版本匹配 + 未过期，才算有效缓存
                if (link.version == _linkVersion && now - link.tick < LINK_CACHE_INTERVAL)
                {
                    // 负结果缓存：确认过没有目标，直接返回
                    if (link.target == null)
                        return null;

                    // 正结果：校验关系是否仍然有效
                    if (IsLinkStillValid(caster, link.target))
                        return link.target;
                }

                // 过期或已失效 → 移除后重建
                obsessionLinks.Remove(caster);
            }

            Pawn found = ScanObsessionTarget(caster);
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

        /// <summary>
        /// 全范围扫描兜底（只在索引未命中时执行）
        ///
        /// 扫描范围按「目标可能待的地方」分三段：
        ///   1. 已加载的地图 —— 绝大多数情况
        ///   2. 世界地图上的远行队 —— 成员处于 despawn 状态（Map == null），不在 map.mapPawns 里
        ///   3. 世界 Pawn 池 —— 被绑架、乘飞行器、尚未归队等
        ///
        /// 为什么必须扫 2、3：执念关系的真身在目标身上（Hediff 跟着目标走）。
        /// 只扫地图会让「目标远行」被误判为「关系不存在」，
        /// 于是病娇回家后要重新绑定、远行期间心情线也错乱。
        /// </summary>
        private static Pawn ScanObsessionTarget(Pawn caster)
        {
            HediffDef def = EnsureObsessionDef();
            if (def == null)
                return null;

            // 1. 已加载的地图
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map?.mapPawns == null)
                    continue;

                List<Pawn> allPawns = map.mapPawns.AllPawns;
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn hit = MatchObsession(allPawns[i], def, caster);
                    if (hit != null)
                        return hit;
                }
            }

            // 2. 远行队（Find.WorldObjects 在加载界面阶段可能不可用，做空保护）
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
                    {
                        Pawn hit = MatchObsession(members[j], def, caster);
                        if (hit != null)
                            return hit;
                    }
                }
            }

            // 3. 世界 Pawn 池兜底
            List<Pawn> worldPawns = Find.WorldPawns?.AllPawnsAlive;
            if (worldPawns != null)
            {
                for (int i = 0; i < worldPawns.Count; i++)
                {
                    Pawn hit = MatchObsession(worldPawns[i], def, caster);
                    if (hit != null)
                        return hit;
                }
            }

            return null;
        }

        /// <summary>
        /// 单个候选目标的关系匹配
        /// 判据：存活 + 身上有执念 Hediff + 存在「来源正是 caster」的执念标记
        /// </summary>
        private static Pawn MatchObsession(Pawn candidate, HediffDef def, Pawn caster)
        {
            if (candidate == null || candidate.Destroyed || candidate.Dead)
                return null;

            if (candidate.health?.hediffSet == null)
                return null;

            if (!candidate.health.hediffSet.HasHediff(def))
                return null;

            return HediffComp_BJ_执念标记.GetObsessionMark(candidate, caster) != null ? candidate : null;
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

        /// <summary>
        /// 检测间隔（ticks）
        /// 2500 ticks = 1小时（游戏内时间）
        /// </summary>
        private const int CHECK_INTERVAL = 2500;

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
            destroyed = false;
        }

        /// <summary>
        /// 新游戏开始时重置运行时索引
        /// </summary>
        public override void StartedNewGame()
        {
            base.StartedNewGame();
            destroyed = false;
            // 新游戏开局：旧存档的索引条目必须失效（thingIDNumber 会重用）
            ResetObsessionLinks();
        }

        /// <summary>
        /// 存档加载时重新获取定义引用
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            obsessionDef = EnsureObsessionDef();
            destroyed = false;
            // 读档：索引中的 Pawn 引用与关系需要重建，旧条目一律失效
            ResetObsessionLinks();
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
            if (obsessionDef == null)
                return;

            CheckAllObsessions();
        }

        #region 核心逻辑：全局执念状态检测
        /// <summary>
        /// 定期检查所有活跃的执念关系（每 CHECK_INTERVAL tick 一次）
        ///
        /// 检查范围与 ScanObsessionTarget 保持一致（地图 → 远行队 → 世界 Pawn 池），
        /// 否则会出现「目标远行后关系永远不被校验」的盲区。
        ///
        /// 需要清理的情况：
        ///   1. 施法者死亡 / 销毁
        ///   2. 施法者已经不再持有病娇特性（特性被移除、被重置）
        ///   3. 目标已死亡但 Hediff 还没被移除
        /// </summary>
        private void CheckAllObsessions()
        {
            HediffDef def = obsessionDef ?? EnsureObsessionDef();
            if (def == null)
                return;

            // 1. 已加载的地图
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map?.mapPawns == null)
                    continue;

                List<Pawn> allPawns = map.mapPawns.AllPawns;
                for (int i = 0; i < allPawns.Count; i++)
                    CheckObsessionHolder(allPawns[i]);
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
                        CheckObsessionHolder(members[j]);
                }
            }

            // 3. 世界 Pawn 池兜底
            List<Pawn> worldPawns = Find.WorldPawns?.AllPawnsAlive;
            if (worldPawns != null)
            {
                for (int i = 0; i < worldPawns.Count; i++)
                    CheckObsessionHolder(worldPawns[i]);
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

using RimWorld;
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
            if (target == null || target.Destroyed)
                return false;

            if (target.health?.hediffSet == null)
                return false;

            HediffDef def = EnsureObsessionDef();
            if (def == null)
                return false;

            if (!target.health.hediffSet.HasHediff(def))
                return false;

            HediffComp_BJ_执念标记 mark = HediffComp_BJ_执念标记.GetObsessionMark(target);
            return mark != null && mark.ObsessionSource == caster;
        }

        /// <summary>
        /// 兜底全图扫描（与旧 ThoughtWorker 的查找逻辑等价，
        /// 但只在索引未命中时执行，而不是每次查询都执行）
        /// </summary>
        private static Pawn ScanObsessionTarget(Pawn caster)
        {
            HediffDef def = EnsureObsessionDef();
            if (def == null)
                return null;

            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map?.mapPawns == null)
                    continue;

                List<Pawn> allPawns = map.mapPawns.AllPawns;
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn candidate = allPawns[i];
                    if (candidate?.health?.hediffSet == null)
                        continue;

                    if (!candidate.health.hediffSet.HasHediff(def))
                        continue;

                    HediffComp_BJ_执念标记 mark = HediffComp_BJ_执念标记.GetObsessionMark(candidate);
                    if (mark?.ObsessionSource == caster)
                        return candidate;
                }
            }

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
        /// 检查所有地图上所有活跃的执念状态
        /// 
        /// 遍历流程：
        /// 1. 遍历所有地图
        /// 2. 遍历地图上所有Pawn
        /// 3. 查找拥有执念Hediff的Pawn
        /// 4. 检测执念关系的有效性
        /// 
        /// 注意：目标死亡的检测主要由 HediffComp_BJ_执念标记.Notify_PawnDied() 处理
        /// 此方法主要处理一些边缘情况（如施法者死亡但执念仍存在）
        /// </summary>
        private void CheckAllObsessions()
        {
            // 遍历所有地图
            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map == null)
                    continue;

                // 遍历地图上所有Pawn
                List<Pawn> allPawns = map.mapPawns.AllPawns;
                for (int i = 0; i < allPawns.Count; i++)
                {
                    Pawn targetPawn = allPawns[i];

                    // 跳过没有执念Hediff的Pawn
                    if (!targetPawn.health.hediffSet.HasHediff(obsessionDef))
                        continue;

                    // 获取执念标记组件
                    var markComp = HediffComp_BJ_执念标记.GetObsessionMark(targetPawn);
                    if (markComp == null)
                        continue;

                    // 获取施法者信息
                    Pawn caster = markComp.GetObsessionSource();

                    // === 检测：施法者已失效 ===
                    if (caster == null || caster.Dead || caster.Destroyed)
                    {
                        HandleInvalidCaster(targetPawn, caster);
                        continue;
                    }
                }
            }
        }

        #endregion

        #region 处理方法

        /// <summary>
        /// 处理施法者失效的情况
        /// 当病娇角色死亡/销毁时，清理其留下的执念标记
        /// </summary>
        /// <param name="target">被执念目标</param>
        /// <param name="deadCaster">已死亡的施法者（可能为null）</param>
        private void HandleInvalidCaster(Pawn target, Pawn deadCaster)
        {
            LogUtil.Message($"[QING_BJ] 施法者{(deadCaster != null ? deadCaster.LabelShort : "未知")}已失效，清理{target.LabelShort}身上的执念");

            // 移除目标身上的执念Hediff
            RemoveObsessionHediff(target);
        }

        /// <summary>
        /// 处理被执念目标死亡的情况
        /// 当执念目标死亡时，通知施法者并刷新技能
        /// </summary>
        /// <param name="caster">施法者（病娇角色）</param>
        /// <param name="deadTarget">已死亡的被执念目标</param>
        private void HandleDeadTarget(Pawn caster, Pawn deadTarget)
        {
            LogUtil.Message($"[QING_BJ] {caster.LabelShort}的执念目标{deadTarget.LabelShort}已死亡，开始清理并刷新技能");

            // 移除死亡目标身上的执念Hediff
            RemoveObsessionHediff(deadTarget);

            // 刷新施法者的技能冷却
            RefreshCasterAbility(caster);

            // 发送消息通知玩家（仅对玩家阵营）
            if (caster.Faction == Faction.OfPlayer && !caster.Dead && !caster.Destroyed)
            {
                Messages.Message(
                    "QING_BJ.ObsessionTargetDied".Translate(
                        caster.LabelShort,
                        deadTarget.LabelShort),
                    caster,
                    MessageTypeDefOf.NegativeEvent
                );
            }
        }

        /// <summary>
        /// 移除指定Pawn身上的执念Hediff
        /// </summary>
        /// <param name="pawn">要清理的目标</param>
        private void RemoveObsessionHediff(Pawn pawn)
        {
            if (pawn?.health?.hediffSet == null || obsessionDef == null)
                return;

            var hediffs = pawn.health.hediffSet.hediffs;
            for (int i = hediffs.Count - 1; i >= 0; i--)
            {
                if (hediffs[i].def == obsessionDef)
                {
                    pawn.health.RemoveHediff(hediffs[i]);
                }
            }
        }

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

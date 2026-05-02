using RimWorld;
using System.Collections.Generic;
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
    /// 
    /// 为什么需要GameComponent？
    /// ─────────────────
    /// HediffComp的致命缺陷：
    /// - 附加在被执念目标身上
    /// - 目标死后组件停止运行
    /// - CompPostTick永远无法再触发
    /// - 无法自动检测被执念者已死
    /// 
    /// GameComponent的优势：
    /// - 附加在游戏层面，不依赖任何角色
    /// - 只要游戏运行就持续工作
    /// - 可以检测所有地图、所有角色的状态
    /// - 是唯一可靠的全局状态管理方式
    /// </summary>
    public class GameComponent_BJ_执念管理器 : GameComponent
    {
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

        /// <summary>
        /// 检测间隔（ticks）
        /// 2500 ticks = 1小时（游戏内时间）
        /// </summary>
        private const int CHECK_INTERVAL = 2500;

        /// <summary>
        /// 执念Hediff定义缓存
        /// </summary>
        private HediffDef obsessionDef;

        public GameComponent_BJ_执念管理器(Game game)
        {
        }

        /// <summary>
        /// 游戏初始化完成时调用
        /// 缓存Hediff定义
        /// </summary>
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            obsessionDef = DefDatabase<HediffDef>.GetNamed("QING_Hediff_Obsession", false);
            
            LogUtil.Message($"[QING_BJ] 执念管理器初始化完成，Hediff定义: {(obsessionDef != null ? "已找到" : "未找到")}");
        }

        /// <summary>
        /// 存档加载时重新获取定义引用
        /// </summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            obsessionDef = DefDatabase<HediffDef>.GetNamed("QING_Hediff_Obsession", false);
            destroyed = false;
        }

        /// <summary>
        /// 每个游戏tick调用
        /// 按固定间隔执行执念状态检测
        /// </summary>
        public override void GameComponentTick()
        {
            base.GameComponentTick();

            // 安全检查：定义必须存在
            if (obsessionDef == null)
                return;

            // 按固定间隔检测
            if (Find.TickManager.TicksGame % CHECK_INTERVAL != 0)
                return;

            // 执行全局执念状态检测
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

                    // === 检测：被执念目标已死亡 ===
                    if (targetPawn.Dead || targetPawn.Destroyed)
                    {
                        HandleDeadTarget(caster, targetPawn);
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

            var abilities = caster.abilities.abilities;
            for (int i = 0; i < abilities.Count; i++)
            {
                if (abilities[i].def.defName == "QING_Ability_Obsession")
                {
                    abilities[i].StartCooldown(0);
                    
                    LogUtil.Message($"[QING_BJ] {caster.LabelShort}的病娇执念技能已刷新");
                    
                    break;
                }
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

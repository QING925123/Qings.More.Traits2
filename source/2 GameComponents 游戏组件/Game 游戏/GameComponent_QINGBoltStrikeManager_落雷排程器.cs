using System;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 落雷排程器 —— 「多道雷、分帧落」的通用调度器。
    ///
    /// 为什么不直接在 Ability 里 for 循环连续调用：
    /// 1. 同一 tick 落 N 道雷 = 同一帧 N 个 GenExplosion，画面直接卡顿，且粒子完全重叠看不见；
    /// 2. WeatherEvent 的「天空闪光 / 环境光衰减」是按事件实例各自计时的，同帧创建会同步闪烁；
    /// 3. 分帧落雷才有「雷雨连绵」的观感 —— 这正是原版 WeatherEvent_LightningStrike 单发做不到的。
    ///
    /// 本类是 GameComponent，职责只有两个：
    /// - 当存档容器：把「还在排队中的落雷」写进存档，读档后接着打（不然读档雷就消失了）；
    /// - 当执行器：由统一 Tick 调度器按 1t 频段驱动，逐个到期任务创建 WeatherEvent。
    ///
    /// 注意：这里**不 override GameComponentTick**，因为项目的纪律是「GameComponentTick 只由
    /// GameComponent_UnifiedTickScheduler 独占」，所有周期逻辑一律走 Register(间隔, 回调)。
    /// </summary>
    public class GameComponent_QINGBoltStrikeManager : GameComponent
    {
        /// <summary>排队中的落雷任务。完成即移除，正常状态下长度通常 &lt; 10。</summary>
        private List<BoltStrikeTask> tasks = [];
        internal bool HasTasks => tasks.Count != 0;

        #region 构造

        public GameComponent_QINGBoltStrikeManager()
        {
        }

        public GameComponent_QINGBoltStrikeManager(Game _)
        {
        }

        #endregion

        #region 对外接口

        /// <summary>
        /// 排一段「链式落雷」。
        /// </summary>
        /// <param name="task">任务参数。调用方负责填好 map / center / 伤害参数。</param>
        public static void Schedule(BoltStrikeTask task)
        {
            if (task == null || task.map == null || task.remainingBolts <= 0)
            {
                return;
            }

            GameComponent_QINGBoltStrikeManager manager =
                Current.Game?.GetComponent<GameComponent_QINGBoltStrikeManager>();
            if (manager == null)
            {
                // 没有管理器（比如不在游戏内：主菜单 / 编辑器预览）就直接同步落第一道，
                // 保证「调用了一定有反馈」，而不是静默吞掉。
                FireBolt(task, task.center);
                return;
            }

            // 第一道立即执行，剩下的按间隔排队 —— 这样玩家点下技能就有即时反馈
            task.nextFireTick = Find.TickManager.TicksGame + task.intervalTicks;
            task.remainingBolts--;
            FireBolt(task, task.center);

            if (task.remainingBolts > 0)
            {
                manager.tasks.Add(task);
            }
        }

        /// <summary>
        /// 立刻在指定格落一道雷（不进队列）。
        /// </summary>
        public static void FireImmediate(Map map, IntVec3 cell, BoltStrikeTask template)
        {
            if (map == null || template == null)
            {
                return;
            }
            FireBolt(template, cell.IsValid && cell.InBounds(map) ? cell : template.center);
        }

        #endregion

        #region 统一 Tick 驱动

        /// <summary>
        /// 由 <see cref="GameComponent_UnifiedTickScheduler"/> 以 1t 间隔调用。
        /// 队列为空时只做一次 Count 判断就返回，开销可忽略。
        /// </summary>
        public static void DoTick()
        {
            GameComponent_QINGBoltStrikeManager manager =
                Current.Game?.GetComponent<GameComponent_QINGBoltStrikeManager>();
            if (manager == null || manager.tasks.Count == 0)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            List<BoltStrikeTask> list = manager.tasks;

            // 倒序遍历：删除元素不会打乱尚未处理的索引
            for (int i = list.Count - 1; i >= 0; i--)
            {
                BoltStrikeTask task = list[i];

                // 地图已卸载（比如玩家上了飞船走了），任务作废
                if (task?.map == null)
                {
                    list.RemoveAt(i);
                    continue;
                }

                if (now < task.nextFireTick)
                {
                    continue;
                }

                // 到期：落一道雷
                FireBolt(task, PickScatteredCell(task, task.center));
                task.remainingBolts--;
                task.nextFireTick = now + task.intervalTicks;

                if (task.remainingBolts <= 0)
                {
                    list.RemoveAt(i);
                }
            }
        }

        #endregion

        #region 内部实现

        /// <summary>
        /// 创建一个落雷天气事件并交给地图的天气事件处理器。
        /// 这是「不写 C# 绘制代码也能有大范围特效」的关键：音效、天空闪光、环境光、雷柱全部由原版承担。
        /// </summary>
        private static void FireBolt(BoltStrikeTask task, IntVec3 cell)
        {
            if (task?.map == null)
            {
                return;
            }

            Map map = task.map;
            if (!cell.IsValid || !cell.InBounds(map))
            {
                return;
            }

            WeatherEvent_QING_BoltStrike bolt = new WeatherEvent_QING_BoltStrike(map, cell)
            {
                damageDef = task.damageDef,
                damageAmount = task.damageAmount,
                armorPenetration = task.armorPenetration,
                damageRadius = task.damageRadius,
                explosionRadius = task.explosionRadius,
                instigator = task.instigator,
            };

            map.weatherManager.eventHandler.AddEvent(bolt);
        }

        /// <summary>
        /// 在落点周围 scatterRadius 内随机挑一格。scatterRadius &lt;= 0 时原样返回中心点。
        /// 用原版 GenRadial.RadialPattern（预计算的圆盘偏移表）取偏移，不做任何浮点距离计算。
        /// </summary>
        private static IntVec3 PickScatteredCell(BoltStrikeTask task, IntVec3 center)
        {
            if (task.scatterRadius <= 0f)
            {
                return center;
            }

            int cellCount = GenRadial.NumCellsInRadius(task.scatterRadius);
            int patternLength = GenRadial.RadialPattern.Length;
            if (cellCount > patternLength)
            {
                cellCount = patternLength;
            }
            if (cellCount <= 1)
            {
                return center;
            }

            // 跳过索引 0（那是圆心本身），让后续落雷真的「散开」
            IntVec3 candidate = center + GenRadial.RadialPattern[Rand.Range(1, cellCount)];
            return candidate.InBounds(task.map) ? candidate : center;
        }

        #endregion

        #region 存档

        public override void ExposeData()
        {
            base.ExposeData();

            Scribe_Collections.Look(ref tasks, "qing_boltStrikeTasks", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // 读档后可能拿到 null（老存档没有这个字段）
                tasks ??= [];

                // 剔除指向已不存在地图的任务
                for (int i = tasks.Count - 1; i >= 0; i--)
                {
                    if (tasks[i]?.map == null || tasks[i].remainingBolts <= 0)
                    {
                        tasks.RemoveAt(i);
                    }
                }
            }
        }

        #endregion
    }

    /// <summary>
    /// 单条落雷任务。刻意做成 Class + IExposable 而不是 struct，
    /// 因为 Scribe_Collections.Look 的 LookMode.Deep 要求元素可 IExposable。
    /// </summary>
    public class BoltStrikeTask : IExposable
    {
        /// <summary>目标地图。存档时只存 uniqueID，读档后重新解析（Map 不是可靠的可序列化引用）。</summary>
        public Map map;

        /// <summary>落雷区域中心。</summary>
        public IntVec3 center;

        /// <summary>还剩几道雷没落。</summary>
        public int remainingBolts;

        /// <summary>两道雷之间的间隔 tick。</summary>
        public int intervalTicks = 10;

        /// <summary>下一道雷的触发时刻（Find.TickManager.TicksGame）。</summary>
        public int nextFireTick;

        /// <summary>后续落雷相对中心的随机散落半径。0 = 全部砸同一点。</summary>
        public float scatterRadius;

        // ---- 以下参数直接透传给 WeatherEvent_QING_BoltStrike ----

        public DamageDef damageDef;
        public float damageAmount;
        public float armorPenetration = 1f;
        public float damageRadius;
        public float explosionRadius = 1.9f;

        /// <summary>伤害归属者。Thing 引用由 Scribe_References 负责，可跨存档保存。</summary>
        public Thing instigator;

        /// <summary>存档用的地图 ID（避免直接 Scribe Map 引用）</summary>
        private int mapID = -1;

        public void ExposeData()
        {
            // 先写 mapID，再由 mapID 解析 map —— 顺序在 Scribe 里不重要，但读档时都发生在同一阶段
            if (Scribe.mode == LoadSaveMode.Saving && map != null)
            {
                mapID = map.uniqueID;
            }

            Scribe_Values.Look(ref mapID, "qing_boltMapID", -1);
            Scribe_Values.Look(ref center, "qing_boltCenter");
            Scribe_Values.Look(ref remainingBolts, "qing_boltRemaining");
            Scribe_Values.Look(ref intervalTicks, "qing_boltInterval", 10);
            Scribe_Values.Look(ref nextFireTick, "qing_boltNextTick");
            Scribe_Values.Look(ref scatterRadius, "qing_boltScatter");
            Scribe_Defs.Look(ref damageDef, "qing_boltDamageDef");
            Scribe_Values.Look(ref damageAmount, "qing_boltDamageAmount");
            Scribe_Values.Look(ref armorPenetration, "qing_boltArmorPen", 1f);
            Scribe_Values.Look(ref damageRadius, "qing_boltDamageRadius");
            Scribe_Values.Look(ref explosionRadius, "qing_boltExplosionRadius", 1.9f);
            Scribe_References.Look(ref instigator, "qing_boltInstigator");

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                map = null;
                if (mapID >= 0 && Find.Maps != null)
                {
                    for (int i = 0; i < Find.Maps.Count; i++)
                    {
                        if (Find.Maps[i].uniqueID == mapID)
                        {
                            map = Find.Maps[i];
                            break;
                        }
                    }
                }

                if (intervalTicks <= 0)
                {
                    intervalTicks = 10;
                }
            }
        }
    }
}

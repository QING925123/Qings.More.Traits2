using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 嗜读者的阅读习惯跟踪器
    ///
    /// 原来的实现（ThoughtWorker_BookwormReading）只判断"此刻是否在读书"，
    /// 读一秒和读三小时在心情上完全没有区别。本组件在它之外补一个时间维度：
    ///
    ///   · 当日阅读累计满 2 小时 → 记忆「精神食粮」+4 / 12 小时（每天一次）
    ///   · 连续 3 天阅读不足 30 分钟 → 记忆「书瘾发作」−3 / 8 小时
    ///
    /// 为什么放在 GameComponent 而不是 Hediff：
    ///   嗜读者本来没有 Hediff；而且"连续 3 天"这类长周期必须在角色脱离 Hediff 后
    ///   仍然存在（否则读档/特性被压制就丢进度）。GameComponent 随存档保存，最稳。
    ///
    /// 性能：每 60 tick 只追踪已登记读者；新读者由特性获得/生成事件即时登记，
    /// 并以每 600 tick 一次的全图发现扫描兜底。
    /// </summary>
    public class GameComponent_SDZ_Habit : GameComponent
    {
        // ═══════════════════════════════════════════════════════════
        // 常量（tick 换算：1 游戏小时 = 2500 tick）
        // ═══════════════════════════════════════════════════════════

        /// <summary>当日阅读满该 tick 数 → 精神食粮（2 小时）</summary>
        private const int FedThresholdTicks = 5000;

        /// <summary>当日阅读低于该 tick 数即视为"没怎么读"（30 分钟）</summary>
        private const int ShortReadingThresholdTicks = 1250;

        /// <summary>连续多少天没怎么读 → 书瘾发作</summary>
        private const int CravingDays = 3;

        private const string TraitDefName = "QING_SDZ";
        private const string FedThoughtDefName = "QING_T_SDZ_Fed";
        private const string CravingThoughtDefName = "QING_T_SDZ_Craving";

        private const int ScanIntervalTicks = 60;
        /// <summary>发现新嗜读者/离开地图返回者的全图扫描间隔；日常只遍历已登记记录。</summary>
        private const int DiscoveryIntervalTicks = 600;

        // ═══════════════════════════════════════════════════════════
        // 存档状态
        // ═══════════════════════════════════════════════════════════

        /// <summary>单个角色的阅读习惯记录</summary>
        public class Record : IExposable
        {
            public Pawn pawn;

            /// <summary>当前游戏日序号</summary>
            public int day = -1;

            /// <summary>当日累计阅读 tick</summary>
            public int readingToday;

            /// <summary>当日是否已经发放过「精神食粮」</summary>
            public bool fedToday;

            /// <summary>连续"没怎么读"的天数</summary>
            public int shortDays;

            public void ExposeData()
            {
                Scribe_References.Look(ref pawn, "pawn");
                Scribe_Values.Look(ref day, "day", -1);
                Scribe_Values.Look(ref readingToday, "readingToday", 0);
                Scribe_Values.Look(ref fedToday, "fedToday", false);
                Scribe_Values.Look(ref shortDays, "shortDays", 0);
            }
        }

        private List<Record> records = [];

        /// <summary>运行时索引（读档后重建，不进存档）</summary>
        private Dictionary<Pawn, Record> index = [];

        // ═══════════════════════════════════════════════════════════
        // 静态 Def 缓存
        // ═══════════════════════════════════════════════════════════

        private static TraitDef cachedTraitDef;
        private static ThoughtDef cachedFedDef;
        private static ThoughtDef cachedCravingDef;
        private static bool triedResolveDefs;

        // ═══════════════════════════════════════════════════════════
        // 生命周期
        // ═══════════════════════════════════════════════════════════

        public GameComponent_SDZ_Habit(Game game) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref records, "sdzHabitRecords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                RebuildIndex();
            }
        }

        private int lastDiscoveryTick = -999999;

        public static void DoTick()
        {
            Current.Game?.GetComponent<GameComponent_SDZ_Habit>()?.Tick60();
        }

        /// <summary>角色获得嗜读者或重新生成时由事件调用，避免等到下一次 600t 兜底扫描。</summary>
        public static void NotifyPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || !pawn.Spawned ||
                !pawn.IsColonist || pawn.IsSlave || pawn.IsPrisoner)
                return;

            Current.Game?.GetComponent<GameComponent_SDZ_Habit>()?.TryRegisterReader(pawn);
        }

        private void TryRegisterReader(Pawn pawn)
        {
            EnsureDefs();
            if (cachedTraitDef == null || pawn?.story?.traits == null) return;
            if (!pawn.story.traits.HasTrait(cachedTraitDef) || index.ContainsKey(pawn)) return;
            TrackPawn(pawn);
        }

        private void Tick60()
        {
            EnsureDefs();
            if (cachedTraitDef == null) return;

            using var sample = PerfMonitor.Measure(PerfModule.Reader);
            int now = GenTicks.TicksGame;
            int activeReaders = 0;

            // 日常：只追踪已有记录，不再每秒遍历所有地图的 FreeColonistsSpawned。
            for (int i = 0; i < records.Count; i++)
            {
                Record record = records[i];
                Pawn pawn = record?.pawn;
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                    continue;
                // 离图保留进度但不累计；回到地图且仍是自由殖民者后恢复计时。
                if (!pawn.Spawned || !pawn.IsColonist || pawn.IsSlave || pawn.IsPrisoner)
                    continue;
                if (pawn.story?.traits == null || !pawn.story.traits.HasTrait(cachedTraitDef))
                    continue;
                if (TrackPawn(pawn)) activeReaders++;
            }

            // 兜底发现：新获得特性/读档后尚未入索引的角色，每 600t 扫一次。
            if (lastDiscoveryTick < 0 || now - lastDiscoveryTick >= DiscoveryIntervalTicks)
            {
                lastDiscoveryTick = now;
                List<Map> maps = Find.Maps;
                for (int m = 0; m < maps.Count; m++)
                {
                    List<Pawn> colonists = maps[m].mapPawns?.FreeColonistsSpawned;
                    if (colonists == null) continue;

                    for (int i = 0; i < colonists.Count; i++)
                    {
                        Pawn pawn = colonists[i];
                        if (pawn?.story?.traits == null || !pawn.story.traits.HasTrait(cachedTraitDef))
                            continue;
                        if (!index.ContainsKey(pawn) && TrackPawn(pawn)) activeReaders++;
                    }
                }
            }

            // 当前正在阅读的已追踪读者数（瞬时值，不是累计检查次数）。
            PerfMonitor.Set(PerfCounter.ReaderActive, activeReaders);
        }

        // ═══════════════════════════════════════════════════════════
        // 核心逻辑
        // ═══════════════════════════════════════════════════════════

        private bool TrackPawn(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed) return false;
            if (pawn.story?.traits == null || !pawn.story.traits.HasTrait(cachedTraitDef)) return false;

            int today = GenTicks.TicksGame / GenDate.TicksPerDay;
            Record record = GetOrCreateRecord(pawn);

            // 跨天结算：先处理昨天的结果，再重置今日累计
            if (record.day >= 0 && record.day != today)
            {
                SettleDay(pawn, record);
                record.readingToday = 0;
                record.fedToday = false;
            }
            record.day = today;

            // 阅读中：累加
            PerfMonitor.Add(PerfCounter.ReaderChecks);
            if (IsReading(pawn))
            {
                record.readingToday += ScanIntervalTicks;

                if (!record.fedToday && record.readingToday >= FedThresholdTicks)
                {
                    record.fedToday = true;
                    GainMemoryOnce(pawn, cachedFedDef);
                }
                return true;
            }
            return false;
        }

        /// <summary>日终结算：判断连续缺读天数</summary>
        private void SettleDay(Pawn pawn, Record record)
        {
            if (record.readingToday < ShortReadingThresholdTicks)
            {
                record.shortDays++;
                if (record.shortDays >= CravingDays)
                {
                    record.shortDays = 0;
                    GainMemoryOnce(pawn, cachedCravingDef);
                }
            }
            else
            {
                record.shortDays = 0;
            }
        }

        private static bool IsReading(Pawn pawn)
        {
            JobDef job = pawn.CurJob?.def;
            return job?.joyKind != null && job.joyKind == JoyKindDefOf.Reading;
        }

        /// <summary>同一时间只保留一条同类记忆，不叠加也不刷新</summary>
        private static void GainMemoryOnce(Pawn pawn, ThoughtDef def)
        {
            if (def == null) return;

            MemoryThoughtHandler memories = pawn.needs?.mood?.thoughts?.memories;
            if (memories == null) return;
            if (memories.GetFirstMemoryOfDef(def) != null) return;

            memories.TryGainMemory(def);
        }

        // ═══════════════════════════════════════════════════════════
        // 记录索引
        // ═══════════════════════════════════════════════════════════

        private Record GetOrCreateRecord(Pawn pawn)
        {
            if (index.TryGetValue(pawn, out Record existing) && existing != null)
            {
                return existing;
            }

            Record record = new Record { pawn = pawn };
            records.Add(record);
            index[pawn] = record;
            return record;
        }

        private void RebuildIndex()
        {
            // 读档后立即在下一次 60t 触发兜底发现，补回读档前已获得特性的新读者。
            lastDiscoveryTick = -999999;
            index.Clear();
            if (records == null)
            {
                records = [];
                return;
            }

            for (int i = records.Count - 1; i >= 0; i--)
            {
                Record record = records[i];
                if (record?.pawn == null || record.pawn.Destroyed)
                {
                    records.RemoveAt(i);
                    continue;
                }
                index[record.pawn] = record;
            }
        }

        private static void EnsureDefs()
        {
            if (triedResolveDefs) return;
            triedResolveDefs = true;

            cachedTraitDef = DefDatabase<TraitDef>.GetNamedSilentFail(TraitDefName);
            cachedFedDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(FedThoughtDefName);
            cachedCravingDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(CravingThoughtDefName);

            if (cachedTraitDef == null)
                LogUtil.Warning($"[QING SDZ Habit] 未找到 TraitDef: {TraitDefName}");
            if (cachedFedDef == null)
                LogUtil.Warning($"[QING SDZ Habit] 未找到 ThoughtDef: {FedThoughtDefName}");
            if (cachedCravingDef == null)
                LogUtil.Warning($"[QING SDZ Habit] 未找到 ThoughtDef: {CravingThoughtDefName}");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Xml;
using QING_Traits.Utilities;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 组件实现：定期检测周围是否有金属怪形感染，并给予提示
    /// 使用thingIDNumber作为键存储已通知的Pawn，避免存档时Pawn引用问题
    /// </summary>
    public class HediffComp_InsightDetection : HediffComp
    {
        // 检测间隔：2500 ticks（约1小时游戏时间）
        private readonly int checkInterval = 2500;

        // 使用thingIDNumber作为键，而不是Pawn引用
        // key: Pawn的thingIDNumber, value: 上次通知的游戏天数
        private Dictionary<int, int> dailyNotifiedPawns = [];

        /// <summary>
        /// 每 tick 调用一次（1.7 的 <c>Thing.DoTick()</c> 对 <c>TickerType.Normal</c> 无条件调
        /// <c>Tick()</c>，与 <c>tickDelta</c> 无关，所以这条通道永远每 tick 都在跑）。
        ///
        /// ── 三个改动 ──
        /// 1) <c>this.Pawn</c> 取一次局部引用：原来的三段属性链
        ///    （<c>this.Pawn</c> / <c>this.Pawn.Map</c> / <c>this.Pawn.Dead</c>）会被求值三次，
        ///    编译器不会为我们跨调用做公共子表达式消除；
        /// 2) 判空顺序按「最快失败」重排：先判空与死亡（字段读取），再取 Map（属性链，
        ///    内部要走 <c>parent.ParentHolder</c> 判断）；
        /// 3) **错峰**：原实现 <c>TicksGame % 2500 == 0</c> 会让所有携带本 hediff 的殖民者
        ///    在同一个 tick 集中触发 <c>CheckAndNotifyMetalhorrorInfections()</c>，
        ///    每个都遍历 <c>mapPawns.AllPawnsSpawned</c> 并做 25 格距离判定 ——
        ///    30 个殖民者就会在单帧里叠出 30 倍的全图遍历，形成可感知的尖峰。
        ///    改用 <c>GenTicks.IsTickInterval(offset, period)</c>（内部是
        ///    <c>(TicksGame + offset) % period == 0</c>），以 <c>thingIDNumber % 2500</c>
        ///    为相位，把 30 个 pawn 摊到 2500 tick 内的 30 个不同帧上。
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 取一次局部引用，后续全部走局部变量
            Pawn owner = this.Pawn;
            if (owner == null || owner.Dead)
            {
                return;
            }

            // 未生成（远行队 / 容器 / 休眠舱）时 Map 为 null，此时没有「周围」可言
            if (owner.Map == null)
            {
                return;
            }

            // 错峰判定：offset 用 thingIDNumber 取模，既错峰又避免额外溢出风险
            if (!GenTicks.IsTickInterval(owner.thingIDNumber % this.checkInterval, this.checkInterval))
            {
                return;
            }

            CheckAndNotifyMetalhorrorInfections();
        }

        /// <summary>
        /// 检查并通知金属怪形感染
        /// </summary>
        private void CheckAndNotifyMetalhorrorInfections()
        {
            if (!ModDetectionUtility.IsAnomalyActive)
            {
                return;
            }

            int currentDay = GenDate.DaysPassed;

            foreach (Pawn otherPawn in this.Pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (otherPawn == null || otherPawn == this.Pawn || otherPawn.Dead)
                {
                    continue;
                }

                if (!this.Pawn.Position.InHorDistOf(otherPawn.Position, 25f))
                {
                    continue;
                }

                if (!MetalhorrorUtility.IsInfected(otherPawn))
                {
                    continue;
                }

                // 使用thingIDNumber作为键检查是否已通知
                if (this.dailyNotifiedPawns.TryGetValue(otherPawn.thingIDNumber, out int lastNotifiedDay))
                {
                    if (lastNotifiedDay == currentDay)
                    {
                        continue;
                    }
                }

                // 记录通知时间和发送消息
                this.dailyNotifiedPawns[otherPawn.thingIDNumber] = currentDay;

                Messages.Message("QING_Insight_SuspectShambler".Translate(this.Pawn.LabelShort, otherPawn.LabelShort), this.Pawn, MessageTypeDefOf.NeutralEvent);

                break;
            }
        }

        public override void CompExposeData()
        {
            base.CompExposeData();

            // 保存时清理无效数据（清理已死亡Pawn的记录）
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (this.dailyNotifiedPawns != null)
                {
                    var cleanedDict = new Dictionary<int, int>();
                    foreach (var kvp in this.dailyNotifiedPawns)
                    {
                        // 验证Pawn是否还存在且存活
                        Pawn pawn = FindPawnById(kvp.Key);
                        if (pawn != null && !pawn.Dead)
                        {
                            cleanedDict[kvp.Key] = kvp.Value;
                        }
                    }
                    this.dailyNotifiedPawns = cleanedDict;
                }
            }

            // 使用Scribe_Collections直接序列化字典
            // key和value都是Value类型（int），不需要Reference模式
            Scribe_Collections.Look(ref this.dailyNotifiedPawns, "dailyNotifiedPawns", LookMode.Value, LookMode.Value);

            // 兼容老存档：尝试加载旧格式的数据（dailyNotifiedPawns_keys 和 dailyNotifiedPawns_values）
            // 老存档使用Pawn引用作为key，新存档使用thingIDNumber作为key
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 使用 CurXmlNode 检查是否存在老格式的数据节点
                // 这种方式不会触发 LoadID 注册
                bool hasOldKeysNode = Scribe.loader.curXmlParent["dailyNotifiedPawns_keys"] != null;
                bool hasOldValuesNode = Scribe.loader.curXmlParent["dailyNotifiedPawns_values"] != null;

                // 只有当两个节点都存在时才尝试加载老格式数据
                if (hasOldKeysNode && hasOldValuesNode)
                {
                    // 检查节点是否有实际的子元素（li节点）
                    XmlNode keysNode = Scribe.loader.curXmlParent["dailyNotifiedPawns_keys"];
                    bool hasActualData = keysNode.HasChildNodes;

                    if (hasActualData)
                    {
                        List<Pawn> oldKeysList = null;
                        List<int> oldValuesList = null;
                        Scribe_Collections.Look(ref oldKeysList, "dailyNotifiedPawns_keys", LookMode.Reference);
                        Scribe_Collections.Look(ref oldValuesList, "dailyNotifiedPawns_values", LookMode.Value);

                        // 如果成功加载了老格式的数据，转换为新格式
                        if (oldKeysList != null && oldValuesList != null && oldKeysList.Count > 0)
                        {
                            this.dailyNotifiedPawns ??= [];

                            int count = Math.Min(oldKeysList.Count, oldValuesList.Count);
                            for (int i = 0; i < count; i++)
                            {
                                if (oldKeysList[i] != null && !oldKeysList[i].Dead)
                                {
                                    // 将Pawn引用转换为thingIDNumber
                                    this.dailyNotifiedPawns[oldKeysList[i].thingIDNumber] = oldValuesList[i];
                                }
                            }
                        }
                    }
                }
            }

            // 加载后初始化
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                this.dailyNotifiedPawns ??= [];
            }
        }

        /// <summary>
        /// 根据 thingIDNumber 查找 Pawn（仅用于保存时校验记录是否还有效）。
        ///
        /// ── 为什么不在所有地图里平铺遍历 ──
        /// 存档时每条 <c>dailyNotifiedPawns</c> 记录都会调一次本方法，原实现对每条记录都
        /// 遍历「所有地图的所有 Pawn + 所有远行队」。记录数通常只有 1~3 条，但每次存档
        /// 都要把全世界扫一遍，存档时间会随殖民者数量线性增长。
        ///
        /// 绝大多数记录指向的 Pawn 就在本 hediff 所属 Pawn 的当前地图上，
        /// 所以先扫本图，命中即返回；扫不到再兜底去其它地图与远行队。
        /// </summary>
        private Pawn FindPawnById(int thingId)
        {
            Map ownMap = this.Pawn?.Map;

            // 第一优先：本图（绝大多数记录在这一层就命中）
            if (ownMap != null)
            {
                Pawn local = FindPawnInMap(ownMap, thingId);
                if (local != null)
                {
                    return local;
                }
            }

            // 兜底 1：其它地图（Pawn 被远行队带走后换了地图、或在别的殖民地）
            foreach (Map map in Find.Maps)
            {
                if (map == ownMap)
                {
                    continue;
                }

                Pawn pawn = FindPawnInMap(map, thingId);
                if (pawn != null)
                {
                    return pawn;
                }
            }

            // 兜底 2：远行队（此时 Pawn 不属于任何 Map）
            foreach (Caravan caravan in Find.WorldObjects.Caravans)
            {
                foreach (Pawn pawn in caravan.PawnsListForReading)
                {
                    if (pawn.thingIDNumber == thingId)
                    {
                        return pawn;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// 在单张地图上按 thingIDNumber 查找 Pawn。
        /// 抽出来是为了让「本图优先」与「其它地图兜底」共用同一段扫描逻辑。
        /// </summary>
        private static Pawn FindPawnInMap(Map map, int thingId)
        {
            if (map?.mapPawns == null)
            {
                return null;
            }

            foreach (Pawn pawn in map.mapPawns.AllPawns)
            {
                if (pawn.thingIDNumber == thingId)
                {
                    return pawn;
                }
            }

            return null;
        }
    }
}

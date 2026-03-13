using System;
using System.Collections.Generic;
using System.Xml;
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

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (this.Pawn == null || this.Pawn.Map == null || this.Pawn.Dead)
            {
                return;
            }

            if (Find.TickManager.TicksGame % this.checkInterval != 0)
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
            if (!ModsConfig.AnomalyActive)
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

                Messages.Message(this.Pawn.LabelShort + "猜测" + otherPawn.LabelShort + "有金属怪形感染", this.Pawn, MessageTypeDefOf.NeutralEvent);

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
                            if (this.dailyNotifiedPawns == null)
                            {
                                this.dailyNotifiedPawns = [];
                            }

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
        /// 根据thingIDNumber查找Pawn（用于保存时验证）
        /// </summary>
        private Pawn FindPawnById(int thingId)
        {
            // 在所有地图和远行队中查找
            foreach (Map map in Find.Maps)
            {
                foreach (Pawn pawn in map.mapPawns.AllPawns)
                {
                    if (pawn.thingIDNumber == thingId)
                    {
                        return pawn;
                    }
                }
            }

            // 检查远行队中的Pawn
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
    }
}

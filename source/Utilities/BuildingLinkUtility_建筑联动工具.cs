using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 建筑邻接联动工具集 — QING_Traits v3.0 框架新增
    /// 
    /// 设计目标：
    /// 1. 提供统一的建筑邻接检测方法（8方向相邻）
    /// 2. 实现物品自动传输到相邻建筑的功能
    /// 3. 提供视觉反馈辅助方法（火花、电弧等特效）
    /// 
    /// 使用场景：
    /// - 特性提取机 → 自动存入特性库
    /// - 生产设备 → 自动输入原材料到相邻仓库
    /// - 任何需要"产出→邻接存储"的建筑组合
    /// 
    /// 使用方式：
    /// // 查找相邻的特定类型建筑
    /// var bank = BuildingLinkUtility.FindAdjacent&lt;Building_TraitBank&gt;(this);
    /// 
    /// // 尝试传输物品
    /// bool success = BuildingLinkUtility.TryTransferToAdjacentHolder(item, this, this.Map);
    /// 
    /// 参考来源：左爻特性提取机的 FinishExtraction() 中的邻接检测逻辑
    /// </summary>
    public static class BuildingLinkUtility
    {
        #region 邻接建筑查找

        /// <summary>
        /// 在中心物体的周围8格中查找第一个指定类型的建筑
        /// 
        /// 搜索范围：GenAdj.CellsAdjacent8Way（8方向相邻）
        /// 返回：找到的第一个匹配建筑，未找到返回 null
        /// </summary>
        /// <typeparam name="T">目标建筑类型</typeparam>
        /// <param name="center">中心物体（通常是当前建筑）</param>
        /// <returns>找到的建筑实例或 null</returns>
        public static T FindAdjacentBuilding<T>(Thing center) where T : Building
        {
            if (center == null || center.Map == null) return null;

            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(center))
            {
                List<Thing> things = cell.GetThingList(center.Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is T building) return building;
                }
            }
            return null;
        }

        /// <summary>
        /// 在中心物体的周围8格中查找所有指定类型的建筑
        /// 
        /// 返回列表去重，保证每个建筑只出现一次
        /// 适用于一对多场景（如多个仓库）
        /// </summary>
        /// <typeparam name="T">目标建筑类型</typeparam>
        /// <param name="center">中心物体</param>
        /// <returns>找到的所有匹配建筑列表（可能为空但不会为null）</returns>
        public static List<T> FindAdjacentBuildings<T>(Thing center) where T : Building
        {
            List<T> results = new List<T>();
            if (center == null || center.Map == null) return results;

            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(center))
            {
                List<Thing> things = cell.GetThingList(center.Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is T building && !results.Contains(building))
                    {
                        results.Add(building);
                    }
                }
            }
            return results;
        }

        /// <summary>
        /// 在中心物体周围8格中查找实现 IThingHolder 接口的建筑
        /// 用于通用的容器建筑查找
        /// </summary>
        /// <param name="center">中心物体</param>
        /// <returns>找到的第一个容器建筑或 null</returns>
        public static IThingHolder FindAdjacentHolder(Thing center)
        {
            if (center == null || center.Map == null) return null;

            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(center))
            {
                List<Thing> things = cell.GetThingList(center.Map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is IThingHolder holder && things[i] is Building)
                        return holder;
                }
            }
            return null;
        }

        #endregion

        #region 物品传输

        /// <summary>
        /// 尝试将单个物品传输到相邻的 IThingHolder 建筑中
        /// 
        /// 工作流程：
        /// 1. 遍历周围8格的所有建筑
        /// 2. 找到第一个可用的 IThingHolder
        /// 3. 尝试调用 TryAdd() 将物品装入
        /// 4. 成功后播放传输特效并返回 true
        /// 
        /// 注意：
        /// - 只会尝试存入第一个成功的容器，不会分散到多个容器
        /// - 物品本身不会被销毁或修改（由调用方管理）
        /// - 如果所有相邻容器都满了或不存在，返回 false
        /// </summary>
        /// <param name="item">要传输的物品</param>
        /// <param name="center">源建筑位置参考</param>
        /// <param name="map">所在地图</param>
        /// <returns>是否成功传输</returns>
        public static bool TryTransferToAdjacentHolder(Thing item, Thing center, Map map)
        {
            if (item == null || center == null || map == null) return false;

            Vector3 centerPos = center.DrawPos;

            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(center))
            {
                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i] is IThingHolder holder)
                    {
                        ThingOwner thingOwner = holder.GetDirectlyHeldThings();
                        if (thingOwner != null && thingOwner.TryAdd(item))
                        {
                            PlayTransferEffect(centerPos, things[i].DrawPos, map);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 尝试将物品列表批量传输到相邻容器
        /// 逐个物品尝试传输，直到全部完成或无法继续
        /// </summary>
        /// <param name="items">要传输的物品列表</param>
        /// <param name="center">源建筑位置参考</param>
        /// <param name="map">所在地图</param>
        /// <returns>成功传输的物品数量</returns>
        public static int TryTransferMultipleToAdjacent(List<Thing> items, Thing center, Map map)
        {
            if (items == null || items.Count == 0) return 0;

            int successCount = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (TryTransferToAdjacentHolder(items[i], center, map))
                {
                    successCount++;
                    items.RemoveAt(i);
                }
            }
            return successCount;
        }

        #endregion

        #region 视觉特效

        /// <summary>
        /// 播放物品传输成功特效
        /// 在源位置和目标位置各生成一个电火花效果
        /// 表示"能量/数据流动"的视觉反馈
        /// </summary>
        /// <param name="fromPos">源位置</param>
        /// <param name="toPos">目标位置</param>
        /// <param name="map">所在地图</param>
        public static void PlayTransferEffect(Vector3 fromPos, Vector3 toPos, Map map)
        {
            FleckMaker.ThrowMicroSparks(fromPos, map);
            FleckMaker.ThrowMicroSparks(toPos, map);
        }

        /// <summary>
        /// 播放增强版传输特效（用于重要操作）
        /// 包含电火花 + 光线闪击效果
        /// </summary>
        /// <param name="fromPos">源位置</param>
        /// <param name="toPos">目标位置</param>
        /// <param name="map">所在地图</param>
        public static void PlayEnhancedTransferEffect(Vector3 fromPos, Vector3 toPos, Map map)
        {
            FleckMaker.ThrowMicroSparks(fromPos, map);
            FleckMaker.ThrowMicroSparks(toPos, map);
            FleckMaker.ThrowDustPuff(fromPos, map, 0.5f);
        }

        #endregion

        #region 辅助查询

        /// <summary>
        /// 检查周围是否有指定类型的建筑
        /// 用于条件判断（如Gizmo启用/禁用）
        /// </summary>
        /// <typeparam name="T">目标建筑类型</typeparam>
        /// <param name="center">中心物体</param>
        /// <returns>是否存在至少一个相邻的目标建筑</returns>
        public static bool HasAdjacentBuilding<T>(Thing center) where T : Building
        {
            return FindAdjacentBuilding<T>(center) != null;
        }

        /// <summary>
        /// 获取周围指定类型建筑的数量
        /// 用于信息显示（如检视面板显示"连接了N个仓库"）
        /// </summary>
        /// <typeparam name="T">目标建筑类型</typeparam>
        /// <param name="center">中心物体</param>
        /// <returns>相邻建筑数量</returns>
        public static int CountAdjacentBuildings<T>(Thing center) where T : Building
        {
            return FindAdjacentBuildings<T>(center).Count;
        }

        #endregion
    }
}

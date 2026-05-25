using System.Collections.Generic;
using RimWorld;
using Verse;

namespace QING_Traits.ConditionCheckers
{
    /// <summary>
    /// 条件检测上下文
    /// 包含检测时需要的所有信息
    /// </summary>
    public class ConditionCheckContext
    {
        /// <summary>
        /// 被检测的Pawn
        /// </summary>
        public Pawn Pawn { get; set; }

        /// <summary>
        /// 当前游戏刻
        /// </summary>
        public int CurrentTick { get; set; }

        /// <summary>
        /// 检测来源（用于日志和调试）
        /// </summary>
        public string Source { get; set; }

        /// <summary>
        /// 触发者（如攻击者、治疗者等）
        /// </summary>
        public Pawn Instigator { get; set; }

        /// <summary>
        /// 伤害信息（用于伤害相关检测）
        /// </summary>
        public DamageInfo? DamageInfo { get; set; }

        /// <summary>
        /// 房间信息（用于房间相关检测）
        /// </summary>
        public Room Room { get; set; }

        /// <summary>
        /// 地图
        /// </summary>
        public Map Map { get; set; }

        /// <summary>
        /// 额外数据字典（用于传递自定义参数）
        /// 性能优化：延迟初始化，避免每次创建Context都分配空字典
        /// 只有在真正需要存储额外数据时才创建字典实例
        /// </summary>
        private Dictionary<string, object> _extraData;

        /// <summary>
        /// 获取或创建额外数据字典（延迟初始化）
        /// </summary>
        public Dictionary<string, object> ExtraData
        {
            get => _extraData ??= [];
            set => _extraData = value;
        }

        /// <summary>
        /// 检测结果详情（可由检测器填充）
        /// </summary>
        public string ResultDetail { get; set; }

        /// <summary>
        /// 检测是否通过
        /// </summary>
        public bool IsConditionMet { get; set; }

        /// <summary>
        /// 创建空的上下文
        /// </summary>
        public ConditionCheckContext()
        {
            CurrentTick = Find.TickManager?.TicksGame ?? 0;
        }

        /// <summary>
        /// 创建针对指定Pawn的上下文
        /// </summary>
        public ConditionCheckContext(Pawn pawn)
        {
            Pawn = pawn;
            CurrentTick = Find.TickManager?.TicksGame ?? 0;
            Map = pawn?.Map;
            Room = pawn?.GetRoom();
        }

        /// <summary>
        /// 创建针对伤害的上下文
        /// </summary>
        public ConditionCheckContext(Pawn pawn, DamageInfo dinfo)
        {
            Pawn = pawn;
            DamageInfo = dinfo;
            CurrentTick = Find.TickManager?.TicksGame ?? 0;
            Map = pawn?.Map;
            Room = pawn?.GetRoom();
            Instigator = dinfo.Instigator as Pawn;
        }

        /// <summary>
        /// 获取额外数据
        /// </summary>
        public T GetExtraData<T>(string key, T defaultValue = default)
        {
            if (ExtraData.TryGetValue(key, out object value) && value is T typedValue)
            {
                return typedValue;
            }
            return defaultValue;
        }

        /// <summary>
        /// 设置额外数据
        /// </summary>
        public void SetExtraData<T>(string key, T value)
        {
            ExtraData[key] = value;
        }

        /// <summary>
        /// 克隆上下文
        /// </summary>
        public ConditionCheckContext Clone()
        {
            return new ConditionCheckContext
            {
                Pawn = Pawn,
                CurrentTick = CurrentTick,
                Source = Source,
                Instigator = Instigator,
                DamageInfo = DamageInfo,
                Room = Room,
                Map = Map,
                // 只在源对象有数据时才复制字典（避免不必要的分配）
                ExtraData = _extraData != null ? new Dictionary<string, object>(_extraData) : null,
                ResultDetail = ResultDetail,
                IsConditionMet = IsConditionMet
            };
        }
    }
}

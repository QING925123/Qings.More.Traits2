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
        internal bool IncludeDetail { get; set; } = true;
        // 只在本轮同一角色的多档规则间共享，不随 Clone 或下一轮绑定传递。
        internal (int Tick, int Length, int Injuries, int Parts)? OldInjuries;
        private Pawn _pawn;
        private Room _room;
        private Map _map;
        private bool _roomResolved;
        private bool _mapResolved;

        /// <summary>
        /// 被检测的Pawn。变更时让 Room/Map 缓存在下次访问时重新解析。
        /// </summary>
        public Pawn Pawn
        {
            get => _pawn;
            set
            {
                _pawn = value;
                OldInjuries = null;
                _roomResolved = false;
                _mapResolved = false;
            }
        }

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
        /// 房间信息（用于房间相关检测）。惰性解析，只有检测器真正读取时才访问 Pawn.GetRoom()。
        /// </summary>
        public Room Room
        {
            get
            {
                if (!_roomResolved)
                {
                    _roomResolved = true;
                    _room = _pawn?.GetRoom();
                }
                return _room;
            }
            set
            {
                _room = value;
                _roomResolved = true;
            }
        }

        /// <summary>
        /// 地图（惰性解析）
        /// </summary>
        public Map Map
        {
            get
            {
                if (!_mapResolved)
                {
                    _mapResolved = true;
                    _map = _pawn?.Map;
                }
                return _map;
            }
            set
            {
                _map = value;
                _mapResolved = true;
            }
        }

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
            CurrentTick = GenTicks.TicksGame;
        }

        /// <summary>
        /// 创建针对指定Pawn的上下文
        /// </summary>
        public ConditionCheckContext(Pawn pawn)
        {
            Pawn = pawn;
            CurrentTick = GenTicks.TicksGame;
        }

        /// <summary>
        /// 创建针对伤害的上下文
        /// </summary>
        public ConditionCheckContext(Pawn pawn, DamageInfo dinfo)
        {
            Pawn = pawn;
            DamageInfo = dinfo;
            CurrentTick = GenTicks.TicksGame;
            Instigator = dinfo.Instigator as Pawn;
        }

        /// <summary>
        /// 获取额外数据
        /// </summary>
        public T GetExtraData<T>(string key, T defaultValue = default)
        {
            if (_extraData != null && _extraData.TryGetValue(key, out object value) && value is T typedValue)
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
                IncludeDetail = IncludeDetail,
                ResultDetail = ResultDetail,
                IsConditionMet = IsConditionMet
            };
        }
    }
}

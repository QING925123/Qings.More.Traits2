using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
	/// <summary>
	/// 情绪辐振状态数据类
	/// </summary>
	public class QXFZState : IExposable
	{
		public int stage;
		public string pawnName;
		public int lastUpdateTick;

		public QXFZState() { }

		public QXFZState(int stage, string pawnName, int lastUpdateTick)
		{
			this.stage = stage;
			this.pawnName = pawnName;
			this.lastUpdateTick = lastUpdateTick;
		}

		public void ExposeData()
		{
			Scribe_Values.Look(ref stage, "stage", -1);
			Scribe_Values.Look(ref pawnName, "pawnName");
			Scribe_Values.Look(ref lastUpdateTick, "lastUpdateTick", 0);
		}
	}

	/// <summary>
	/// 情绪辐振管理器 - 管理情绪辐振状态的缓存和更新
	/// 
	/// 性能优化（v2）：
	/// - 维护每个地图的情绪辐振者列表（避免每次都遍历所有殖民者）
	/// - 只在列表变化或定期时重新计算阶段
	/// - 预期性能提升：CalculateQXFZStage调用从O(N)降为O(M)，M为情绪辐振者数量
	/// </summary>
	public class GameComponent_QXFZManager : GameComponent
	{
		private static GameComponent_QXFZManager _instance;

		/// <summary>
		/// 情绪辐振状态缓存：Map -> 状态数据
		/// </summary>
		private readonly Dictionary<Map, QXFZState> qxfzStates = [];

		/// <summary>
		/// ✅ 性能优化：情绪辐振者缓存列表（Map -> 该地图的所有情绪辐振者Pawn集合）
		/// 避免每次 CalculateQXFZStage 都遍历所有殖民者查找情绪辐振者
		/// </summary>
		private readonly Dictionary<Map, List<Pawn>> cachedQXFZPawns = [];

		/// <summary>
		/// 上次刷新情绪辐振者列表的时间戳
		/// </summary>
		private readonly Dictionary<Map, int> lastQXFZListRefreshTicks = [];

		/// <summary>
		/// 情绪辐振者列表刷新间隔（Tick）
		/// 500 Tick ≈ 8秒，平衡性能与实时性
		/// </summary>
		private const int QXFZ_LIST_REFRESH_INTERVAL = 500;

		/// <summary>
		/// 更新间隔（Tick）
		/// 360 Tick ≈ 6秒，确保情绪辐振状态及时更新，避免Thought系统长期使用旧数据
		/// </summary>
		private const int UpdateInterval = 360;
        internal const float WarmThreshold = 0.8f;
        internal const float HappyThreshold = 0.5f;
        internal const float LowThreshold = 0.2f;

		/// <summary>
		/// 全局单例访问
		/// </summary>
		public static GameComponent_QXFZManager Instance => _instance;

		/// <summary>
		/// 构造函数
		/// </summary>
		public GameComponent_QXFZManager(Game game)
		{
			if (game == null)
			{
				LogUtil.Warning("[QXFZManager] game 参数为 null");
				return;
			}
			_instance = this;
		}

		/// <summary>
		/// 游戏加载后调用
		/// </summary>
		public override void LoadedGame()
		{
			base.LoadedGame();
			_instance = this;

			// 清理无效的地图引用
			CleanupInvalidMaps();
		}

		/// <summary>
		/// 序列化/反序列化数据（用于存档支持）
		/// 注意：qxfzStates只是缓存数据，不需要保存到存档中，加载后会重新计算
		/// </summary>
		public override void ExposeData()
		{
			base.ExposeData();
			// 不保存qxfzStates字典，因为它只是缓存数据，加载后会重新计算
		}

		#region 统一调度器入口

		/// <summary>
		/// 由 UnifiedTickScheduler 每360tick调用
		/// 替代原来的 GameComponentTick
		/// </summary>
		public static void DoTick()
		{
			Current.Game?.GetComponent<GameComponent_QXFZManager>()?.DoTickInternal();
		}

		#endregion

		/// <summary>
		/// 内部Tick逻辑
		/// </summary>
		private void DoTickInternal()
		{
			UpdateAllQXFZStates();
		}

		/// <summary>
		/// 更新所有地图的情绪辐振状态
		/// </summary>
		private void UpdateAllQXFZStates()
		{
			if (Find.Maps == null) return;

			foreach (var map in Find.Maps)
			{
				UpdateQXFZState(map);
			}
		}

		/// <summary>
		/// 更新单个地图的情绪辐振状态
		/// </summary>
        internal void Invalidate(Map map)
        {
            if (map == null) return;
            lastQXFZListRefreshTicks.Remove(map);
            UpdateQXFZState(map);
        }

		private void UpdateQXFZState(Map map)
		{
			if (map == null) return;

			// 安全检查：确保游戏已经完全初始化
			if (Current.ProgramState != ProgramState.Playing) return;

			// ✅ 性能优化：优先使用缓存的情绪辐振者列表
			var qxfzPawns = GetCachedQXFZPawns(map);

			if (qxfzPawns == null || qxfzPawns.Count == 0)
			{
				if (qxfzStates.TryGetValue(map, out var empty) && empty != null && empty.stage == -1 && empty.pawnName == "")
					empty.lastUpdateTick = GenTicks.TicksAbs;
				else qxfzStates[map] = new QXFZState(-1, "", GenTicks.TicksAbs);
				return;
			}

			// ✅ 修复：计算每个情绪辐振者的阶段，取最严重的（最大值）
			// 阶段定义：0=温暖(>80%)  1=愉悦(50-80%)  2=沉闷(20-50%)  3=压抑(<20%)  4=崩溃
			// 数字越大 = 心情越差 = 影响越严重
			int maxStage = -1;
			string worstPawnName = "";

			for (int i = 0; i < qxfzPawns.Count; i++)
			{
				Pawn pawn = qxfzPawns[i];
				if (pawn == null) continue;
				int stage = CalculatePawnQXFZStage(pawn);

				// ✅ 取最大值（最严重的阶段）
				if (stage > maxStage)
				{
					maxStage = stage;
					worstPawnName = pawn.LabelShort;
				}
			}

			int currentTick = GenTicks.TicksAbs;
			qxfzStates[map] = new QXFZState(maxStage, worstPawnName, currentTick);
		}

		/// <summary>
		/// ✅ 性能优化：获取指定地图的情绪辐振者缓存列表
		/// 
		/// 工作原理：
		/// - 如果缓存有效（未过期），直接返回缓存的列表（O(1)）
		/// - 如果缓存已过期或不存在，重新扫描所有殖民者并更新缓存
		/// 
		/// 性能提升：
		/// - 避免每次 CalculateQXFZStage 都遍历所有殖民者（O(N)）
		/// - 改为只在缓存过期时才全量扫描，平时直接用缓存（O(M)，M=情绪辐振者数量）
		/// </summary>
		private List<Pawn> GetCachedQXFZPawns(Map map)
		{
			if (map == null) return null;

			int currentTick = GenTicks.TicksGame;

			// 检查缓存是否存在且未过期
			if (cachedQXFZPawns.TryGetValue(map, out var cachedList) &&
			    lastQXFZListRefreshTicks.TryGetValue(map, out int lastRefresh) &&
			    currentTick - lastRefresh < QXFZ_LIST_REFRESH_INTERVAL)
			{
				return cachedList;  // 缓存有效，直接返回
			}

			// 缓存过期或不存在：重新扫描
			return RefreshQXFZPawnsCache(map);
		}

		/// <summary>
		/// 刷新指定地图的情绪辐振者缓存列表
		/// </summary>
		private List<Pawn> RefreshQXFZPawnsCache(Map map)
		{
			if (map?.mapPawns == null) return null;

			if (!cachedQXFZPawns.TryGetValue(map, out var qxfzPawns) || qxfzPawns == null) qxfzPawns = [];
			else qxfzPawns.Clear();
			var freeColonists = map.mapPawns.FreeColonistsSpawned;
			
			if (freeColonists == null)
			{
				cachedQXFZPawns[map] = qxfzPawns;
				lastQXFZListRefreshTicks[map] = GenTicks.TicksGame;
				return qxfzPawns;
			}

			// 扫描所有殖民者，找出拥有 QING_QXFZ 特性的
			for (int i = 0; i < freeColonists.Count; i++)
			{
				Pawn p = freeColonists[i];
				if (p?.story?.traits?.allTraits == null) continue;

				var traits = p.story.traits.allTraits;
				for (int t = 0; t < traits.Count; t++)
				{
					if (traits[t] is { Suppressed: false } trait && trait.def?.defName == "QING_QXFZ")
					{
						qxfzPawns.Add(p);
						break;
					}
				}
			}

			// 更新缓存
			cachedQXFZPawns[map] = qxfzPawns;
			lastQXFZListRefreshTicks[map] = GenTicks.TicksGame;

			return qxfzPawns;
		}

		/// <summary>
		/// 获取情绪辐振阶段
		/// </summary>
		public int GetQXFZStage(Map map)
		{
			if (map == null) return -1;

			// 检查缓存是否存在
			if (qxfzStates.TryGetValue(map, out var state))
			{
				return state.stage;
			}

			// 如果缓存不存在，立即计算
			UpdateQXFZState(map);
			return qxfzStates.TryGetValue(map, out var newState) ? newState.stage : -1;
		}

		/// <summary>
		/// 获取情绪辐振者名称
		/// </summary>
		public string GetQXFZNamer(Map map)
		{
			if (map == null) return "someone";

			// 检查缓存是否存在
			if (qxfzStates.TryGetValue(map, out var state))
			{
				return state.pawnName;
			}

			// 如果缓存不存在，立即计算
			UpdateQXFZState(map);
			return qxfzStates.TryGetValue(map, out var newState) ? newState.pawnName : "someone";
		}

		/// <summary>
		/// 计算单个角色的情绪辐振阶段
		/// </summary>
		private int CalculatePawnQXFZStage(Pawn pawn)
		{
			// 优先检查是否处于精神崩溃状态
			if (pawn.MentalStateDef != null)
				return 4;

			// 获取心情值（0.0-1.0）
			float moodLevel = pawn.needs?.mood?.CurLevelPercentage ?? 0.5f;

			// 根据心情值返回对应阶段
			// Stage 0: 心情 > 80% (温暖)
			if (moodLevel > WarmThreshold)
				return 0;
			// Stage 1: 50% < 心情 ≤ 80% (愉悦)
			else if (moodLevel > HappyThreshold)
				return 1;
			// Stage 2: 20% < 心情 ≤ 50% (沉闷)
			else if (moodLevel > LowThreshold)
				return 2;
			// Stage 3: 心情 ≤ 20% (压抑)
			else
				return 3;
		}

		/// <summary>
		/// 清理无效的地图引用
		/// </summary>
		private void CleanupInvalidMaps()
		{
			if (qxfzStates == null) return;

			var mapsToRemove = new List<Map>();
			foreach (var kvp in qxfzStates)
			{
				if (kvp.Key == null || kvp.Key.Disposed)
				{
					mapsToRemove.Add(kvp.Key);
				}
			}

			foreach (var map in mapsToRemove)
			{
				qxfzStates.Remove(map);
			}
		}
	}
}

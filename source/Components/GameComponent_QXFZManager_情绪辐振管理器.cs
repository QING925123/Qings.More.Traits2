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
	/// </summary>
	public class GameComponent_QXFZManager : GameComponent
	{
		private static GameComponent_QXFZManager _instance;

		/// <summary>
		/// 情绪辐振状态缓存：Map -> 状态数据
		/// </summary>
		private readonly Dictionary<Map, QXFZState> qxfzStates = [];

		/// <summary>
		/// 更新间隔（Tick）
		/// </summary>
		private const int UpdateInterval = 1000;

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
				Log.Warning("[QXFZManager] game 参数为 null");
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

		/// <summary>
		/// 每帧更新
		/// </summary>
		public override void GameComponentTick()
		{
			base.GameComponentTick();

			// 使用间隔检查优化性能
			if (!GenTicks.IsTickInterval(UpdateInterval)) return;

			// 定期更新所有地图的情绪辐振状态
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
		private void UpdateQXFZState(Map map)
		{
			if (map == null) return;

			// 安全检查：确保游戏已经完全初始化
			if (Current.ProgramState != ProgramState.Playing) return;

			var (stage, pawnName) = CalculateQXFZStage(map);
			int currentTick = GenTicks.TicksAbs;

			// 更新缓存
			qxfzStates[map] = new QXFZState(stage, pawnName, currentTick);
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
		/// 计算情绪辐振阶段（取所有情绪辐振者中最低的心情阶段）
		/// </summary>
		private (int stage, string pawnName) CalculateQXFZStage(Map map)
		{
			if (map == null || map.mapPawns == null) return (-1, "");

			// 获取地图上拥有情绪辐振特性的角色
			var qxfzPawns = map.mapPawns.FreeColonistsSpawned.Where(p =>
				p.story?.traits?.allTraits != null &&
				p.story.traits.allTraits.Any(t => t.def.defName == "QING_QXFZ")
			).ToList();

			if (qxfzPawns.Count == 0) return (-1, "");

			// 计算每个情绪辐振者的阶段，取最低的
			int minStage = int.MaxValue;
			string worstPawnName = "";

			foreach (var pawn in qxfzPawns)
			{
				if (pawn == null) continue;
				int stage = CalculatePawnQXFZStage(pawn);
				if (stage < minStage)
				{
					minStage = stage;
					worstPawnName = pawn.LabelShort;
				}
			}

			return (minStage, worstPawnName);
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
			if (moodLevel > 0.8f)
				return 0;
			// Stage 1: 50% < 心情 ≤ 80% (愉悦)
			else if (moodLevel > 0.5f)
				return 1;
			// Stage 2: 20% < 心情 ≤ 50% (沉闷)
			else if (moodLevel > 0.2f)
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

using RimWorld;
using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
	/// <summary>
	/// 技能引用计数项 - 用于简化序列化的单个条目
	/// </summary>
	public class AbilityRefCountEntry : IExposable
	{
		public Pawn pawn;
		public AbilityDef abilityDef;
		public int count;

		public AbilityRefCountEntry() { }

		public AbilityRefCountEntry(Pawn pawn, AbilityDef abilityDef, int count)
		{
			this.pawn = pawn;
			this.abilityDef = abilityDef;
			this.count = count;
		}

		public void ExposeData()
		{
			Scribe_References.Look(ref pawn, "pawn");
			Scribe_Defs.Look(ref abilityDef, "abilityDef");
			Scribe_Values.Look(ref count, "count", 0);
		}
	}

	/// <summary>
	/// 技能引用计数管理器 - 管理特性技能的引用计数
	/// </summary>
	public class GameComponent_AbilityRefManager : GameComponent
	{
		private static GameComponent_AbilityRefManager _instance;

		/// <summary>
		/// 技能引用计数：Pawn -> (技能定义 -> 引用计数) - 运行时使用
		/// </summary>
		private Dictionary<Pawn, Dictionary<AbilityDef, int>> abilityRefCounts = [];

		/// <summary>
		/// 序列化使用的列表 - 用于存档
		/// </summary>
		private List<AbilityRefCountEntry> savedEntries = [];

		/// <summary>
		/// 全局单例访问
		/// </summary>
		public static GameComponent_AbilityRefManager Instance => _instance;

		/// <summary>
		/// 构造函数
		/// </summary>
		public GameComponent_AbilityRefManager(Game game)
		{
			if (game == null)
			{
				Log.Warning("[AbilityRefManager] game 参数为 null");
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

			// 从保存的条目重建字典
			RebuildDictionaryFromEntries();

			// 清理无效的Pawn引用
			CleanupInvalidPawns();
		}

		/// <summary>
		/// 从保存的条目重建运行时字典
		/// </summary>
		private void RebuildDictionaryFromEntries()
		{
			abilityRefCounts = [];
			foreach (var entry in savedEntries)
			{
				if (entry.pawn != null && entry.abilityDef != null)
				{
					if (!abilityRefCounts.TryGetValue(entry.pawn, out var counts))
					{
						counts = [];
						abilityRefCounts[entry.pawn] = counts;
					}
					counts[entry.abilityDef] = entry.count;
				}
			}
			savedEntries = [];
		}

		/// <summary>
		/// 从运行时字典构建保存条目
		/// </summary>
		private void BuildEntriesFromDictionary()
		{
			savedEntries = [];
			foreach (var pawnKvp in abilityRefCounts)
			{
				if (pawnKvp.Key != null)
				{
					foreach (var abilityKvp in pawnKvp.Value)
					{
						if (abilityKvp.Key != null)
						{
							savedEntries.Add(new AbilityRefCountEntry(pawnKvp.Key, abilityKvp.Key, abilityKvp.Value));
						}
					}
				}
			}
		}

		/// <summary>
		/// 序列化/反序列化数据（用于存档支持）
		/// </summary>
		public override void ExposeData()
		{
			base.ExposeData();

			if (Scribe.mode == LoadSaveMode.Saving)
			{
				// 保存时，从字典构建条目列表
				BuildEntriesFromDictionary();
			}

			// 序列化条目列表
			Scribe_Collections.Look(ref savedEntries, "abilityRefEntries", LookMode.Deep);

			// 确保列表不为null
			savedEntries ??= [];

			// 加载时在LoadedGame中重建字典
		}

		/// <summary>
		/// 每帧更新
		/// </summary>
		public override void GameComponentTick()
		{
			base.GameComponentTick();

			// 每天清理一次无效的Pawn引用（优化性能）
			if (GenTicks.IsTickInterval(60000))
			{
				CleanupInvalidPawns();
			}
		}

		/// <summary>
		/// 增加技能引用计数
		/// </summary>
		public void IncrementAbilityRefCount(Pawn pawn, AbilityDef ability)
		{
			if (pawn == null || ability == null) return;

			if (!abilityRefCounts.TryGetValue(pawn, out var counts))
			{
				counts = [];
				abilityRefCounts[pawn] = counts;
			}

			if (counts.TryGetValue(ability, out int count))
			{
				counts[ability] = ++count;
			}
			else
			{
				counts[ability] = 1;
			}
		}

		/// <summary>
		/// 减少技能引用计数
		/// </summary>
		/// <returns>返回剩余的引用计数</returns>
		public int DecrementAbilityRefCount(Pawn pawn, AbilityDef ability)
		{
			if (pawn == null || ability == null) return 0;

			if (abilityRefCounts.TryGetValue(pawn, out var counts) && counts.TryGetValue(ability, out int count))
			{
				if (--count <= 0)
				{
					counts.Remove(ability);
					if (counts.Count == 0)
					{
						abilityRefCounts.Remove(pawn);
					}
					return 0;
				}
				counts[ability] = count;
				return count;
			}
			return 0;
		}

		/// <summary>
		/// 获取技能引用计数
		/// </summary>
		public int GetAbilityRefCount(Pawn pawn, AbilityDef ability)
		{
			if (pawn == null || ability == null) return 0;

			if (abilityRefCounts.TryGetValue(pawn, out var counts) && counts.TryGetValue(ability, out int count))
			{
				return count;
			}
			return 0;
		}

		/// <summary>
		/// 重置技能引用计数
		/// </summary>
		public void ResetAbilityRefCount(Pawn pawn, AbilityDef ability)
		{
			if (pawn == null || ability == null) return;

			if (abilityRefCounts.TryGetValue(pawn, out var counts))
			{
				counts.Remove(ability);
				if (counts.Count == 0)
				{
					abilityRefCounts.Remove(pawn);
				}
			}
		}

		/// <summary>
		/// 清理角色的所有技能引用计数
		/// </summary>
		public void ClearAbilityRefCounts(Pawn pawn)
		{
			if (pawn == null) return;

			abilityRefCounts.Remove(pawn);
		}

		/// <summary>
		/// 获取角色的所有技能引用计数
		/// </summary>
		public Dictionary<AbilityDef, int> GetAbilityRefCounts(Pawn pawn)
		{
			if (pawn == null || !abilityRefCounts.TryGetValue(pawn, out var counts))
			{
				return [];
			}
			return new Dictionary<AbilityDef, int>(counts);
		}

		/// <summary>
		/// 清理无效的Pawn引用
		/// </summary>
		private void CleanupInvalidPawns()
		{
			if (abilityRefCounts == null) return;

			var pawnsToRemove = new List<Pawn>();
			foreach (var kvp in abilityRefCounts)
			{
				if (kvp.Key == null || kvp.Key.Destroyed || kvp.Key.Dead)
				{
					pawnsToRemove.Add(kvp.Key);
				}
			}

			foreach (var pawn in pawnsToRemove)
			{
				abilityRefCounts.Remove(pawn);
			}
		}

		/// <summary>
		/// 调试：打印所有引用计数
		/// </summary>
		public void DebugPrintAllRefCounts()
		{
			Log.Message("[AbilityRefManager] 当前引用计数统计:");
			foreach (var kvp in abilityRefCounts)
			{
				Log.Message($"  {kvp.Key?.LabelShort ?? "null"}:");
				foreach (var abilityKvp in kvp.Value)
				{
					Log.Message($"    {abilityKvp.Key?.defName ?? "null"}: {abilityKvp.Value}");
				}
			}
		}
	}
}

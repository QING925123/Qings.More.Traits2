using System.Collections.Generic;
using RimWorld;
using Verse;
using System;

namespace QING_Traits
{
	/// <summary>
	/// 技能引用计数管理器 - [已废弃] 空壳类
	///
	/// 此类仅用于向后兼容旧存档。
	/// 原来的功能已完全整合到 Qing_TraitManager 静态类（V2.0优化版，使用ConditionalWeakTable自动内存管理）。
	///
	/// 为什么保留：
	/// - 旧存档中可能保存了此GameComponent的实例
	/// - 删除此类会导致旧存档无法加载
	/// - 此类现在不做任何事情，仅作为空壳存在
	///
	/// 迁移说明：
	/// - 请使用 QING_Traits.Qing_TraitManager 替代
	/// - 新版本使用 ConditionalWeakTable 实现自动内存管理，无需手动清理
	/// </summary>
	[Obsolete("请使用 QING_Traits.Qing_TraitManager 替代（V2.0 ConditionalWeakTable优化版）", error: false)]
	public class GameComponent_AbilityRefManager : GameComponent
	{
		// 保持与旧版本一致的字段声明（存档兼容性）
		public List<AbilityRefCountEntry> savedEntries = [];

		// 无参数构造函数（必须保留以满足序列化要求）
		public GameComponent_AbilityRefManager()
		{
			savedEntries = [];
		}

		// 带 Game 参数的构造函数（必须保留以符合GameComponent基类约定）
		public GameComponent_AbilityRefManager(Game _)
		{
			savedEntries = [];
		}

		public override void ExposeData()
		{
			Scribe_Collections.Look(ref savedEntries, "abilityRefEntries", LookMode.Deep);
			savedEntries ??= [];
		}

		public override void FinalizeInit()
		{
		}

		public override void LoadedGame()
		{
		}

		// 【已移除】GameComponentTick() / GameComponentUpdate() 两个空实现。
		// 它们每 tick / 每帧都会被原版 GameComponentUtility 调用一次，却什么也不做
		// （本类是 [Obsolete] 的存档兼容壳，真正的引用计数已迁到 Qing_TraitManager）。
		// 空 override 本身的调用开销虽小，但它在最热的路径上，且删掉对存档零影响 ——
		// 原版是按类型反射收集组件的，不存在"缺了 override 就少触发"的问题。
	}

	/// <summary>
	/// 技能引用计数项 - [已废弃] 仅用于存档兼容性
	/// </summary>
	[Obsolete("此类仅用于旧存档兼容，新代码请使用 Qing_TraitManager", error: false)]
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
}

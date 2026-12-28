#nullable enable
using System.Runtime.CompilerServices;
using RimWorld;

namespace QING_Traits;

/// <summary>
/// 第三方在 Def 加载后按技能接管本模组的动作列表。重复调用幂等，随 Def 重建失效。
/// 不修改原版 Effecter、独立飞行粒子、音效、震屏或技能结算。仅在游戏主线程调用。
/// </summary>
public static class QingAbilityFxAPI
{
    private sealed class Flags
    {
        internal bool Warmup, Finish;
    }

    private static readonly ConditionalWeakTable<AbilityDef, Flags> suppressed = new();

    /// <summary>接管前摇动作及其中断消散。</summary>
    public static void SuppressWarmup(AbilityDef def) => suppressed.GetOrCreateValue(def).Warmup = true;

    /// <summary>接管成功动作及其余韵。</summary>
    public static void SuppressFinish(AbilityDef def) => suppressed.GetOrCreateValue(def).Finish = true;

    // 没有前摇扩展的持续任务也尊重外部接管。
    internal static bool Active(string id) => Qing_Mod.Settings?.AllowsVisual(id) != false;

    internal static bool AllowsTask(AbilityDef def) =>
        Active(def.defName) && (!suppressed.TryGetValue(def, out var flags) || !flags.Warmup);

    // 旧版重置包直接清空公开字段。每次读取实时列表，不能缓存启动时的副本。
    internal static bool Allows(AbilityDef def, QING_AbilityExtension_ContinuousFx fx, bool finish)
    {
        if (!Active(def.defName)) return false;
        if ((finish ? fx.finish : fx.warmup) is not { Count: > 0 }) return false;
        return !suppressed.TryGetValue(def, out var flags) || !(finish ? flags.Finish : flags.Warmup);
    }
}

using Verse;

namespace QING_Traits;

// 同一 tick 内的多次伤害也要独立。序号按游戏保存，避免读档后复用本 tick 已抽过的值。
internal sealed class AttackSequence : GameComponent
{
    private int tick = -1;
    private int serial;

    public AttackSequence(Game game) { }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref tick, "qingAttackTick", -1);
        Scribe_Values.Look(ref serial, "qingAttackSerial", 0);
    }

    internal static int Next()
    {
        var sequence = Current.Game?.GetComponent<AttackSequence>();
        return sequence?.NextFor(GenTicks.TicksGame) ?? 0;
    }

    internal int NextFor(int now)
    {
        if (tick != now)
        {
            tick = now;
            serial = 0;
        }
        return ++serial;
    }
}

internal readonly struct AttackRoll
{
    private readonly int chanceIndex;
    internal readonly int EffectIndex;

    internal AttackRoll(int attacker, int serial, string trait, int slot, string group)
    {
        int key = Gen.HashCombineInt(Gen.HashCombineInt(attacker, serial),
            MPSafeRandom.DeterministicStringHash(trait));
        EffectIndex = Gen.HashCombineInt(Gen.HashCombineInt(key, 0), slot);
        // 同组只共享触发抽样，部位、免疫、冷却仍按效果独立处理。
        chanceIndex = string.IsNullOrEmpty(group) ? EffectIndex
            : Gen.HashCombineInt(Gen.HashCombineInt(key, 1), MPSafeRandom.DeterministicStringHash(group));
    }

    internal bool Passes(Pawn target, float chance) =>
        chance >= 1f || (chance > 0f && MPSafeRandom.Value(target, "AttackEffectChance", chanceIndex) < chance);
}

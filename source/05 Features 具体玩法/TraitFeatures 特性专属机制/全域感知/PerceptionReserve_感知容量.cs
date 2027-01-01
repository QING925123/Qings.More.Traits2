#nullable enable
using System;

namespace QING_Traits;

// 一点容量分成 60 份。每刻扣 3 份，反复切换也不会丢掉不足整点的消耗。
internal sealed class PerceptionReserve
{
    internal const int Units = 60;
    internal int charge = -1;
    internal int lastTick = -1;
    internal int recoverAt;
    internal int unlockAt;
    internal bool active;
    internal int Maximum { get; private set; }
    internal bool Locked(int now) => now < unlockAt;

    internal void Stop(int now, int delay)
    {
        if (!active) return;
        active = false;
        recoverAt = now + delay;
    }

    // 返回 true 只表示本次调用刚刚耗尽，虚弱只结算一次。
    internal bool Advance(int now, int maximum, int drain, int recoveryPercent, int delay, int cooldown)
    {
        Maximum = Math.Max(0, maximum);
        int elapsed = lastTick < 0 ? 0 : Math.Max(0, now - lastTick);
        lastTick = now;
        long cap = (long)Maximum * Units;
        if (charge < 0) charge = (int)cap;
        charge = (int)Math.Min(charge, cap);
        if (active)
        {
            if (charge == 0) Stop(now, delay);
            else return Spend(now, (long)drain * elapsed, delay, cooldown);
        }
        int ticks = Math.Min(elapsed, Math.Max(0, now - recoverAt));
        // 每 100 刻为一个完整的百分比周期，保留跨刻的取整余量。
        long rate = (long)Maximum * recoveryPercent;
        long fraction = (now - ticks) % 100 * rate % 100;
        long gain = (ticks * rate + fraction) / 100;
        charge = (int)Math.Min(cap, charge + gain);
        return false;
    }

    internal bool Spend(int now, long units, int delay, int cooldown)
    {
        if (!active) return false;
        charge = (int)Math.Max(0L, charge - units);
        if (charge > 0) return false;
        Stop(now, delay);
        unlockAt = now + cooldown;
        return true;
    }
}

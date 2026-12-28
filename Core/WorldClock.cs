using System;

namespace Luminology.Core;

// Turns a tick count into world time. It holds only the tick, so it can never drift.
public readonly struct WorldClock(ulong tick)
{
    // Changing this changes the results, so it is a constant.
    public const int TicksPerSecond = 64;

    // A world day lasts 24 sim minutes, so one world hour lasts one sim minute.
    public const int SecondsPerDay = 24 * 60;
    public const ulong TicksPerDay = TicksPerSecond * SecondsPerDay;

    public ulong Day => tick / TicksPerDay;

    // Ticks so far into the current day cycle.
    private ulong TicksIntoDay => tick % TicksPerDay;

    // Daylight lasts from 06:00 to 18:00.
    public bool IsDaytime =>
        TicksIntoDay is >= TicksPerDay / 4 and < TicksPerDay * 3 / 4;

    // Shown on a 24-hour face, however long a world day lasts in sim time.
    public TimeSpan TimeOfDay
    {
        get
        {
            var ticksIntoDay = (long)TicksIntoDay;
            return TimeSpan.FromTicks(ticksIntoDay * TimeSpan.TicksPerDay / (long)TicksPerDay);
        }
    }


    public override string ToString() => $"Day {Day}, {TimeOfDay:hh\\:mm}";
}
using System;

namespace Luminology.Core.Ticking;

/// WHAT A TICKER IS
///
/// Every tick listen gets one Ticker. Think of it as a time card
/// at a factory. The card remembers when the worker last got paid, and every payday it pays
/// for exactly the hours since then. Never an hour twice, never an hour missing.
///
/// Here the hours are ticks, and payday is the listener's turn in its TickSchedule.
///
/// HOW IT HANDS OUT TIME
///
/// CoveredUntil is the first tick that the listener has not been given yet. Every turn gives
/// it all the ticks from CoveredUntil up to and including the current tick, then moves
/// CoveredUntil past the current tick.
///
///   A minute ticker joins at tick 100 and lands in slice 5.  CoveredUntil = 100
///   First turn at tick 3845.   ElapsedTicks = 3845 + 1 - 100  = 3746.  CoveredUntil = 3846
///   Second turn at tick 7685.  ElapsedTicks = 7685 + 1 - 3846 = 3840.  CoveredUntil = 7686
///
/// Add up every ElapsedTicks and you get exactly the ticks the listener was listening for.
///
/// STOPPING AND SLEEPING
///
/// A stopped Ticker never runs again. It stops when its owner calls World.RemoveListener, or
/// when the owner leaves the World.
///
/// Listening again never restarts an old Ticker. The World makes a brand new one, so its
/// time starts counting at the new listen. A battery that sleeps for ten years does not wake
/// up with ten years of ElapsedTicks in its lap. It gets only the time since it woke.
///
/// <summary>
/// The time card of one tick listen. It hands out time in whole ticks, so no tick is ever
/// given twice or lost. See the notes above the class for the full story.
/// </summary>
internal sealed class Ticker(TickRate rate, Action<TickEvent> callback)
{
    /// Which TickSchedule this ticker belongs to.
    public TickRate Rate => rate;

    /// True once the listener stopped. A stopped ticker never runs again.
    public bool Stopped { get; set; }

    /// The first tick not yet given to the listener. TickSchedule.Join sets it when the
    /// ticker joins.
    public ulong CoveredUntil { get; set; }

    /// Gives the listener its turn with every tick since its last turn.
    public void Run(ulong tick)
    {
        var elapsedTicks = tick + 1 - CoveredUntil;
        CoveredUntil = tick + 1;
        callback(new TickEvent(elapsedTicks));
    }
}

namespace Luminology.Core.Ticking;

/// One turn for a tick listener. After World.Listen with a TickRate, the callback gets one of
/// these on every turn.
///
/// ELAPSED TICKS
///
/// The number of world ticks since this listener's last turn, or since it started listening
/// if this is its first turn. It never includes time when it was not listening.
///
/// At EveryMinute, ElapsedTicks is usually 60 * WorldClock.TicksPerSecond, 60 * 64 = 3840.
///
/// The first turn is the exception. The listener waits for its slice in the TickSchedule, so
/// its first turn can come sooner than a full minute after it joins. Its first ElapsedTicks
/// is anything from 1 to 3840. For example, a listener that joins at tick 100 and lands in
/// slice 5 first ticks at tick 3845, with ElapsedTicks = 3746. Every turn after that is
/// exactly the full 3840.
///
/// At EveryTick, ElapsedTicks is always 1.
public readonly record struct TickEvent(ulong ElapsedTicks);

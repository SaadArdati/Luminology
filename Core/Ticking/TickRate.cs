namespace Luminology.Core.Ticking;

/// How often a thing gets a turn. Each value is the number of ticks between two turns.
///
/// A TICK RATE IS A CPU BUDGET, NOT A GAME RULE
///
/// A tower that fires every 2 seconds still uses EveryTick. Its fire rate lives inside its own
/// OnTick, counted with ElapsedTicks. TickRate only decides how often the CPU checks in.
///
/// Here is why it matters. Say a far-away city drops its towers to EveryMinute to save CPU.
/// A tower that counts ElapsedTicks still fires 30 shots a minute, just in one burst. A tower
/// whose fire rate WAS its TickRate would fire once a minute, and the city falls to the first
/// goblin that wanders by.
public enum TickRate
{
    EveryTick = 1,
    EverySecond = WorldClock.TicksPerSecond,
    EveryMinute = WorldClock.TicksPerSecond * 60,
}

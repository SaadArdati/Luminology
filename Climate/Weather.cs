using Luminology.Core;
using Luminology.Core.Ticking;
using Luminology.Events;

namespace Luminology.Climate;

// A system that owns the sky. It decides rain once per sim minute (one world hour) and
// follows daylight on the world clock. When the sky changes, it emits a sticky
// SkyChangedEvent, so even things built later hear the current sky at once.
// It is seeded by the world, so the same seed always gives the same weather.
public sealed class Weather : IEntity
{
    // Chances per decision, in percent.
    private const int RainStartChance = 2;
    private const int RainStopChance = 10;

    private const ulong TicksPerDecision = (ulong)TickRate.EveryMinute;

    private World _world = null!;
    private SimRandom _random = null!;
    private ulong _ticksSinceDecision;

    public Sky Sky { get; private set; }

    public void Prepare(World world)
    {
        _world = world;
        _random = world.CreateRandom("weather");
        Sky = new Sky(world.Clock.IsDaytime, IsRaining: false);
        world.EmitSticky(new SkyChangedEvent(Sky));

        // Every tick, so dawn and dusk land on their exact tick.
        // Rain still changes only once per decision.
        world.Listen(this, TickRate.EveryTick, OnTick);
    }

    private void OnTick(TickEvent tick)
    {
        bool isRaining = Sky.IsRaining;
        _ticksSinceDecision += tick.ElapsedTicks;
        while (_ticksSinceDecision >= TicksPerDecision)
        {
            _ticksSinceDecision -= TicksPerDecision;
            isRaining = DecideRain(isRaining);
        }

        var sky = new Sky(_world.Clock.IsDaytime, isRaining);
        if (sky == Sky)
        {
            return;
        }

        Sky = sky;
        _world.EmitSticky(new SkyChangedEvent(sky));
    }

    private bool DecideRain(bool isRaining)
    {
        int roll = _random.Next(100);
        return isRaining ? roll >= RainStopChance : roll < RainStartChance;
    }
}

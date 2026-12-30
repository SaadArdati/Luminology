using Luminology.Core;
using Luminology.Core.Things;
using Luminology.Core.Ticking;
using Luminology.Game.Events;

namespace Luminology.Game.Climate;

// A system that owns the sky. It decides rain once per world hour, and follows daylight
// from 06:00 to 18:00. When the sky changes, it emits a sticky SkyChangedEvent, so even
// things built later hear the current sky at once. It is seeded by the world, so the same
// seed always gives the same weather.
public sealed class Weather : ISystem
{
    // Chances per decision, in percent.
    private const int RainStartChance = 2;
    private const int RainStopChance = 10;

    // A world day lasts 24 sim minutes, so one world hour lasts one sim minute.
    private const ulong TicksPerHour = World.TicksPerSecond * 60;
    private const ulong TicksPerDay = TicksPerHour * 24;

    private World _world = null!;
    private SimRandom _random = null!;
    private ulong _ticksSinceDecision;

    public Sky Sky { get; private set; }

    public void Prepare(World world)
    {
        _world = world;
        _random = world.CreateRandom("weather");
        Sky = new Sky(IsDaytime(world.Tick), IsRaining: false);
        world.EmitSticky(new SkyChangedEvent(Sky));

        // Every tick, so dawn and dusk land on their exact tick. Rain still changes only once
        // per world hour.
        world.Listen(this, TickRate.EveryTick, OnTick);
    }

    private void OnTick(TickEvent tick)
    {
        var isRaining = Sky.IsRaining;
        _ticksSinceDecision += tick.ElapsedTicks;
        while (_ticksSinceDecision >= TicksPerHour)
        {
            _ticksSinceDecision -= TicksPerHour;
            isRaining = DecideRain(isRaining);
        }

        var sky = new Sky(IsDaytime(_world.Tick), isRaining);
        if (sky == Sky)
        {
            return;
        }

        Sky = sky;
        _world.EmitSticky(new SkyChangedEvent(sky));
    }

    private bool DecideRain(bool isRaining)
    {
        var roll = _random.Next(100);
        if (isRaining)
        {
            var stops = roll < RainStopChance;
            return !stops;
        }

        return roll < RainStartChance;
    }

    // Daylight lasts from 06:00 to 18:00 of every world day.
    private static bool IsDaytime(ulong tick)
    {
        var ticksIntoDay = tick % TicksPerDay;
        return ticksIntoDay >= TicksPerHour * 6 && ticksIntoDay < TicksPerHour * 18;
    }
}
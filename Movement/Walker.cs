using System;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Ticking;
using Luminology.Events;

namespace Luminology.Movement;

/// A test walker. It walks from Start to Destination one tile at a time, along X first and
/// then along Y, and emits a StepEvent on every tile it enters, including the tile it spawns
/// on. It stops ticking when it arrives.
///
/// Speed is a Rate of tiles per second that charges up every tick, so any speed is exact.
/// 2 tiles per second means one step every 32 ticks.
public sealed class Walker : IEntity
{
    private static readonly Amount OneTile = Amount.Of(1);

    private World _world = null!;
    private Amount _progress;

    public required Tile Start { get; init; }

    public required Tile Destination { get; init; }

    /// Tiles per second.
    public Rate Speed { get; } = Rate.PerSecond(2);

    public Tile Position { get; private set; }

    public void Prepare(World world)
    {
        _world = world;
        Position = Start;
        _world.Emit(Position, new StepEvent(Position, this));
        _world.Listen(this, TickRate.EveryTick, OnTick);
    }

    private void OnTick(TickEvent tick)
    {
        _progress += Speed.Over(tick.ElapsedTicks);
        while (_progress >= OneTile && Position != Destination)
        {
            _progress -= OneTile;
            Position = NextTile();
            _world.Emit(Position, new StepEvent(Position, this));
        }

        if (Position == Destination)
        {
            _world.RemoveListener(this, TickRate.EveryTick);
        }
    }

    private Tile NextTile()
    {
        if (Position.X != Destination.X)
        {
            return Position with { X = Position.X + Math.Sign(Destination.X - Position.X) };
        }
        return Position with { Y = Position.Y + Math.Sign(Destination.Y - Position.Y) };
    }
}

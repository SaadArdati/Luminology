using System;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Core.Ticking;
using Luminology.Game.Events;
using Luminology.Game.Optics;

namespace Luminology.Game.Movement;

/// A test walker. It walks from its Tile to Destination one tile at a time, along X first, then
/// along Z, then along Y. It emits a StepEvent on every tile it enters, including the tile it
/// spawns on. It stops ticking when it arrives.
///
/// Speed is a Rate of tiles per second that charges up every tick, so any speed is exact.
/// 2 tiles per second means one step every 32 ticks.
public sealed class Walker() : Mob(Geometry.Box.Full, new Opaque())
{
    private static readonly Amount OneTile = Amount.Of(1);

    private World _world = null!;
    private Amount _progress;

    public required Tile Destination { get; init; }

    /// Tiles per second.
    public Rate Speed { get; } = Rate.PerSecond(2);

    public override void Prepare(World world)
    {
        _world = world;
        _world.Emit(Tile, new StepEvent(Tile, this));
        _world.Listen(this, TickRate.EveryTick, OnTick);
    }

    private void OnTick(TickEvent tick)
    {
        _progress += Speed.Over(tick.ElapsedTicks);
        while (_progress >= OneTile && Tile != Destination)
        {
            _progress -= OneTile;
            MoveTo(NextTile());
            _world.Emit(Tile, new StepEvent(Tile, this));
        }

        if (Tile == Destination)
        {
            _world.RemoveListener(this, TickRate.EveryTick);
        }
    }

    private Tile NextTile()
    {
        if (Tile.X != Destination.X)
        {
            return Tile with { X = Tile.X + Math.Sign(Destination.X - Tile.X) };
        }

        if (Tile.Z != Destination.Z)
        {
            return Tile with { Z = Tile.Z + Math.Sign(Destination.Z - Tile.Z) };
        }

        return Tile with { Y = Tile.Y + Math.Sign(Destination.Y - Tile.Y) };
    }
}
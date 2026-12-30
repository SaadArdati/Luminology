using System;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Things;
using Luminology.Core.Ticking;
using Luminology.Game.Events;
using Luminology.Game.Optics;

namespace Luminology.Game.Movement;

/// A mob that walks to a destination at Speed. It moves a little every tick and can stop
/// anywhere, between tiles too. It slides along walls and pushes through crowds, through
/// Mob.Walk. It emits a StepEvent each time its feet go into a new tile, and once on the tile
/// it spawns on.
///
/// - Without a flow field, it heads straight for the destination.
/// - With a flow field, it follows the field around obstacles, then heads straight for the
///   destination once it is on the goal tile. See WalkTo.
/// - When it gets there, it asks Next for a new destination and keeps walking. Without Next,
///   it stops and sleeps.
/// - When something holds it still for StuckTicks, it gives up on that destination.
public sealed class Walker() : Mob(BodySize, Body)
{
    /// 2 tiles per second, in units per tick.
    public const long DefaultSpeed = 2 * Point.PerTile / World.TicksPerSecond;

    // The longest straight line it aims along, about 32,000 tiles. It keeps the math in Aim
    // inside a long.
    private const long MaxAim = 1L << 31;

    private const int StuckTicks = 32;

    // A walker with a field heads straight for its destination once it is this many tiles
    // from it. So a unit in a big square goes to its own place, not to the middle first.
    private const int StraightTiles = 3;

    // A small soldier, 0.45 tiles wide and 0.8 tiles tall, so buildings tower over it.
    private static readonly Point BodySize = new(
        Point.PerTile * 9 / 20, Point.PerTile * 4 / 5, Point.PerTile * 9 / 20);

    // Every walker starts with this one material. An Opaque keeps no state, so they can share
    // it, and 100,000 walkers keep one copy.
    private static readonly Opaque Body = new();

    private World _world = null!;
    private Func<Point>? _next;
    private FlowField? _field;
    private Point _destination;

    // How far it moves each tick, toward the next tile of the field or the destination. Aim
    // sets it again each time the walker goes into a new tile.
    private Point _step;
    private Tile _aimedFrom;
    private int _stuck;

    /// Where it walks now. WalkTo and Next change it.
    public required Point Destination
    {
        get => _destination;
        init => _destination = value;
    }

    /// Units per tick. A walker faster than one tile per tick can skip a tile without a
    /// StepEvent.
    public long Speed { get; init; } = DefaultSpeed;

    /// Picks the next destination each time the walker gets to one. Without it, the walker
    /// stops for good.
    public Func<Point>? Next
    {
        get => _next;
        init => _next = value;
    }

    public override void Prepare(World world)
    {
        _world = world;
        _world.Emit(Tile, new StepEvent(Tile, this));
        Aim();
        _world.Listen(this, TickRate.EveryTick, OnTick);
    }

    /// Walks to destination and stops there. This is how a unit takes an order. It forgets
    /// Next. With a field, it walks around obstacles toward the goal of the field until it is
    /// near destination. So give it a field whose goal is at or near destination. Units that
    /// get one order can share one field. It throws when the walker is not in a World.
    public void WalkTo(Point destination, FlowField? field = null)
    {
        if (_world is null)
        {
            throw new InvalidOperationException("This walker is not in a World.");
        }

        _next = null;
        _field = field;
        _destination = destination;
        _stuck = 0;
        Aim();
        _world.Listen(this, TickRate.EveryTick, OnTick);
    }

    private void OnTick(TickEvent tick)
    {
        var before = Tile;
        if (IsNear(_destination))
        {
            Walk(Offset(Position, _destination));
            Arrive();
        }
        else
        {
            if (Tile != _aimedFrom)
            {
                Aim();
            }

            var elapsed = (long)tick.ElapsedTicks;
            var moved = Walk(new Point(_step.X * elapsed, _step.Y * elapsed, _step.Z * elapsed));
            _stuck = moved == default ? _stuck + 1 : 0;
            if (_stuck >= StuckTicks)
            {
                Arrive();
            }
        }

        if (Tile != before)
        {
            _world.Emit(Tile, new StepEvent(Tile, this));
        }
    }

    // Takes the next destination, or stops and sleeps.
    private void Arrive()
    {
        _stuck = 0;
        if (_next is null)
        {
            _field = null;
            _world.RemoveListener(this, TickRate.EveryTick);
            return;
        }

        _destination = _next();
        Aim();
    }

    // Points _step at the next tile of the field, or at the destination, Speed long.
    private void Aim()
    {
        _aimedFrom = Tile;
        var target = _destination;
        var away = Math.Max(
            Math.Abs(Tile.X - _destination.Tile.X), Math.Abs(Tile.Z - _destination.Tile.Z));
        if (away > StraightTiles && _field?.Next(Tile) is { } next)
        {
            target = Point.FloorCenterOf(next) with { Y = Position.Y };
        }

        var offset = Offset(Position, target);
        var length = Position.DistanceTo(target);
        if (length >= MaxAim)
        {
            throw new InvalidOperationException(
                $"A walker aims at most {MaxAim} units away. It got {length}.");
        }

        var speed = Math.Min(Speed, length);
        _step = length == 0
            ? default
            : new Point(
                offset.X * speed / length, offset.Y * speed / length, offset.Z * speed / length);
    }

    // True when the destination is at most one step away on every axis.
    private bool IsNear(Point destination)
    {
        var offset = Offset(Position, destination);
        return Math.Abs(offset.X) <= Speed
            && Math.Abs(offset.Y) <= Speed
            && Math.Abs(offset.Z) <= Speed;
    }

    private static Point Offset(Point from, Point to) =>
        new(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
}

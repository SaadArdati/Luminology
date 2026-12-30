using System;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Things;

namespace Luminology.Game.Movement;

/// Spawns Count walkers at random points in a square around Center, and keeps each one
/// walking to new random points in that square forever. It tests how the World and the view
/// hold up under a big crowd.
public sealed class Horde : ISystem
{
    private SimRandom _random = null!;
    private Point _low;
    private int _span;

    public required int Count { get; init; }

    public required Tile Center { get; init; }

    /// Half the width of the square, in tiles.
    public required int Radius { get; init; }

    public void Prepare(World world)
    {
        if (Radius is <= 0 or >= 16_384)
        {
            throw new InvalidOperationException(
                $"A horde has a radius from 1 to 16,383 tiles. It got {Radius}.");
        }

        _random = world.CreateRandom("horde");
        _low = Point.CornerOf(Center with { X = Center.X - Radius, Z = Center.Z - Radius });
        _span = (int)(2 * Radius * Point.PerTile);

        // One delegate for the whole horde. They all draw from the same stream, and they tick
        // in the same order on every run. So the walks are the same on every run too.
        Func<Point> next = RandomPoint;
        for (var i = 0; i < Count; i++)
        {
            var walker = new Walker
            {
                Position = RandomPoint(),
                Destination = RandomPoint(),
                Next = next,
            };
            world.Add(walker);
        }
    }

    // A random point on the floor of the square, anywhere inside its tile.
    private Point RandomPoint() =>
        new(_low.X + _random.Next(_span), _low.Y, _low.Z + _random.Next(_span));
}

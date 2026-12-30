using System;
using Luminology.Core.Map;

namespace Luminology.Core.Physics;

// Walks the tiles that a straight line passes through, in order, with whole numbers only.
// It is the grid walk from Amanatides and Woo, "A Fast Voxel Traversal Algorithm for Ray
// Tracing" (1987).
//
// The line is origin + direction × time. Along each axis, the line crosses a tile border
// every PerTile units. For each axis, the walk keeps the distance to the next border, and
// the line gets there at time distance / speed. Speed is the size of the part of the
// direction on that axis. The next tile is across the border that the line gets to first.
// Two times compare by cross-multiplying, so the walk never divides or rounds.
internal sealed class GridWalk
{
    private readonly long[] _toBorder = new long[3];
    private readonly long[] _speed = new long[3];

    // The time the line went into Tile, as a fraction. Time 0 is the origin.
    private long _entryDistance;
    private long _entrySpeed = 1;

    public GridWalk(Point origin, Direction direction)
    {
        Origin = origin;
        Direction = direction;
        Tile = origin.Tile;

        for (var axis = 0; axis < 3; axis++)
        {
            // Where the origin is inside its tile, from 0 to PerTile - 1.
            var inTile = origin[axis] & (Point.PerTile - 1);
            _speed[axis] = Math.Abs((long)direction[axis]);
            _toBorder[axis] = direction[axis] > 0 ? Point.PerTile - inTile : inTile;
        }
    }

    public Point Origin { get; }

    public Direction Direction { get; }

    // The tile that the line is in now.
    public Tile Tile { get; private set; }

    // The point where the line leaves Tile.
    public Point Exit
    {
        get
        {
            var axis = FirstBorder();
            return PointAt(_toBorder[axis], _speed[axis]);
        }
    }

    // Compares the time a / b with the time c / d. Both bottoms are above zero, so
    // a / b < c / d is the same as a × d < c × b.
    public static int CompareTimes(Int128 a, Int128 b, Int128 c, Int128 d) =>
        (a * d).CompareTo(c * b);

    // The point on the line at time numerator / denominator. Each part rounds toward
    // zero.
    public Point PointAt(Int128 numerator, Int128 denominator) => new(
        Origin.X + (long)(Direction.X * numerator / denominator),
        Origin.Y + (long)(Direction.Y * numerator / denominator),
        Origin.Z + (long)(Direction.Z * numerator / denominator));

    // Goes into the next tile.
    public void Next()
    {
        var axis = FirstBorder();
        _entryDistance = _toBorder[axis];
        _entrySpeed = _speed[axis];
        _toBorder[axis] += Point.PerTile;

        var step = Math.Sign(Direction[axis]);
        Tile = axis switch
        {
            0 => Tile with { X = Tile.X + step },
            1 => Tile with { Y = Tile.Y + step },
            _ => Tile with { Z = Tile.Z + step },
        };
    }

    // True if the line is in Tile at time numerator / denominator. That time must be
    // between the time the line went in and the time it gets to the next border.
    public bool IsInTileAt(Int128 numerator, Int128 denominator)
    {
        var exit = FirstBorder();
        var afterEntry =
            CompareTimes(_entryDistance, _entrySpeed, numerator, denominator) <= 0;
        var beforeExit =
            CompareTimes(numerator, denominator, _toBorder[exit], _speed[exit]) <= 0;
        return afterEntry && beforeExit;
    }

    // The axis whose next border the line gets to first. A tie goes to X, then Y, then Z.
    // An axis with no speed never gets to a border, and a line always has some speed.
    private int FirstBorder()
    {
        int? first = null;
        for (var axis = 0; axis < 3; axis++)
        {
            if (_speed[axis] == 0)
            {
                continue;
            }

            if (first is null)
            {
                first = axis;
                continue;
            }

            var best = first.Value;
            if (CompareTimes(_toBorder[axis], _speed[axis], _toBorder[best], _speed[best]) < 0)
            {
                first = axis;
            }
        }

        return first!.Value;
    }
}

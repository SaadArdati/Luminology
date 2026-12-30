using System;
using System.Collections.Generic;
using Luminology.Core.Map;
using Luminology.Core.Things;

namespace Luminology.Core.Physics;

/// The path of a beam through the solids on the map.
///
/// Points starts at the origin, gets one more point at each turn, and ends where the beam
/// stopped or faded. StoppedBy is the world object or mob that stopped it. It is null when the
/// beam faded after Range tiles, or ran out of turns.
///
/// HOW A BEAM TRAVELS
///
/// - It starts at a Point, and goes in a Direction.
/// - It walks from tile to tile, in the order that a straight line passes through them.
/// - On each tile, it finds where it meets each world object and each mob, in order along
///   the line. A mob can stand on several tiles, and the beam meets it on the right one.
/// - It asks the Material of each solid it hits to pass, turn or stop the beam.
/// - After a turn, a new straight line starts at the exact point of the hit, anywhere inside
///   the tile.
///
/// It uses whole numbers only, so every machine traces the same beam.
public readonly record struct Beam(IReadOnlyList<Point> Points, Solid? StoppedBy)
{
    /// Two mirrors that face each other can turn a beam forever. The beam stops after this
    /// many turns.
    private const int MaxTurns = 20;

    /// How many tiles one straight part of a beam crosses before it fades.
    private const int Range = 256;

    // How many tiles a mob can reach past the tile of its middle, on each axis.
    private const int MobReach = (int)(Mob.MaxSize / 2 >> Point.UnitBits);

    /// Traces a beam from origin in direction. Materials must not move solids while the beam is
    /// on its way.
    public static Beam Trace(World world, Point origin, Direction direction)
    {
        if (direction.IsZero)
        {
            throw new ArgumentException("A beam cannot go toward (0, 0, 0).", nameof(direction));
        }

        List<Point> points = [origin];
        List<Hit> hits = [];
        Face? skip = null;

        for (var turn = 0; turn <= MaxTurns; turn++)
        {
            var scaled = direction.Scaled(Direction.Bits);
            var ending = Follow(world, origin, scaled, skip, hits);
            points.Add(ending.Point);

            if (ending.Turn is not { } next)
            {
                return new Beam(points, ending.Face?.Solid);
            }

            origin = ending.Point;
            direction = next;
            skip = ending.Face;
        }

        return new Beam(points, StoppedBy: null);
    }

    // Follows one straight part, tile by tile from the tile it starts in, and asks the
    // material of each solid it hits, in order. It ends at the first stop or turn, or after
    // Range tiles.
    //
    // It skips the face that the last turn happened on. A line that starts on a flat face can
    // never meet that face again, so the skip is exact. Rounding can put the start a hair on
    // the wrong side of the face, and the skip keeps the beam from hitting it twice.
    private static Ending Follow(
        World world,
        Point origin,
        Direction direction,
        Face? skip,
        List<Hit> hits)
    {
        var walk = new GridWalk(origin, direction);
        for (var step = 0; step <= Range; step++)
        {
            if (step > 0)
            {
                walk.Next();
            }

            FindHits(world, walk, hits);
            foreach (var hit in hits)
            {
                if (hit.Face == skip)
                {
                    continue;
                }

                var point = walk.PointAt(hit.Numerator, hit.Denominator);
                var material = hit.Face.Solid.Material;
                var outgoing = material.OnHit(direction, hit.Normal, hit.Leaving);
                if (outgoing is null)
                {
                    return new Ending(point, hit.Face, Turn: null);
                }

                if (outgoing.Value == direction)
                {
                    continue;
                }

                if (outgoing.Value.IsZero)
                {
                    throw new InvalidOperationException(
                        $"{material.GetType().Name} turned a beam toward (0, 0, 0).");
                }

                return new Ending(point, hit.Face, outgoing);
            }
        }

        return new Ending(walk.Exit, Face: null, Turn: null);
    }

    // Fills hits with every hit on the tile of the walk, from time 0 on, in order.
    private static void FindHits(World world, GridWalk walk, List<Hit> hits)
    {
        hits.Clear();
        var tile = walk.Tile;
        var corner = Point.CornerOf(tile);
        for (var solid = world.WorldObjects.NewestAt(tile); solid is not null; solid = solid.Older)
        {
            switch (((WorldObject)solid).Geometry)
            {
                case Geometry.Box box:
                    var low = new Point(
                        corner.X + box.Min.X, corner.Y + box.Min.Y, corner.Z + box.Min.Z);
                    var high = new Point(
                        corner.X + box.Max.X, corner.Y + box.Max.Y, corner.Z + box.Max.Z);
                    AddBoxHits(solid, low, high, walk, hits);
                    break;
                case Geometry.Pane panel:
                    AddPanelHit(solid, panel, walk, hits);
                    break;
            }
        }

        // A mob is under the tile of its middle, and reaches up to MobReach tiles from it on
        // each axis. So the mobs that can touch this tile are under a tile up to MobReach away.
        for (var dy = -MobReach; dy <= MobReach; dy++)
        {
            for (var dz = -MobReach; dz <= MobReach; dz++)
            {
                for (var dx = -MobReach; dx <= MobReach; dx++)
                {
                    var under = new Tile(tile.X + dx, tile.Y + dy, tile.Z + dz);
                    for (var solid = world.Mobs.NewestAt(under); solid is not null;
                         solid = solid.Older)
                    {
                        var mob = (Mob)solid;
                        AddBoxHits(mob, mob.Min, mob.Max, walk, hits);
                    }
                }
            }
        }

        hits.Sort(CompareHits);
    }

    // Earlier hits first. At the same point, the beam leaves one solid before it goes into the
    // next. List.Sort is not stable, so Order settles the rest the same way on every run.
    private static int CompareHits(Hit a, Hit b)
    {
        var byTime =
            GridWalk.CompareTimes(a.Numerator, a.Denominator, b.Numerator, b.Denominator);
        if (byTime != 0)
        {
            return byTime;
        }

        if (a.Leaving != b.Leaving)
        {
            return a.Leaving ? -1 : 1;
        }

        return a.Order.CompareTo(b.Order);
    }

    // Where the line goes into and out of a box from low to high, by the slab method. Along
    // each axis, the line is between the two sides of the box for one span of time. It is
    // inside the box where all three spans overlap. It goes in at the latest start, and out at
    // the earliest end.
    private static void AddBoxHits(
        Solid solid, Point low, Point high, GridWalk walk, List<Hit> hits)
    {
        int? entryAxis = null;
        int? exitAxis = null;
        Int128 entryNumerator = 0;
        Int128 entryDenominator = 1;
        Int128 exitNumerator = 0;
        Int128 exitDenominator = 1;
        for (var axis = 0; axis < 3; axis++)
        {
            var lowSide = low[axis];
            var highSide = high[axis];
            var position = walk.Origin[axis];
            var part = walk.Direction[axis];

            // A line that does not move along this axis must already be between the sides.
            // The high side does not count, like the high border of a tile.
            if (part == 0)
            {
                if (position < lowSide || position >= highSide)
                {
                    return;
                }

                continue;
            }

            var speed = Math.Abs((long)part);
            var near = part > 0 ? lowSide : highSide;
            var far = part > 0 ? highSide : lowSide;
            var nearNumerator = (near - position) * Math.Sign(part);
            var farNumerator = (far - position) * Math.Sign(part);

            var later = GridWalk.CompareTimes(
                nearNumerator, speed, entryNumerator, entryDenominator) > 0;
            if (entryAxis is null || later)
            {
                entryAxis = axis;
                entryNumerator = nearNumerator;
                entryDenominator = speed;
            }

            var earlier = GridWalk.CompareTimes(
                farNumerator, speed, exitNumerator, exitDenominator) < 0;
            if (exitAxis is null || earlier)
            {
                exitAxis = axis;
                exitNumerator = farNumerator;
                exitDenominator = speed;
            }
        }

        // The line misses the box, or only touches an edge or a corner.
        var entryBeforeExit = GridWalk.CompareTimes(
            entryNumerator, entryDenominator, exitNumerator, exitDenominator) < 0;
        if (!entryBeforeExit)
        {
            return;
        }

        var into = entryAxis!.Value;
        var intoHighSide = walk.Direction[into] < 0;
        AddBoxFace(
            solid,
            into,
            intoHighSide,
            entryNumerator,
            entryDenominator,
            leaving: false,
            walk,
            hits);

        var outOf = exitAxis!.Value;
        var outOfHighSide = walk.Direction[outOf] > 0;
        AddBoxFace(
            solid,
            outOf,
            outOfHighSide,
            exitNumerator,
            exitDenominator,
            leaving: true,
            walk,
            hits);
    }

    // Adds a hit on one face of a box, if the line is in the tile of the walk at that time.
    // A mob can stand on several tiles, and this keeps each of its hits to one tile. A hit
    // exactly on a border counts on both sides. Then a material sees it twice, which changes
    // nothing, because a pass is the only answer that lets the beam get to the second one.
    private static void AddBoxFace(
        Solid solid,
        int axis,
        bool highSide,
        Int128 numerator,
        Int128 denominator,
        bool leaving,
        GridWalk walk,
        List<Hit> hits)
    {
        if (!walk.IsInTileAt(numerator, denominator))
        {
            return;
        }

        // The normal points out of the box, through this face.
        var outward = highSide ? 1 : -1;
        var normal = axis switch
        {
            0 => new Direction(outward, 0, 0),
            1 => new Direction(0, outward, 0),
            _ => new Direction(0, 0, outward),
        };

        var face = new Face(solid, axis * 2 + (highSide ? 1 : 0));
        hits.Add(new Hit(face, numerator, denominator, normal, leaving, hits.Count));
    }

    // Where the line crosses a panel, if that point is on the panel and inside the tile.
    //
    // The line gets to the plane of the panel at time
    //   ((corner - origin) · normal) / (direction · normal) = gap / approach.
    // The hit is on the panel when its offset from the corner, along each edge, is from 0 to
    // the length of that edge.
    //
    // Panel.Normal has parts below 2^30, so the gap stays below 2^56 and the approach below
    // 2^62, and two panel times compare inside an Int128. The edges stay exact. Offset is
    // (hit - corner) × approach, so it needs no division, and each of its parts is below 2^87.
    private static void AddPanelHit(Solid solid, Geometry.Pane pane, GridWalk walk, List<Hit> hits)
    {
        var normal = pane.Normal;
        var direction = walk.Direction;
        var approach = direction.Dot(normal);

        // The line is parallel to the panel, so it never crosses it.
        if (approach == 0)
        {
            return;
        }

        var tileCorner = Point.CornerOf(walk.Tile);
        var origin = walk.Origin;
        var toCornerX = tileCorner.X + pane.Corner.X - origin.X;
        var toCornerY = tileCorner.Y + pane.Corner.Y - origin.Y;
        var toCornerZ = tileCorner.Z + pane.Corner.Z - origin.Z;
        var gap = (Int128)toCornerX * normal.X
            + (Int128)toCornerY * normal.Y
            + (Int128)toCornerZ * normal.Z;

        // Keep the bottom of the fraction above zero, and the normal of the hit against the
        // beam.
        var facing = normal;
        if (approach < 0)
        {
            gap = -gap;
            approach = -approach;
        }
        else
        {
            facing = normal.Reversed();
        }

        // Compare times first. A line almost parallel to the panel crosses its plane very far
        // away, and that point does not fit in a Point. IsInTileAt also drops a crossing
        // behind the origin, because the tile starts at time 0 or later.
        if (!walk.IsInTileAt(gap, approach))
        {
            return;
        }

        // The hit minus the corner, times approach. It is
        //   (origin - corner) × approach + direction × gap.
        var offsetX = -toCornerX * approach + direction.X * gap;
        var offsetY = -toCornerY * approach + direction.Y * gap;
        var offsetZ = -toCornerZ * approach + direction.Z * gap;
        if (!IsAlongEdge(offsetX, offsetY, offsetZ, pane.EdgeA, approach)
            || !IsAlongEdge(offsetX, offsetY, offsetZ, pane.EdgeB, approach))
        {
            return;
        }

        var face = new Face(solid, 0);
        hits.Add(new Hit(face, gap, approach, facing, Leaving: false, hits.Count));
    }

    // True if the offset, divided by scale, goes from 0 to the full length of the edge along
    // it. That is 0 <= offset · edge <= (edge · edge) × scale.
    private static bool IsAlongEdge(Int128 x, Int128 y, Int128 z, Point edge, Int128 scale)
    {
        var along = x * edge.X + y * edge.Y + z * edge.Z;
        var full = ((Int128)edge.X * edge.X + (Int128)edge.Y * edge.Y + (Int128)edge.Z * edge.Z)
            * scale;
        return along >= 0 && along <= full;
    }

    // One face of one solid. A box has faces 0 to 5, two for each axis, low side first. A panel
    // has only face 0.
    private readonly record struct Face(Solid Solid, int Index);

    // Where the line meets a face. Time is Numerator / Denominator along the line, and Order
    // keeps the order of hits that come at the same time the same on every run.
    private readonly record struct Hit(
        Face Face,
        Int128 Numerator,
        Int128 Denominator,
        Direction Normal,
        bool Leaving,
        int Order);

    // How one straight part ends. Face is where it stopped or turned, and Turn is the new
    // direction after a turn. Face is null when the beam faded.
    private readonly record struct Ending(Point Point, Face? Face, Direction? Turn);
}

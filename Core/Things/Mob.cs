using System;
using Luminology.Core.Map;
using Luminology.Core.Physics;

namespace Luminology.Core.Things;

/// Something that moves freely, like the player, an NPC or an enemy. It is a box that can
/// stand anywhere, not only in the middle of a tile. A mob that stands where four tiles meet
/// is on all four, like a Minecraft mob.
///
/// - Position is the middle of the bottom of the box, where the feet are.
/// - Size is the width, height and depth of the box.
/// - Tile is the tile that the feet are in.
///
/// Walk moves it with collision. It slides along world objects that block it, and pushes away
/// from other mobs. MoveTo puts it somewhere at once, through anything. See Solid for the rest.
public abstract class Mob(Point size, Material material) : Solid(material)
{
    /// The biggest Size on each axis, 2 tiles. The middle of such a box is at most 1 tile from
    /// any tile it touches. So Beam.Trace looks for mobs only 1 tile around each tile.
    public const long MaxSize = 2 * Point.PerTile;

    // A push moves a mob at most this far in one Walk, 1/32 of a tile on each axis.
    private const long MaxPush = Point.PerTile / 32;

    // Each mob looks for a crowd once every this many ticks, on a tick picked by its Serial.
    // It spreads the push over the ticks until the next look. A look reads mobs all over
    // memory, so 100,000 looks in one tick take about 40 milliseconds. A sixteenth of them
    // take about 2.5 milliseconds.
    private const int CrowdEvery = 16;

    private Point _position;
    private Point _previous;
    private ulong _movedAt = ulong.MaxValue;
    private Point _push;

    public required Point Position
    {
        get => _position;
        init => _position = value;
    }

    public Point Size { get; } = CheckSize(size);

    public Tile Tile => _position.Tile;

    /// Where the mob was when the latest tick started, if it moved in that tick. Otherwise the
    /// same as Position. A view draws the mob between the two, so it moves smoothly between
    /// ticks.
    public Point PreviousPosition =>
        World is { Tick: > 0 } world && _movedAt == world.Tick - 1 ? _previous : _position;

    /// The middle of the box. The World keeps the mob under the tile of its middle.
    public Point Center => _position with { Y = _position.Y + Size.Y / 2 };

    /// The low corner of the box, where X, Y and Z are smallest.
    public Point Min => new(_position.X - Size.X / 2, _position.Y, _position.Z - Size.Z / 2);

    /// The high corner of the box. The box ends just before it, like a tile before the next.
    public Point Max
    {
        get
        {
            var min = Min;
            return new Point(min.X + Size.X, min.Y + Size.Y, min.Z + Size.Z);
        }
    }

    /// The way the mob last meant to walk, on X and Z. Pushes from a crowd do not count, so it
    /// stays steady. A view turns the model of the mob this way. It starts facing -Z.
    public Direction Heading { get; private set; } = new(0, 0, -1);

    // The order the mob joined the World in. It settles a push between two mobs on one point.
    internal long Serial { get; set; }

    /// Puts the mob at position at once, through anything, in O(1). It makes no new objects.
    /// It throws when the mob is not in the World.
    public void MoveTo(Point position)
    {
        if (Index is null || World is null)
        {
            throw new InvalidOperationException($"This {GetType().Name} is not in the World.");
        }

        if (_movedAt != World.Tick)
        {
            _previous = _position;
            _movedAt = World.Tick;
        }

        _position = position;
        Index.Move(this, Center.Tile);
    }

    /// Walks the mob by delta, like a Minecraft mob. It adds a push away from the mobs it
    /// overlaps, then moves along X and along Z one at a time. A move that would go into a
    /// tile with an obstacle stays out, so the mob slides along walls. It returns how far the
    /// mob really went. It throws when the mob is not in the World.
    public Point Walk(Point delta)
    {
        if (World is null)
        {
            throw new InvalidOperationException($"This {GetType().Name} is not in the World.");
        }

        if (((ulong)Serial + World.Tick) % CrowdEvery == 0)
        {
            _push = Crowding();
        }

        if (delta.X != 0 || delta.Z != 0)
        {
            Heading = Direction.Fit(delta.X, 0, delta.Z);
        }

        var from = FootprintAt(_position);
        var to = _position;
        var alongX = to with { X = to.X + delta.X + _push.X };
        if (alongX.X != to.X && IsFree(alongX, from))
        {
            to = alongX;
        }

        var alongZ = to with { Z = to.Z + delta.Z + _push.Z };
        if (alongZ.Z != to.Z && IsFree(alongZ, from))
        {
            to = alongZ;
        }

        // TODO: Mobs walk on the floor of their layer. Climbing and falling need a check here.
        to = to with { Y = to.Y + delta.Y };
        var moved = new Point(to.X - _position.X, to.Y - _position.Y, to.Z - _position.Z);
        if (to != _position)
        {
            MoveTo(to);
        }

        return moved;
    }

    // True if the box at feet goes into no new tile with an obstacle. Tiles in now, where the
    // box is already, do not count. So a mob caught inside a new building can walk out.
    private bool IsFree(Point feet, Footprint now)
    {
        var next = FootprintAt(feet);
        for (var x = next.MinX; x <= next.MaxX; x++)
        {
            for (var z = next.MinZ; z <= next.MaxZ; z++)
            {
                var isNew = !now.Holds(x, z);
                if (isNew && World!.IsBlocked(new Tile(x, feet.Tile.Y, z)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private Footprint FootprintAt(Point feet)
    {
        var minX = feet.X - Size.X / 2;
        var minZ = feet.Z - Size.Z / 2;
        return new Footprint(
            (int)(minX >> Point.UnitBits),
            (int)((minX + Size.X - 1) >> Point.UnitBits),
            (int)(minZ >> Point.UnitBits),
            (int)((minZ + Size.Z - 1) >> Point.UnitBits));
    }

    // The push for each tick until the next look. In all, it moves this mob away from every
    // mob it overlaps, by half the smaller overlap on X or Z. It moves at most MaxPush in one
    // tick. The other mob takes the other half on its own turn.
    //
    // It looks under 4 tiles: the tile of its middle, and the 3 next to it on the side of the
    // nearest borders. That finds every mob whose middle is less than half a tile away. While
    // both mobs are at most half a tile wide, those are all the mobs it can touch.
    // TODO: A mob wider than half a tile can miss a push from a mob 2 tiles over.
    private Point Crowding()
    {
        var center = Center;
        var tile = center.Tile;
        var half = Point.PerTile / 2;
        var sideX = (center.X & (Point.PerTile - 1)) < half ? -1 : 1;
        var sideZ = (center.Z & (Point.PerTile - 1)) < half ? -1 : 1;
        var min = Min;
        var max = Max;
        long pushX = 0;
        long pushZ = 0;
        for (var i = 0; i < 4; i++)
        {
            var under = new Tile(
                tile.X + (i & 1) * sideX, tile.Y, tile.Z + (i >> 1) * sideZ);
            for (var solid = Index!.NewestAt(under); solid is not null; solid = solid.Older)
            {
                if (solid != this)
                {
                    PushFrom((Mob)solid, min, max, ref pushX, ref pushZ);
                }
            }
        }

        return new Point(
            Math.Clamp(pushX / CrowdEvery, -MaxPush, MaxPush),
            0,
            Math.Clamp(pushZ / CrowdEvery, -MaxPush, MaxPush));
    }

    private void PushFrom(Mob other, Point min, Point max, ref long pushX, ref long pushZ)
    {
        var otherMin = other.Min;
        var otherMax = other.Max;
        var overlapX = Math.Min(max.X, otherMax.X) - Math.Max(min.X, otherMin.X);
        var overlapY = Math.Min(max.Y, otherMax.Y) - Math.Max(min.Y, otherMin.Y);
        var overlapZ = Math.Min(max.Z, otherMax.Z) - Math.Max(min.Z, otherMin.Z);
        if (overlapX <= 0 || overlapY <= 0 || overlapZ <= 0)
        {
            return;
        }

        if (overlapX < overlapZ)
        {
            pushX += Away(_position.X, other._position.X, other) * (overlapX / 2);
        }
        else
        {
            pushZ += Away(_position.Z, other._position.Z, other) * (overlapZ / 2);
        }
    }

    // 1 or -1, away from the other mob. Two mobs on one point split by Serial, so they split
    // the same way on every run.
    private int Away(long mine, long theirs, Mob other)
    {
        if (mine != theirs)
        {
            return Math.Sign(mine - theirs);
        }

        return Serial > other.Serial ? 1 : -1;
    }

    private static Point CheckSize(Point size)
    {
        if (!Fits(size.X) || !Fits(size.Y) || !Fits(size.Z))
        {
            throw new ArgumentOutOfRangeException(
                nameof(size), size, $"A mob is above 0 and at most {MaxSize} units on each axis.");
        }

        return size;
    }

    private static bool Fits(long part) => part is > 0 and <= MaxSize;

    // The tiles that a box covers on X and Z, from Min to Max on each axis.
    private readonly record struct Footprint(int MinX, int MaxX, int MinZ, int MaxZ)
    {
        public bool Holds(int x, int z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
    }
}

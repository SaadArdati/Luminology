using System;

namespace Luminology.Core.Map;

/// An exact position in the 3D world, finer than a tile. Y is up, like Tile.
///
/// WHY NOT FLOATS
///
/// A float keeps fewer digits after the point the bigger it gets, and different machines can
/// round it differently. A beam that grazes the edge of a mirror can then hit on one machine
/// and miss on another.
///
/// A Point is three whole numbers in a fixed small unit, 1/65,536 of a tile. Nothing finer
/// exists, so every machine gets the same answer everywhere in the world. Amount does the same
/// thing for quantities.
///
/// 65,536 is 2^16, so finding a point's tile is a shift, like Tile.Chunk.
public readonly record struct Point(long X, long Y, long Z)
{
    public const int UnitBits = 16;

    /// Units in one tile.
    public const long PerTile = 1L << UnitBits;

    /// The tile that holds this point. The shift rounds down, so a point a hair below 0 is in
    /// tile -1.
    public Tile Tile => new((int)(X >> UnitBits), (int)(Y >> UnitBits), (int)(Z >> UnitBits));

    // The part along one axis, 0 for X, 1 for Y and 2 for Z.
    internal long this[int axis] => axis switch
    {
        0 => X,
        1 => Y,
        _ => Z,
    };

    /// The low corner of a tile, where its X, Y and Z are smallest.
    public static Point CornerOf(Tile tile) =>
        new(tile.X * PerTile, tile.Y * PerTile, tile.Z * PerTile);

    /// The middle of the floor of a tile, where a mob stands when it is in the middle.
    public static Point FloorCenterOf(Tile tile) =>
        new(tile.X * PerTile + PerTile / 2, tile.Y * PerTile, tile.Z * PerTile + PerTile / 2);

    /// The straight distance to another point, in units, rounded down. It is exact, so it is
    /// the same on every machine.
    public long DistanceTo(Point other)
    {
        var x = (Int128)(other.X - X);
        var y = (Int128)(other.Y - Y);
        var z = (Int128)(other.Z - Z);
        return (long)Direction.SquareRoot(x * x + y * y + z * z);
    }
}

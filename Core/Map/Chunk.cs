using System.Collections.Generic;

namespace Luminology.Core.Map;

/// A 16 × 16 block of tiles. Things that watch an area listen on chunks instead of tiles.
public readonly record struct Chunk(int X, int Y)
{
    /// Chunks are 2^4 = 16 tiles wide. A power of two, so Tile.Chunk can round down with a
    /// shift.
    public const int SizeBits = 4;

    public const int Size = 1 << SizeBits;

    /// Every chunk that touches the square of this radius around the center, row by row.
    /// A circle fits inside that square, so a round range is always covered.
    public static IEnumerable<Chunk> Around(Tile center, int radius)
    {
        var first = new Tile(center.X - radius, center.Y - radius).Chunk;
        var last = new Tile(center.X + radius, center.Y + radius).Chunk;
        for (var y = first.Y; y <= last.Y; y++)
        {
            for (var x = first.X; x <= last.X; x++)
            {
                yield return new Chunk(x, y);
            }
        }
    }
}

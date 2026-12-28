using System.Globalization;

namespace Luminology.Core.Map;

/// One square of the map, by whole-number coordinates.
public readonly record struct Tile(int X, int Y)
{
    /// The chunk this tile belongs to. The shift rounds down, so tile -1 is in chunk -1.
    public Chunk Chunk => new(X >> Chunk.SizeBits, Y >> Chunk.SizeBits);

    /// Like "(3, -4)", the same in every language.
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"({X}, {Y})");
}

using System.Globalization;

namespace Luminology.Core.Map;

/// One cube of the 3D map, by whole-number coordinates. Y is up, like in Godot, so X and Z
/// are the ground.
public readonly record struct Tile(int X, int Y, int Z)
{
    /// The chunk this tile belongs to. The shift rounds down, so tile -1 is in chunk -1.
    public Chunk Chunk => new(X >> Chunk.SizeBits, Y >> Chunk.SizeBits, Z >> Chunk.SizeBits);

    /// Like "(3, 0, -4)", the same in every language.
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"({X}, {Y}, {Z})");
}

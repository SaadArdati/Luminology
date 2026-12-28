namespace Luminology.Core.Map;

internal enum PlaceKind
{
    Tile,
    Chunk,
    Global,
}

/// A tile, a chunk, or the global spot, as one dictionary key. Only World and Channel use it.
internal readonly record struct Place(int X, int Y, PlaceKind Kind)
{
    /// Where events with no place go, like the sky changing.
    public static readonly Place Global = new(0, 0, PlaceKind.Global);

    public static Place Of(Tile tile) => new(tile.X, tile.Y, PlaceKind.Tile);

    public static Place Of(Chunk chunk) => new(chunk.X, chunk.Y, PlaceKind.Chunk);
}

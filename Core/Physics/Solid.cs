using System;
using System.Collections.Generic;
using Luminology.Core.Map;

namespace Luminology.Core.Physics;

/// What a WorldObject and a Mob share. Beams hit it, and it lives in the World from World.Add
/// to World.Remove. Game code makes a WorldObject or a Mob, not a Solid.
///
/// Material is what it does to a beam that hits it. Game code makes the materials. Change it
/// at any time, for example to make a shield reflect.
public abstract class Solid(Material material)
{
    public Material Material { get; set; } = material;

    // The index that this solid is in. It is null before World.Add and after World.Remove.
    internal SolidIndex? Index { get; set; }

    // The tile that the index keeps this solid under.
    internal Tile FiledAt { get; set; }

    // The World that this solid is in. It is null before World.Add and after World.Remove.
    internal World? World { get; set; }

    // The solids under one tile make a chain, newest first. Each solid knows its neighbors on
    // both sides, so it leaves the chain without a search, however crowded the tile is.
    internal Solid? Newer { get; set; }

    internal Solid? Older { get; set; }

    /// Runs once, when World.Add adds it. This is where it sets itself up. It keeps the World
    /// if it needs it later, listens for the events it cares about, and starts ticking if it
    /// has work to do. Those listens are the whole declaration. It never says "I tick".
    public virtual void Prepare(World world)
    {
    }

    /// Runs once, when World.Remove takes it out. Right after Destroy, every listen it made
    /// goes away, ticks included, and it leaves the map. So Destroy only undoes what the World
    /// cannot see.
    public virtual void Destroy(World world)
    {
    }
}

// Solids by tile. World keeps one for world objects, under their Tile, and one for mobs,
// under the tile of their middle. Beam.Trace reads both.
internal sealed class SolidIndex
{
    private const int LayerTiles = 1 << (2 * Chunk.SizeBits);

    // The newest solid under each tile, in one flat array for each layer. The older solids
    // follow it through Solid.Older. Neighbor tiles sit close together in one array. So a
    // look at 4 neighbors reads a few cache lines, not 4 random spots in a dictionary. A
    // layer is one tile tall, because mobs walk on few heights and a chunk is mostly air.
    // TODO: A layer keeps its array after its last solid leaves. Drop empty arrays if wide
    // wandering ever makes them pile up.
    private readonly Dictionary<Layer, Solid?[]> _layers = [];

    public Solid? NewestAt(Tile tile) =>
        _layers.TryGetValue(Layer.Of(tile), out var heads) ? heads[Slot(tile)] : null;

    // Puts the solid under the tile. It throws if the solid is in a World already, because a
    // second link would break the chain of its tile.
    public void Add(Solid solid, Tile tile)
    {
        if (solid.Index is not null)
        {
            throw new InvalidOperationException(
                $"This {solid.GetType().Name} is in a World already.");
        }

        solid.Index = this;
        solid.FiledAt = tile;
        Link(solid);
    }

    // Takes the solid out. A solid that is not in this index stays as it is.
    public void Remove(Solid solid)
    {
        if (solid.Index != this)
        {
            return;
        }

        Unlink(solid);
        solid.Index = null;
    }

    // Puts the solid under another tile, where it becomes the newest. Nothing happens when
    // the tile stays the same, which is most moves.
    public void Move(Solid solid, Tile tile)
    {
        if (tile == solid.FiledAt)
        {
            return;
        }

        Unlink(solid);
        solid.FiledAt = tile;
        Link(solid);
    }

    // Makes the solid the newest under its tile.
    private void Link(Solid solid)
    {
        var heads = HeadsOf(Layer.Of(solid.FiledAt));
        var slot = Slot(solid.FiledAt);
        if (heads[slot] is { } older)
        {
            solid.Older = older;
            older.Newer = solid;
        }

        heads[slot] = solid;
    }

    // Takes the solid out of the chain of its tile. Its neighbors join up around it.
    private void Unlink(Solid solid)
    {
        if (solid.Newer is not null)
        {
            solid.Newer.Older = solid.Older;
        }
        else
        {
            _layers[Layer.Of(solid.FiledAt)][Slot(solid.FiledAt)] = solid.Older;
        }

        solid.Older?.Newer = solid.Newer;

        solid.Newer = null;
        solid.Older = null;
    }

    // The array of a layer, made the first time a solid goes there.
    private Solid?[] HeadsOf(Layer layer)
    {
        if (!_layers.TryGetValue(layer, out var heads))
        {
            heads = new Solid?[LayerTiles];
            _layers[layer] = heads;
        }

        return heads;
    }

    // Where a tile is in the array of its layer. The masks keep the low bits, which also
    // works for negative tiles.
    private static int Slot(Tile tile)
    {
        const int mask = (1 << Chunk.SizeBits) - 1;
        return ((tile.Z & mask) << Chunk.SizeBits) | (tile.X & mask);
    }

    // The tiles of one chunk at one height. X and Z count chunks, and Y counts tiles.
    private readonly record struct Layer(int X, int Y, int Z)
    {
        public static Layer Of(Tile tile) =>
            new(tile.X >> Chunk.SizeBits, tile.Y, tile.Z >> Chunk.SizeBits);
    }
}

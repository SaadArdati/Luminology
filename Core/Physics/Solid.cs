using System;
using System.Collections.Generic;
using Luminology.Core.Map;

namespace Luminology.Core.Physics;

/// What a WorldObject and a Mob share. It stands on a tile, beams hit it, and it lives in the
/// World from World.Add to World.Remove. Game code makes a WorldObject or a Mob, not a Solid.
///
/// - Tile is where it stands.
/// - Geometry is where it is solid inside its tile. A beam at head height misses a short
///   building, and hits a tower.
/// - Material is what it does to a beam that hits it. Game code makes the materials.
///
/// Change Geometry or Material at any time, for example to swing a flag. A tile can hold many
/// solids, like a crowd of enemies.
public abstract class Solid(Geometry geometry, Material material)
{
    private Tile _tile;

    public required Tile Tile
    {
        get => _tile;
        init => _tile = value;
    }

    public Geometry Geometry { get; set; } = geometry;

    public Material Material { get; set; } = material;

    // The map that this solid is on. It is null before World.Add and after World.Remove.
    internal SolidIndex? Index { get; set; }

    // The solids on one tile make a chain, newest first. Each solid knows its neighbors on
    // both sides, so it leaves its tile without a search, however crowded the tile is.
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
    /// cannot see, like visuals.
    public virtual void Destroy(World world)
    {
    }

    // Moves the solid to another tile, where it becomes the newest. Mob.MoveTo is the only
    // caller, because a WorldObject never moves.
    private protected void Move(Tile tile)
    {
        if (Index is null)
        {
            throw new InvalidOperationException($"This {GetType().Name} is not in the World.");
        }

        if (tile == _tile)
        {
            return;
        }

        Index.Unlink(this);
        _tile = tile;
        Index.Link(this);
    }
}

// Every solid on the map, by tile. World keeps one, and Beam.Trace reads it.
internal sealed class SolidIndex
{
    // The newest solid on each tile. The older solids follow it through Solid.Older. A tile
    // with no solids has no entry.
    // TODO: one dictionary entry for each tile that holds a solid. Reads and moves stay
    // O(1) at any size. A map that is mostly full, like solid terrain, uses several times the
    // memory of one flat array per chunk. Change to arrays per chunk when terrain comes.
    private readonly Dictionary<Tile, Solid> _newest = [];

    public Solid? NewestAt(Tile tile) => _newest.GetValueOrDefault(tile);

    // Puts the solid on the map. It throws if the solid is in a World already, because a
    // second link would break the chain of its tile.
    public void Add(Solid solid)
    {
        if (solid.Index is not null)
        {
            throw new InvalidOperationException(
                $"This {solid.GetType().Name} is in a World already.");
        }

        solid.Index = this;
        Link(solid);
    }

    // Takes the solid off the map. A solid that is not on this map stays as it is.
    public void Remove(Solid solid)
    {
        if (solid.Index != this)
        {
            return;
        }

        Unlink(solid);
        solid.Index = null;
    }

    // Makes the solid the newest on its tile.
    public void Link(Solid solid)
    {
        if (_newest.TryGetValue(solid.Tile, out var older))
        {
            solid.Older = older;
            older.Newer = solid;
        }

        _newest[solid.Tile] = solid;
    }

    // Takes the solid out of the chain of its tile. Its neighbors join up around it.
    public void Unlink(Solid solid)
    {
        if (solid.Newer is not null)
        {
            solid.Newer.Older = solid.Older;
        }
        else if (solid.Older is not null)
        {
            _newest[solid.Tile] = solid.Older;
        }
        else
        {
            _newest.Remove(solid.Tile);
        }

        solid.Older?.Newer = solid.Newer;

        solid.Newer = null;
        solid.Older = null;
    }
}

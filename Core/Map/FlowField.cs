using System;
using System.Collections.Generic;

namespace Luminology.Core.Map;

/// The way to one goal tile from every tile around it, on the floor of the goal's layer.
///
/// Picture rain on a hill. Every drop finds the drain by going downhill, and no drop needs a
/// map. A flow field is that hill. One search from the goal gives each tile its walking cost
/// to the goal. Then a unit on any tile only steps to the cheapest neighbor. A group of 1,000
/// units that walks to one place shares one field, so the search runs once, not 1,000 times.
/// Real-time strategy games with huge armies use the same idea.
///
/// - It looks Radius tiles out from the goal on X and on Z.
/// - A tile with an obstacle has no way through it. See World.IsBlocked.
/// - A step to a diagonal neighbor costs 14 and a straight step costs 10, close to 1.4 to 1.
/// - A diagonal step is allowed only when both tiles beside it are free, so a unit never cuts
///   the corner of a wall.
public sealed class FlowField
{
    private const int Straight = 10;
    private const int Diagonal = 14;
    private const int Unreached = int.MaxValue;

    // The 8 neighbors, the 4 straight ones first. The fixed order settles a tie the same way on
    // every run.
    private static readonly (int X, int Z)[] Neighbors =
        [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    private readonly int _side;
    private readonly bool[] _blocked;
    private readonly int[] _cost;

    public FlowField(World world, Tile goal, int radius)
    {
        if (radius is <= 0 or > 512)
        {
            throw new ArgumentOutOfRangeException(
                nameof(radius), radius, "A flow field reaches from 1 to 512 tiles.");
        }

        Goal = goal;
        Radius = radius;
        _side = 2 * radius + 1;
        _blocked = new bool[_side * _side];
        _cost = new int[_side * _side];
        for (var z = 0; z < _side; z++)
        {
            for (var x = 0; x < _side; x++)
            {
                _blocked[z * _side + x] = world.IsBlocked(TileAt(x, z));
            }
        }

        Search();
    }

    public Tile Goal { get; }

    public int Radius { get; }

    /// The neighbor to walk to next from a tile. It is null when the tile is the goal, outside
    /// the field, or cut off from the goal.
    public Tile? Next(Tile from)
    {
        if (from.Y != Goal.Y || !TryIndex(from.X, from.Z, out var x, out var z))
        {
            return null;
        }

        var best = _cost[z * _side + x];
        Tile? next = null;
        foreach (var (stepX, stepZ) in Neighbors)
        {
            if (!CanStep(x, z, stepX, stepZ) || _cost[(z + stepZ) * _side + x + stepX] >= best) continue;

            best = _cost[(z + stepZ) * _side + x + stepX];
            next = TileAt(x + stepX, z + stepZ);
        }

        return next;
    }

    // Dijkstra's search from the goal outward. The goal counts as free even under an
    // obstacle, so units walk as near to it as they can.
    private void Search()
    {
        Array.Fill(_cost, Unreached);
        var start = Radius * _side + Radius;
        _cost[start] = 0;
        var frontier = new PriorityQueue<int, int>();
        frontier.Enqueue(start, 0);
        while (frontier.TryDequeue(out var index, out var cost))
        {
            if (cost > _cost[index])
            {
                continue;
            }

            var x = index % _side;
            var z = index / _side;
            foreach (var (stepX, stepZ) in Neighbors)
            {
                if (!CanStep(x, z, stepX, stepZ))
                {
                    continue;
                }

                var next = (z + stepZ) * _side + x + stepX;
                var nextCost = cost + (stepX != 0 && stepZ != 0 ? Diagonal : Straight);
                if (nextCost < _cost[next])
                {
                    _cost[next] = nextCost;
                    frontier.Enqueue(next, nextCost);
                }
            }
        }
    }

    // True if a step from (x, z) by (stepX, stepZ) stays in the field and lands on a free
    // tile. It must also not cut the corner of an obstacle.
    private bool CanStep(int x, int z, int stepX, int stepZ)
    {
        var toX = x + stepX;
        var toZ = z + stepZ;
        if (toX < 0 || toZ < 0 || toX >= _side || toZ >= _side || IsBlocked(toX, toZ))
        {
            return false;
        }

        var diagonal = stepX != 0 && stepZ != 0;
        return !diagonal || (!IsBlocked(toX, z) && !IsBlocked(x, toZ));
    }

    // The goal is free even under an obstacle, so a unit can head for it.
    private bool IsBlocked(int x, int z) =>
        _blocked[z * _side + x] && !(x == Radius && z == Radius);

    private Tile TileAt(int x, int z) => new(Goal.X - Radius + x, Goal.Y, Goal.Z - Radius + z);

    private bool TryIndex(int tileX, int tileZ, out int x, out int z)
    {
        x = tileX - (Goal.X - Radius);
        z = tileZ - (Goal.Z - Radius);
        return x >= 0 && z >= 0 && x < _side && z < _side;
    }
}
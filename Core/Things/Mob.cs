using Luminology.Core.Map;
using Luminology.Core.Physics;

namespace Luminology.Core.Things;

/// Something that moves, like the player, an NPC or an enemy. It starts on its Tile. See
/// Solid.
public abstract class Mob(Geometry geometry, Material material) : Solid(geometry, material)
{
    /// Moves the mob to another tile in O(1), and makes no new objects. It throws when the mob
    /// is not in the World.
    public void MoveTo(Tile tile) => Move(tile);
}

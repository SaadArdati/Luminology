using Luminology.Core.Physics;

namespace Luminology.Core.Things;

/// Something that stays on one tile for its whole life, like a wall, terrain, a laser tower or
/// a solar panel. Its Tile is set when it is made, and it never moves. See Solid.
public abstract class WorldObject(Geometry geometry, Material material) : Solid(geometry, material);

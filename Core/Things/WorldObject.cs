using Luminology.Core.Map;
using Luminology.Core.Physics;

namespace Luminology.Core.Things;

/// Something that stays on one tile for its whole life, like a wall, terrain, a laser tower or
/// a solar panel. Its Tile and Facing are set when it is made, and they never change.
///
/// Geometry is where it is solid inside its tile. A beam at head height misses a short
/// building, and hits a tower. Change Geometry at any time, for example to swing a flag. See
/// Solid for the rest.
///
/// Each kind gives its Turning to this constructor, so each kind decides how it can turn.
public abstract class WorldObject(Geometry geometry, Material material, Turning turning)
    : Solid(material)
{
    private readonly Angle _facing;

    public required Tile Tile { get; init; }

    public Turning Turning => turning;

    /// The way it faces, as a yaw like the Rotation.Y of a Godot Node3D. At 0 it faces -Z, and
    /// a quarter turn faces -X. Its Turning must allow the facing.
    ///
    /// The constructor gets the geometry for Facing 0. Facing turns that geometry about the
    /// middle of the tile, so the hits that a beam finds turn with the model.
    public Angle Facing
    {
        get => _facing;
        init
        {
            _facing = turning.Check(value);
            Geometry = Geometry.Turned(_facing);
        }
    }

    public Geometry Geometry { get; set; } = geometry;

    /// True if it stops mobs from walking into its tile. A box taller than a quarter of a tile
    /// does, like a wall or a tower. A low box does not, like a pressure plate. A pane does.
    public bool IsObstacle =>
        Geometry is not Geometry.Box box || box.Max.Y - box.Min.Y > Point.PerTile / 4;
}

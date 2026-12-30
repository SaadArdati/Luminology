using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;

namespace Luminology.Game.Optics;

/// A tall mirror across the middle of its tile, on a round foot that turns freely. A beam that
/// hits it bounces off, so a laser can shoot around a corner. The mirror faces its Facing.
public sealed class Reflector() : WorldObject(Glass, new Mirror(), Turning.Free)
{
    // At Facing 0, one tile wide along X through the middle of the tile, and one tile tall.
    private static readonly Geometry.Pane Glass = new(
        new Point(0, 0, Point.PerTile / 2),
        new Point(Point.PerTile, 0, 0),
        new Point(0, Point.PerTile, 0));
}

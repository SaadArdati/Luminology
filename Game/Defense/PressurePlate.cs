using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Game.Events;
using Luminology.Game.Optics;

namespace Luminology.Game.Defense;

/// Clicks when something steps on its tile. It never ticks. It only reacts.
public sealed class PressurePlate() : WorldObject(Slab, new Opaque(), Turning.None)
{
    // A thin slab on the floor of its tile. A beam at head height flies over it.
    private static readonly Geometry.Box Slab = new(
        new Point(0, 0, 0),
        new Point(Point.PerTile, Point.PerTile / 16, Point.PerTile));

    private World _world = null!;

    public override void Prepare(World world)
    {
        _world = world;
        _world.Listen<StepEvent>(this, Tile, OnStep);
    }

    private void OnStep(StepEvent step) => _world.Emit(
        new AnnouncementEvent($"Click! Something stepped on the pressure plate at {Tile}."));
}
using Luminology.Core;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Game.Events;
using Luminology.Game.Optics;

namespace Luminology.Game.Power;

// Produces a constant output. It has no decisions to make, so it never ticks. It tells its
// output to every grid that becomes ready, and that is all it ever does.
public sealed class Generator()
    : WorldObject(Geometry.Box.Full, new Opaque(), Turning.Quarter)
{
    public required Rate Output { get; init; }

    public override void Prepare(World world)
    {
        world.Listen<PowerGridReadyEvent>(
            this,
            _ => world.Emit(new PowerOutputEvent(this, Output))
        );
    }
}
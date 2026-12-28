using Luminology.Core;
using Luminology.Events;

namespace Luminology.Power;

// Produces a constant output. It has no decisions to make, so it never ticks. It tells its
// output to every grid that becomes ready, and that is all it ever does.
public sealed class Generator : IEntity
{
    public required Rate Output { get; init; }

    public void Prepare(World world)
    {
        world.Listen<PowerGridReadyEvent>(
            this,
            _ => world.Emit(new PowerOutputEvent(this, Output))
        );
    }
}
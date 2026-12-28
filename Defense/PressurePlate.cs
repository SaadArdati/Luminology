using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Events;

namespace Luminology.Defense;

/// Clicks when something steps on its tile. It never ticks. It only reacts.
/// It listens on one exact tile, and the World removes that listen when the plate goes away.
public sealed class PressurePlate : IEntity
{
    private World _world = null!;

    public required Tile Position { get; init; }

    public void Prepare(World world)
    {
        _world = world;
        _world.Listen<StepEvent>(this, Position, OnStep);
    }

    private void OnStep(StepEvent step) => _world.Emit(
        new AnnouncementEvent($"Click! Something stepped on the pressure plate at {Position}."));
}

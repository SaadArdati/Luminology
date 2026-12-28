namespace Luminology.Core;

public readonly record struct EntityAddedEvent(IEntity Entity);

/// An entity left the World. World.Remove emits it with no place, after the entity's Destroy
/// and after its listens are gone. A system that keeps track of entities, like the power
/// grid, listens for it to forget them.
public readonly record struct EntityRemovedEvent(IEntity Entity);
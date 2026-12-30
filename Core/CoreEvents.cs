using Luminology.Core.Things;

namespace Luminology.Core;

/// A world object joined the World. World.Add emits it with no place, after the world object's
/// Prepare. A view that draws the map listens for it.
public readonly record struct WorldObjectAddedEvent(WorldObject WorldObject);

/// A world object left the World. World.Remove emits it with no place, after its Destroy and
/// after its listens are gone. A system that keeps track of world objects, like the power
/// grid, listens for it to forget them.
public readonly record struct WorldObjectRemovedEvent(WorldObject WorldObject);

/// A mob joined the World. World.Add emits it with no place, after the mob's Prepare. A view
/// that draws the map listens for it.
public readonly record struct MobAddedEvent(Mob Mob);

/// A mob left the World, for example because it died. World.Remove emits it with no place,
/// after its Destroy and after its listens are gone. A tower that aims at it listens for it to
/// let go.
public readonly record struct MobRemovedEvent(Mob Mob);

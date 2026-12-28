namespace Luminology.Core;

/// Anything that lives in the World. A power grid, a laser tower, a pressure plate.
///
/// THE TWO HOOKS
///
/// - Prepare runs once, when World.Add adds it. This is where it sets itself up. It keeps
///   the World if it needs it later, listens for the events it cares about, and starts
///   ticking if it has work to do.
/// - Destroy runs once, when World.Remove takes it out. Right after Destroy, every listen
///   it made goes away, ticks included, and an EntityRemovedEvent tells everyone it left.
///   So Destroy only undoes what the World cannot see, like visuals.
///
/// Both are empty by default, so an entity writes only the ones it needs.
///
/// NOTHING TO DECLARE
///
/// An entity never says "I tick" or "I am on the map". It listens for what it needs in
/// Prepare, and those listens are the whole declaration.
public interface IEntity
{
    void Prepare(World world)
    {
    }

    void Destroy(World world)
    {
    }
}

namespace Luminology.Core.Things;

/// A global tracker with no place on the map, like Weather or the PowerGrid. It reacts to the
/// World through listens, the same as a WorldObject or a Mob. It stays for the whole life of
/// the World.
public interface ISystem
{
    /// Runs once, when World.Add adds it. It keeps the World if it needs it later, and listens
    /// for the events it cares about.
    void Prepare(World world);
}

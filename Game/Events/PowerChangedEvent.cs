using Luminology.Core.Things;

namespace Luminology.Game.Events;

/// A consumer gained or lost power. The grid emits it on the consumer's tile. Check Consumer
/// before you react, because two consumers can share a tile.
public readonly record struct PowerChangedEvent(WorldObject Consumer, bool HasPower);
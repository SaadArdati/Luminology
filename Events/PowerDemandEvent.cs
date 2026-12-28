using Luminology.Core;
using Luminology.Core.Map;

namespace Luminology.Events;

/// How much a consumer needs, and the tile where it hears about its power. A consumer emits it
/// with no place when a grid becomes ready.
public readonly record struct PowerDemandEvent(IEntity Entity, Tile Tile, Rate Demand);

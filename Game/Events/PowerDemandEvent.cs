using Luminology.Core;
using Luminology.Core.Things;

namespace Luminology.Game.Events;

/// How much a consumer needs. A consumer emits it with no place when a grid becomes ready. It
/// hears about its power on its own Tile.
public readonly record struct PowerDemandEvent(WorldObject Consumer, Rate Demand);
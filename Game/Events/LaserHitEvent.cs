using Luminology.Core.Map;
using Luminology.Core.Things;

namespace Luminology.Game.Events;

/// A laser beam hit a mob whose feet are on this tile. Nothing listens for it yet. It is the
/// hook for damage, once enemies have health.
public readonly record struct LaserHitEvent(Tile Tile, Mob Target);
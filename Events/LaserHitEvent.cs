using Luminology.Core;
using Luminology.Core.Map;

namespace Luminology.Events;

/// A laser tower hit something on this tile. Nothing listens for it yet. It is the hook for
/// damage, once enemies have health.
public readonly record struct LaserHitEvent(Tile Tile, IEntity Target);

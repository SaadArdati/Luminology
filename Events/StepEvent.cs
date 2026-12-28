using Luminology.Core;
using Luminology.Core.Map;

namespace Luminology.Events;

/// Something walked onto a tile. Walkers emit it, and plates and towers listen for it.
/// The World has no idea what it means.
public readonly record struct StepEvent(Tile Tile, IEntity Walker);

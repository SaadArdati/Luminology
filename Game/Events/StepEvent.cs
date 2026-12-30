using Luminology.Core.Map;
using Luminology.Core.Things;

namespace Luminology.Game.Events;

/// A mob walked onto a tile. Mobs emit it, and plates and towers listen for it.
/// The World has no idea what it means.
public readonly record struct StepEvent(Tile Tile, Mob Mob);
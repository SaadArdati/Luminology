using Luminology.Core;
using Luminology.Core.Things;

namespace Luminology.Game.Events;

/// How much a producer puts into the grid right now. A producer emits it with no place when a
/// grid becomes ready, and again whenever its output changes. The grid keeps the latest one
/// from each producer.
public readonly record struct PowerOutputEvent(WorldObject Producer, Rate Output);

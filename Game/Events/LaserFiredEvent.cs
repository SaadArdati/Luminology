using Luminology.Core.Physics;

namespace Luminology.Game.Events;

/// A laser tower fired, and this is the path of the shot. A tower emits it with no place. A
/// view listens for it to draw the beam.
public readonly record struct LaserFiredEvent(Beam Beam);

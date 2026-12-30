using Luminology.Core.Map;

namespace Luminology.Core.Physics;

/// What a world object or a mob does to a beam that hits it, like a mirror, glass or a lens.
///
/// Beam.Trace asks the material of each solid that a beam hits, in order along the beam.
public abstract class Material
{
    /// The direction that the beam goes in after the hit.
    ///
    /// - Return incoming to let the beam pass, like glass.
    /// - Return a new direction to turn the beam, like a mirror with incoming.Reflect(normal).
    ///   The new beam starts at the exact point of the hit.
    /// - Return null to stop the beam, like a wall.
    ///
    /// normal points out of a box, through the face that the beam hit. On a panel, it points
    /// to the side that the beam comes from. leaving is true when the beam leaves a box. That
    /// happens to a beam that starts inside its own tower, or one that turned into a lens.
    ///
    /// Use only Direction math, like Reflect and Refract. They're discrete/exact and will
    /// behave the same on all platforms.
    public abstract Direction? OnHit(Direction incoming, Direction normal, bool leaving);
}

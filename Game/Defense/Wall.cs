using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Game.Optics;

namespace Luminology.Game.Defense;

/// A full block that stops mobs and beams. Mobs walk around it, and a laser cannot shoot
/// through it.
public sealed class Wall() : WorldObject(Geometry.Box.Full, new Opaque(), Turning.None);

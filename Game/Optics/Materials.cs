using System;
using Luminology.Core.Map;
using Luminology.Core.Physics;

namespace Luminology.Game.Optics;

/// Stops a beam, like a wall, terrain, an enemy or a tower. A beam that starts inside, like one
/// from an emitter inside its own tower, leaves freely.
public sealed class Opaque : Material
{
    public override Direction? OnHit(Direction incoming, Direction normal, bool leaving) =>
        leaving ? incoming : null;
}

/// Reflects a beam, from the exact point where the beam hits it.
public sealed class Mirror : Material
{
    public override Direction? OnHit(Direction incoming, Direction normal, bool leaving) =>
        leaving ? incoming : incoming.Reflect(normal);
}

/// Lets a beam through, unchanged.
public sealed class Glass : Material
{
    public override Direction? OnHit(Direction incoming, Direction normal, bool leaving) =>
        incoming;
}

/// Bends a beam where it goes in, and again where it comes out, by Snell's law. A beam that
/// meets the inside of a face too flat reflects back in.
public sealed class Lens : Material
{
    /// The refractive index of air, in the same thousandths as Index.
    public const int Air = 1000;

    /// Index is the refractive index in thousandths. 1500 is glass at 1.5, and 1333 is water.
    public Lens(int index)
    {
        if (index is <= 0 or > Direction.MaxIndex)
        {
            throw new ArgumentOutOfRangeException(
                nameof(index),
                index,
                $"A refractive index goes from 1 to {Direction.MaxIndex}.");
        }

        Index = index;
    }

    public int Index { get; }

    // TODO: Every lens has air outside it. Two lenses that touch bend the beam out and back
    // in. Give the beam the index it is in, if lenses will touch.
    public override Direction? OnHit(Direction incoming, Direction normal, bool leaving) =>
        leaving
            ? incoming.Refract(normal, Index, Air)
            : incoming.Refract(normal, Air, Index);
}

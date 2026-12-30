using System;

namespace Luminology.Core.Map;

/// A way to point in 3D, like the heading of a beam or the facing of a mirror. Y is up. Only
/// the ratio between X, Y and Z counts, so (1, 0, 1) and (5, 0, 5) point the same way.
///
/// The parts are ints and not longs. That keeps every product in Beam.Trace inside an Int128.
public readonly record struct Direction(int X, int Y, int Z)
{
    /// The highest index that Refract takes.
    public const int MaxIndex = ushort.MaxValue;

    // The working size of a direction. Beam.Trace and Reflect scale a direction until its
    // biggest part is just below 2^Bits, so a bounce keeps every part inside an int.
    internal const int Bits = 30;

    public bool IsZero => X == 0 && Y == 0 && Z == 0;

    // The size of the biggest part. A long, because Math.Abs(int.MinValue) overflows an int.
    internal long Biggest =>
        Math.Max(Math.Abs((long)X), Math.Max(Math.Abs((long)Y), Math.Abs((long)Z)));

    // The part along one axis, 0 for X, 1 for Y and 2 for Z.
    internal int this[int axis] => axis switch
    {
        0 => X,
        1 => Y,
        _ => Z,
    };

    /// The way a Godot Node3D faces when its Rotation is (pitch, yaw, 0). Like in Godot, yaw 0
    /// and pitch 0 face -Z, a quarter turn of yaw faces -X, and a positive pitch looks up.
    /// A mirror or an emitter can keep its yaw and pitch, and give the same angles to its
    /// Node3D.
    public static Direction FromYawPitch(Angle yaw, Angle pitch)
    {
        long cosPitch = pitch.Cos();

        // Division rounds toward zero, so a turn to the left and a turn to the right round
        // the same way.
        return new Direction(
            (int)(-yaw.Sin() * cosPitch / Angle.One),
            pitch.Sin(),
            (int)(-yaw.Cos() * cosPitch / Angle.One));
    }

    /// The way from one point to another, like a tower that faces its target. It needs no
    /// angles, because a direction is only a ratio. Null when the points are the same, because
    /// then there is no way to face.
    ///
    /// It is exact while the points are less than 16,384 tiles apart on each axis. Past that,
    /// it halves the way until it fits, and the ratio can change in its last bits.
    public static Direction? Toward(Point from, Point to)
    {
        var x = to.X - from.X;
        var y = to.Y - from.Y;
        var z = to.Z - from.Z;
        if (x == 0 && y == 0 && z == 0)
        {
            return null;
        }

        return Fit(x, y, z);
    }

    /// The direction after a bounce off a surface with this normal. Either side of the surface
    /// works, and the normal can have any length.
    public Direction Reflect(Direction normal)
    {
        if (normal.IsZero)
        {
            throw new ArgumentException("A surface cannot face (0, 0, 0).", nameof(normal));
        }

        // The bounce is
        //   direction - normal × 2 (direction · normal) / (normal · normal).
        // The division by normal · normal lets a normal have any length. Below 2^Bits, the
        // parts after the bounce still fit in an int, because a bounce keeps the length.
        var direction = Scaled(Bits);
        var twiceApproach = 2 * direction.Dot(normal);
        var normalSquared = normal.Dot(normal);
        return new Direction(
            (int)(direction.X - normal.X * twiceApproach / normalSquared),
            (int)(direction.Y - normal.Y * twiceApproach / normalSquared),
            (int)(direction.Z - normal.Z * twiceApproach / normalSquared));
    }

    /// The direction after the beam goes through a surface with this normal, from a material
    /// with fromIndex into one with toIndex, by Snell's law. Either side of the surface works.
    ///
    /// Only the ratio of the two indexes counts, so 1000 and 1500 work like 1.0 and 1.5. If
    /// the beam meets the surface too flat to get out, it reflects instead. That is total
    /// internal reflection, like light that cannot leave the side of a glass block.
    public Direction Refract(Direction normal, int fromIndex, int toIndex)
    {
        if (normal.IsZero)
        {
            throw new ArgumentException("A surface cannot face (0, 0, 0).", nameof(normal));
        }

        CheckIndex(fromIndex, nameof(fromIndex));
        CheckIndex(toIndex, nameof(toIndex));

        // Take unit vectors d and n, with n against d, and r = from / to. Snell's law gives
        //   r d + (r cos - √(1 - r² (1 - cos²))) n, with cos = -(d · n).
        // Multiply it by to × (n · n) × |d|. It still points the same way, and only one root
        // stays. With c = -(d · n), it is
        //   from (n · n) d + (from c - √S) n.
        // S is
        //   to² (n · n)(d · d) - from² ((n · n)(d · d) - c²).
        // With parts below 2^22 and indexes up to MaxIndex, every product fits in an Int128.
        // TODO: 22 bits put the angle about 1e-6 off. Use BigInteger here if lenses must
        // aim finer.
        var d = Scaled(22);
        var n = normal.Scaled(22);
        var c = -d.Dot(n);
        if (c < 0)
        {
            n = n.Reversed();
            c = -c;
        }

        Int128 from = fromIndex;
        Int128 to = toIndex;
        var nn = n.Dot(n);
        var dd = d.Dot(d);
        var s = to * to * nn * dd - from * from * (nn * dd - c * c);

        // Total internal reflection.
        if (s < 0)
        {
            return Reflect(normal);
        }

        var k = from * c - SquareRoot(s);
        return Fit(
            from * nn * d.X + k * n.X,
            from * nn * d.Y + k * n.Y,
            from * nn * d.Z + k * n.Z
        );
    }

    // The same direction, with its biggest part from 2^(bits - 1) to just below 2^bits.
    // Doubling keeps the ratio exact. Halving can change it in the last bit.
    internal Direction Scaled(int bits)
    {
        if (IsZero)
        {
            throw new InvalidOperationException("The direction (0, 0, 0) points nowhere.");
        }

        var direction = this;
        while (direction.Biggest >= 1L << bits)
        {
            direction = new Direction(direction.X >> 1, direction.Y >> 1, direction.Z >> 1);
        }

        while (direction.Biggest < 1L << (bits - 1))
        {
            direction = new Direction(direction.X * 2, direction.Y * 2, direction.Z * 2);
        }

        return direction;
    }

    internal Int128 Dot(Direction other) =>
        (Int128)X * other.X + (Int128)Y * other.Y + (Int128)Z * other.Z;

    // The same direction, the other way around. Use it only on a scaled direction, because
    // the negative of int.MinValue does not fit in an int.
    internal Direction Reversed() => new(-X, -Y, -Z);

    // Halves big parts until each one is below 2^Bits.
    internal static Direction Fit(Int128 x, Int128 y, Int128 z)
    {
        var limit = (Int128)1 << Bits;
        while (Int128.Abs(x) >= limit || Int128.Abs(y) >= limit || Int128.Abs(z) >= limit)
        {
            x >>= 1;
            y >>= 1;
            z >>= 1;
        }

        return new Direction((int)x, (int)y, (int)z);
    }

    // The whole-number square root, rounded down. The double only gives a first guess. One
    // Newton step and the two loops make the answer exact, so it is the same on every machine.
    internal static Int128 SquareRoot(Int128 value)
    {
        if (value < 2)
        {
            return value;
        }

        var root = (Int128)Math.Sqrt((double)value);
        root = (root + value / root) / 2;
        while (root * root > value)
        {
            root--;
        }

        while ((root + 1) * (root + 1) <= value)
        {
            root++;
        }

        return root;
    }

    private static void CheckIndex(int index, string name)
    {
        if (index is <= 0 or > MaxIndex)
        {
            throw new ArgumentOutOfRangeException(
                name, index, $"A refractive index goes from 1 to {MaxIndex}.");
        }
    }
}

/// An exact angle, in whole steps of 1/65,536 of a full turn.
///
/// WHY NOT DEGREES IN A DOUBLE
///
/// Math.Sin calls the sine of the operating system, and two systems can give different last
/// bits. A mirror could then face a hair differently on two machines, and a beam could hit on
/// one machine and miss on the other. An Angle is a whole number, and Sin and Cos use whole
/// numbers only, so every machine gets the same bits.
///
/// 65,536 is 2^16, so an angle wraps around a full turn with a mask. A quarter turn (90°) is
/// 16,384 steps and an eighth turn (45°) is 8,192 steps, both exact. One degree is about 182
/// steps.
public readonly record struct Angle(int Steps)
{
    public const int PerTurn = 1 << 16;

    /// 1 in the numbers that Sin and Cos give. Their results go from -One to One.
    public const int One = 1 << 30;

    // Series works with this many bits after the point, and rounds to 30 bits at the end.
    private const int SeriesBits = 61;

    // π with SeriesBits bits after the point.
    private const long Pi = 7244019458077122842;

    // At an eighth turn, this many terms of Series give more bits than the 30 that it keeps.
    private const int SeriesTerms = 10;

    /// The sine, from -One to One. Game code can use it to turn the edges of a panel.
    public int Sin()
    {
        var step = Steps & (PerTurn - 1);

        // The second half of a turn is the first half upside down.
        var negative = step >= PerTurn / 2;
        if (negative)
        {
            step -= PerTurn / 2;
        }

        // The second quarter is the first quarter backward.
        if (step > PerTurn / 4)
        {
            step = PerTurn / 2 - step;
        }

        // Each series gets at most an eighth turn, where it is most exact.
        var value = step <= PerTurn / 8
            ? Series(step, sine: true)
            : Series(PerTurn / 4 - step, sine: false);
        return negative ? -value : value;
    }

    /// The cosine, from -One to One. It is the sine a quarter turn later. The mask comes first,
    /// so that adding the quarter turn cannot overflow.
    public int Cos() => new Angle((Steps & (PerTurn - 1)) + PerTurn / 4).Sin();

    // The Taylor series of the sine or the cosine, for 0 to an eighth turn.
    //   sin x = x - x^3/3! + x^5/5! - ...
    //   cos x = 1 - x^2/2! + x^4/4! - ...
    // Each term is the term before it, times -x^2, divided by the next two whole numbers.
    private static int Series(int step, bool sine)
    {
        // The angle in radians, with SeriesBits bits after the point.
        var x = step * (Int128)Pi / (PerTurn / 2);
        var xSquared = (x * x) >> SeriesBits;

        var term = sine ? x : (Int128)1 << SeriesBits;
        var power = sine ? 1 : 0;
        var sum = term;
        for (var i = 0; i < SeriesTerms; i++)
        {
            var timesXSquared = (term * xSquared) >> SeriesBits;
            term = -timesXSquared / ((power + 1) * (power + 2));
            power += 2;
            sum += term;
        }

        // Round to 30 bits after the point.
        const int dropped = SeriesBits - 30;
        return (int)((sum + ((Int128)1 << (dropped - 1))) >> dropped);
    }
}
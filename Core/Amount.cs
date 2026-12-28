using System;
using System.Globalization;

namespace Luminology.Core;

/// WHAT AN AMOUNT IS
///
/// An Amount is how much of something you have. 300 joules of energy, 12 units of
/// pollution, 4 tons of iron ore. It is the bucket that a Rate fills.
///
/// A Rate says how fast, an Amount says how much. A 300 W solar panel is a Rate. The energy
/// it has made since sunrise is an Amount. Like a car, where the speedometer is the Rate and
/// the odometer is the Amount.
///
/// An Amount does not know its unit either. The property name says which, like
/// PowerGrid.EnergyProduced for joules.
///
/// HOW YOU GET ONE
///
/// Let a Rate flow for some ticks. rate.Over(tick.ElapsedTicks) gives you the Amount that piled up,
/// and amounts add together with +. That is how PowerGrid keeps its EnergyProduced total.
///
/// Or name one directly with Amount.Of, like Amount.Of(1) for one shot. A laser tower charges
/// its FireRate into an Amount every tick, and fires one shot each time the charge reaches
/// Amount.Of(1), taking that one shot back off with -.
///
/// HOW IT WORKS INSIDE
///
/// An Amount stores a whole number of quanta, and one unit is 64,000 quanta. The 64,000 is
/// 64 ticks per second times 1000. That makes the smallest Rate, 0.001 per second, add
/// exactly one quantum per tick, so Rate and Amount fit together with no rounding at all.
///
///   1 J                       is 64,000 quanta
///   300 W for one tick        is 300,000 quanta, which is 4.6875 J
///   300 W for 64 ticks (1 s)  is 19,200,000 quanta, which is exactly 300 J
///
/// The quanta live in an Int128, which holds about 2.6 × 10^33 units. A 1 gigawatt power
/// plant running since the Big Bang makes about 4.4 × 10^26 J, less than a millionth of
/// the limit. So a total does not overflow, however long the world runs.
///
/// One limit is smaller. Units turns the total into a decimal for the UI, and a decimal
/// stops at about 1.2 × 10^24 units. A bigger Amount is still stored exactly, but Units
/// throws for it.
///
/// <summary>
/// An exact quantity of anything, such as energy in joules. It is a whole number of quanta,
/// so totals never drift. See the notes above the struct for the full story.
/// </summary>
public readonly record struct Amount
{
    /// 64 ticks per second times 1000. It makes a rate of 0.001 per second exactly one
    /// quantum per tick.
    public const long QuantaPerUnit = WorldClock.TicksPerSecond * 1000L;

    /// The whole number of quanta. Int128, so totals do not overflow in practice.
    private readonly Int128 _quanta;

    private Amount(Int128 quanta) => _quanta = quanta;

    /// The amount in normal units, for the UI. 19,200,000 quanta gives 300.
    /// It throws above about 1.2 × 10^24 units, because a decimal cannot hold more.
    public decimal Units => (decimal)_quanta / QuantaPerUnit;

    /// Nothing at all. The same as default(Amount).
    public static Amount Zero => default;

    /// An amount in normal units, like Amount.Of(1) for one shot. It throws if the value is
    /// finer than one quantum, 1/64,000 of a unit, instead of rounding it.
    public static Amount Of(decimal units)
    {
        var quanta = units * QuantaPerUnit;
        if (quanta != decimal.Truncate(quanta))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{units} is finer than one quantum, 1/64,000 of a unit."),
                nameof(units));
        }
        return new Amount((Int128)quanta);
    }

    /// Rate.Over uses this. Code outside the Core uses Amount.Of instead.
    internal static Amount FromQuanta(Int128 quanta) => new(quanta);

    /// Amounts add up like numbers, so a total can grow tick by tick.
    public static Amount operator +(Amount a, Amount b) => new(a._quanta + b._quanta);

    /// Takes one amount away from another, like one shot off a charge.
    public static Amount operator -(Amount a, Amount b) => new(a._quanta - b._quanta);

    /// Comparisons answer questions like "is the charge enough for one shot?".
    public static bool operator >=(Amount a, Amount b) => a._quanta >= b._quanta;

    public static bool operator <=(Amount a, Amount b) => a._quanta <= b._quanta;

    /// Like "4.6875", always with a dot in every language, because it is for logs and
    /// debugging. Format Units for the player's language in the UI instead.
    public override string ToString() => Units.ToString(CultureInfo.InvariantCulture);
}

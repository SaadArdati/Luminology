using System;
using System.Globalization;

namespace Luminology.Core;

/// WHAT A RATE IS
///
/// A solar panel makes 300 watts. That is a Rate. It says how fast something flows, not
/// how much of it you have. How much you end up with is an Amount, like the 300 joules the
/// panel makes in one second.
///
/// Think of a car. The speedometer says 100 km/h, that is a Rate. The odometer says 250 km,
/// that is an Amount. Rate is the tap, Amount is the bucket.
///
/// A Rate does not know its unit. Watts, pollution per second and iron ore per second all
/// fit. The property name says which, like PeakOutput for watts.
///
/// WHY NOT JUST USE A DOUBLE
///
/// A double cannot store 0.1 exactly, so it rounds a tiny bit on every tick. In our own
/// test, a 0.1 W generator added up with doubles at 64 ticks per second ended up with
/// 0.19999999999999954 J after 2 seconds instead of 0.2 J. Leave it running for a thousand
/// years and the factory has quietly lost energy.
///
/// A Rate is a whole number, so it never rounds. 300 W for a thousand years comes out exact,
/// down to the last crumb.
///
/// HOW IT WORKS INSIDE
///
/// A Rate stores how many "quanta" flow in one tick. One quantum per tick is 0.001 units per
/// second, the smallest step a Rate can hold safely.
///
///   Rate.PerSecond(300)   stores 300,000 quanta per tick
///   Rate.PerSecond(0.1)   stores 100 quanta per tick
///   Rate.PerSecond(0.001) stores 1 quantum per tick
///   Rate.PerSecond(0.0001) throws, because that is less than one quantum per tick
///
/// The biggest Rate is about 9.2 quadrillion per second. A Debug build throws if a sum
/// goes past that. A Release build would wrap around, so keep rates far below it.
///
/// WHERE YOU MEET ONE
///
/// - A machine declares one, like Generator.Output, SolarPanel.PeakOutput and
///   LaserTower.Demand.
/// - A producer reports one in a PowerOutputEvent whenever its output changes.
/// - PowerGrid keeps them added up in Supply and Demand, then turns Supply into energy with
///   Supply.Over(tick.ElapsedTicks).
///
/// <summary>
/// An exact amount per second, such as power in watts. It is a whole number of quanta per
/// tick, so adding it up never rounds. See the notes above the struct for the full story.
/// </summary>
public readonly record struct Rate
{
    /// How much flows in one tick, in quanta. 300 W is stored as 300,000.
    private readonly long _quantaPerTick;

    private Rate(long quantaPerTick) => _quantaPerTick = quantaPerTick;

    /// Nothing flows. The same as default(Rate).
    public static Rate Zero => default;

    /// The rate in normal units per second, for the UI. Rate.PerSecond(300) gives 300.
    /// It is exact, because a decimal holds every value a Rate can.
    public decimal UnitsPerSecond =>
        (decimal)_quantaPerTick * WorldClock.TicksPerSecond / Amount.QuantaPerUnit;

    /// How much piles up when this rate flows for some ticks. 300 W over 64 ticks, which is
    /// one second, is exactly 300 J. It is exact for any number of ticks, so pass the
    /// ElapsedTicks of the TickEvent you got.
    public Amount Over(ulong ticks) => Amount.FromQuanta((Int128)_quantaPerTick * ticks);

    /// The way to make a Rate. Give it a normal per-second value, like 300 for 300 W.
    /// It throws if the value is finer than 0.001 per second, instead of rounding it.
    public static Rate PerSecond(decimal units)
    {
        var quantaPerTick = units * Amount.QuantaPerUnit / WorldClock.TicksPerSecond;
        if (quantaPerTick != decimal.Truncate(quantaPerTick))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{units} per second is finer than 0.001 per second, the smallest step."),
                nameof(units));
        }
        return new Rate((long)quantaPerTick);
    }

    /// Rates add up like numbers, so a grid can total all its producers into one Supply.
    public static Rate operator +(Rate a, Rate b) => new(a._quantaPerTick + b._quantaPerTick);

    /// Takes one rate away from another. The result can be negative, like a supply that
    /// falls short of the demand.
    public static Rate operator -(Rate a, Rate b) => new(a._quantaPerTick - b._quantaPerTick);

    /// Comparisons answer questions like "is the supply big enough for this tower?".
    /// Two rates are equal when they hold the same quanta, so == works too.
    public static bool operator >(Rate a, Rate b) => a._quantaPerTick > b._quantaPerTick;

    public static bool operator <(Rate a, Rate b) => a._quantaPerTick < b._quantaPerTick;

    public static bool operator >=(Rate a, Rate b) => a._quantaPerTick >= b._quantaPerTick;

    public static bool operator <=(Rate a, Rate b) => a._quantaPerTick <= b._quantaPerTick;

    /// Like "300.5 per second", always with a dot in every language, because it is for logs
    /// and debugging. Format UnitsPerSecond for the player's language in the UI instead.
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{UnitsPerSecond} per second");
}

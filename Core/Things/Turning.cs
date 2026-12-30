using System;
using Luminology.Core.Map;

namespace Luminology.Core.Things;

/// How a kind of world object can turn on its tile. Each kind picks one in its constructor.
public sealed class Turning
{
    /// It never turns, like a wall that looks the same from every side. Its Facing stays 0.
    public static readonly Turning None = new(0, nameof(None));

    /// It faces one of the four sides of its tile, like most buildings.
    public static readonly Turning Quarter = new(Angle.PerTurn / 4, nameof(Quarter));

    /// It faces any step of a turn, like a mirror that aims a beam.
    public static readonly Turning Free = new(1, nameof(Free));

    private const int Mask = Angle.PerTurn - 1;

    // The smallest turn that it takes, or 0 if it never turns.
    private readonly int _step;
    private readonly string _name;

    private Turning(int step, string name)
    {
        _step = step;
        _name = name;
    }

    /// The facing that it allows nearest to this one, from 0 to one step below a full turn.
    /// The build tool snaps the facing from the mouse with it.
    public Angle Snap(Angle facing)
    {
        if (_step == 0)
        {
            return default;
        }

        var steps = facing.Steps & Mask;
        return new Angle(((steps + _step / 2) / _step * _step) & Mask);
    }

    public override string ToString() => _name;

    // The facing from 0 to one step below a full turn. It throws if this turning does not
    // allow the facing.
    internal Angle Check(Angle facing)
    {
        var snapped = Snap(facing);
        if (snapped.Steps != (facing.Steps & Mask))
        {
            throw new ArgumentOutOfRangeException(
                nameof(facing), facing, $"It turns by {_name} only. Snap the facing first.");
        }

        return snapped;
    }
}

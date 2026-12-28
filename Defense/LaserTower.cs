using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Ticking;
using Luminology.Events;

namespace Luminology.Defense;

/// HOW A LASER TOWER WORKS
///
/// It sleeps until something worth shooting shows up. It never scans for enemies.
///
/// - In Prepare, it listens for StepEvent on the surrounding chunks, and for PowerChangedEvent
///   on its own tile. It answers the grid's PowerGridReadyEvent with its Demand. It does not
///   tick yet.
/// - Something steps into a watched chunk, and the World calls OnStep.
/// - OnStep locks on to the first walker that steps within Range, and follows its steps.
/// - As soon as it has both a target and power, it listens for ticks. OnStep and
///   OnPowerChanged both check, because either one can complete the pair.
/// - OnTick fires at the target. When the target or the power is gone, it stops listening
///   for ticks, and costs nothing until the next step or the next power change.
///
/// FIRE RATE IS A RATE, NOT A TICK RATE
///
/// The tower always ticks EveryTick. FireRate is a Rate of shots per second that charges up
/// every tick, and one full charge is one shot. 0.5 shots per second fires every 2 seconds.
/// 10 shots per second fires every 0.1 seconds, which is 6.4 ticks, so the gaps take turns
/// between 6 and 7 ticks and land exactly 10 shots in every 64 ticks.
///
/// WHY IT LISTENS ON RANGE + 1
///
/// So the step that takes the target out of range still lands in a watched chunk, and the
/// tower lets go. A target that vanishes without a step, like a teleport or a death, will need
/// its own event later.
///
/// <summary>
/// Sleeps until a step comes within range, then fires at that walker at FireRate while it has
/// power. See the notes above the class for the full story.
/// </summary>
public sealed class LaserTower : IEntity
{
    private static readonly Amount OneShot = Amount.Of(1);

    private World _world = null!;
    private bool _hasPower;
    private IEntity? _target;
    private Tile _targetTile;
    private Amount _charge;
    private bool _firing;

    public required Tile Position { get; init; }

    /// How far it shoots, in tiles.
    private static int Range => 8;

    /// Shots per second. The default fires once every 2 seconds.
    public Rate FireRate { get; } = Rate.PerSecond(0.5m);

    /// Watts.
    public Rate Demand { get; } = Rate.PerSecond(500);

    public void Prepare(World world)
    {
        _world = world;
        foreach (var chunk in Chunk.Around(Position, Range + 1))
        {
            _world.Listen<StepEvent>(this, chunk, OnStep);
        }

        _world.Listen<PowerChangedEvent>(this, Position, OnPowerChanged);
        _world.Listen<PowerGridReadyEvent>(
            this, _ => _world.Emit(new PowerDemandEvent(this, Position, Demand)));
    }

    private void OnPowerChanged(PowerChangedEvent e)
    {
        // Another consumer on the same tile.
        if (e.Consumer != this)
        {
            return;
        }

        _hasPower = e.HasPower;
        TickIfReady();
    }

    private void OnStep(StepEvent step)
    {
        var inRange = IsInRange(step.Tile);
        if (_target is null && inRange)
        {
            _target = step.Walker;
        }

        if (step.Walker != _target)
        {
            return;
        }

        if (inRange)
        {
            _targetTile = step.Tile;
        }
        else
        {
            _target = null;
        }

        TickIfReady();
    }

    private void OnTick(TickEvent tick)
    {
        if (!_hasPower || _target is null)
        {
            StopFiring();
            _world.RemoveListener(this, TickRate.EveryTick);
            return;
        }

        _charge += FireRate.Over(tick.ElapsedTicks);
        while (_charge >= OneShot)
        {
            _charge -= OneShot;
            Fire(_target);
        }
    }

    // Listening twice does nothing, so this is safe to call whenever something changes.
    private void TickIfReady()
    {
        if (_hasPower && _target is not null)
        {
            _world.Listen(this, TickRate.EveryTick, OnTick);
        }
    }

    private void Fire(IEntity target)
    {
        if (!_firing)
        {
            _firing = true;
            _world.Emit(new AnnouncementEvent("A laser tower opened fire."));
        }

        _world.Emit(_targetTile, new LaserHitEvent(_targetTile, target));
    }

    // A new target starts from an empty charge, so it never gets an instant shot.
    private void StopFiring()
    {
        _charge = Amount.Zero;
        if (!_firing)
        {
            return;
        }

        _firing = false;
        _world.Emit(new AnnouncementEvent("A laser tower stopped firing."));
    }

    private bool IsInRange(Tile tile)
    {
        long dx = (long)tile.X - Position.X;
        long dy = (long)tile.Y - Position.Y;
        return dx * dx + dy * dy <= (long)Range * Range;
    }
}

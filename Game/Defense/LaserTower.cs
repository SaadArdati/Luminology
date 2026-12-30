using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Core.Ticking;
using Luminology.Game.Events;
using Luminology.Game.Optics;

namespace Luminology.Game.Defense;

/// Sleeps until a mob steps within Range, then fires at it at FireRate while it has power.
/// Each shot is a real beam. It can hit another mob that walks in the way, or bounce off a
/// mirror.
/// It never scans for enemies, and costs nothing while it sleeps.
///
/// - It ticks only while it has both a target and power. A step or a power change can
///   complete the pair, so both call WakeOrSleep.
/// - It goes back to sleep the moment the target or the power is gone.
public sealed class LaserTower()
    : WorldObject(Geometry.Box.Full, new Opaque(), Turning.Quarter)
{
    private static readonly Amount SingleShot = Amount.Of(1);

    /// How far it shoots, in tiles.
    private const int Range = 8;

    private World _world = null!;
    private bool _hasPower;
    private Mob? _target;
    private Amount _charge;
    private bool _firing;

    /// Shots per second. The default fires once every 2 seconds.
    ///
    /// It is a Rate, not a TickRate. The tower ticks every tick, and the rate charges up a
    /// little each tick. One full charge is one shot. 10 shots per second is 6.4 ticks for each
    /// shot. So the gaps take turns between 6 and 7 ticks, and exactly 10 shots land in every
    /// 64 ticks.
    public Rate FireRate { get; } = Rate.PerSecond(0.5m);

    /// Watts.
    public Rate Demand { get; } = Rate.PerSecond(500);

    /// True while the power grid covers its Demand. Without power, it never fires.
    public bool HasPower => _hasPower;

    public override void Prepare(World world)
    {
        _world = world;

        // Range + 1, so the step that takes the target out of range still lands in a watched
        // chunk, and the tower lets go.
        foreach (var chunk in Chunk.Around(Tile, Range + 1))
        {
            _world.Listen<StepEvent>(this, chunk, OnStep);
        }

        _world.Listen<PowerChangedEvent>(this, Tile, OnPowerChanged);
        _world.Listen<MobRemovedEvent>(this, OnMobRemoved);
        _world.Listen<PowerGridReadyEvent>(
            this, _ => _world.Emit(new PowerDemandEvent(this, Demand)));
    }

    private void OnPowerChanged(PowerChangedEvent e)
    {
        // Another consumer on the same tile.
        if (e.Consumer != this)
        {
            return;
        }

        _hasPower = e.HasPower;
        WakeOrSleep();
    }

    private void OnStep(StepEvent step)
    {
        var inRange = IsInRange(step.Tile);
        if (_target is null && inRange)
        {
            _target = step.Mob;
        }

        if (step.Mob != _target)
        {
            return;
        }

        if (!inRange)
        {
            _target = null;
        }

        WakeOrSleep();
    }

    // A target can leave without a step, for example when it dies.
    private void OnMobRemoved(MobRemovedEvent e)
    {
        if (e.Mob != _target)
        {
            return;
        }

        _target = null;
        WakeOrSleep();
    }

    private void OnTick(TickEvent tick)
    {
        _charge += FireRate.Over(tick.ElapsedTicks);
        while (_charge >= SingleShot)
        {
            _charge -= SingleShot;
            Fire();
        }
    }

    // Ticks while the tower has both a target and power, and sleeps as soon as either is
    // gone. Listening twice does nothing, so every change can call this.
    private void WakeOrSleep()
    {
        if (_hasPower && _target is not null)
        {
            _world.Listen(this, TickRate.EveryTick, OnTick);
            return;
        }

        StopFiring();
        _world.RemoveListener(this, TickRate.EveryTick);
    }

    private void Fire()
    {
        if (!_firing)
        {
            _firing = true;
            _world.Emit(new AnnouncementEvent("A laser tower opened fire."));
        }

        // WakeOrSleep stops the ticks the moment the target is gone, so a shot always has one.
        if (Direction.Toward(Muzzle, _target!.Center) is not { } aim)
        {
            return;
        }

        var beam = Beam.Trace(_world, Muzzle, aim);
        _world.Emit(new LaserFiredEvent(beam));
        if (beam.StoppedBy is Mob hit)
        {
            _world.Emit(hit.Tile, new LaserHitEvent(hit.Tile, hit));
        }
    }

    // Where a shot starts, near the top of the tower and inside its own box. The beam leaves
    // the box freely, because Opaque lets a beam out.
    private Point Muzzle
    {
        get
        {
            var corner = Point.CornerOf(Tile);
            return new Point(
                corner.X + Point.PerTile / 2,
                corner.Y + Point.PerTile * 7 / 8,
                corner.Z + Point.PerTile / 2);
        }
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
        var dx = (long)tile.X - Tile.X;
        var dy = (long)tile.Y - Tile.Y;
        var dz = (long)tile.Z - Tile.Z;
        return dx * dx + dy * dy + dz * dz <= (long)Range * Range;
    }
}

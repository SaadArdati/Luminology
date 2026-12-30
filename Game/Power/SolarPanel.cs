using Luminology.Game.Climate;
using Luminology.Core;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Game.Events;
using Luminology.Game.Optics;

namespace Luminology.Game.Power;

// Produces PeakOutput in sunlight and nothing otherwise. It tells the grid only when its
// output changes, and tells the player when the rain starts or stops.
public sealed class SolarPanel()
    : WorldObject(Geometry.Box.Full, new Opaque(), Turning.Quarter)
{
    private World _world = null!;
    private Sky _sky;

    public required Rate PeakOutput { get; init; }

    private Rate Output => _sky.HasSunlight ? PeakOutput : Rate.Zero;

    // Both events are sticky, so either one may arrive inside its Listen call.
    public override void Prepare(World world)
    {
        _world = world;
        _world.Listen<SkyChangedEvent>(this, OnSkyChanged);
        _world.Listen<PowerGridReadyEvent>(this, _ => ReportOutput());
    }

    private void OnSkyChanged(SkyChangedEvent e)
    {
        var rainStarted = e.Sky.IsRaining && !_sky.IsRaining;
        var rainStopped = !e.Sky.IsRaining && _sky.IsRaining;
        var before = Output;
        _sky = e.Sky;

        if (Output != before)
        {
            ReportOutput();
        }

        if (rainStarted)
        {
            _world.Emit(new AnnouncementEvent("It is raining. Solar panels stopped working."));
        }

        if (rainStopped)
        {
            _world.Emit(new AnnouncementEvent("The rain stopped. Solar panels work again."));
        }
    }

    private void ReportOutput() => _world.Emit(new PowerOutputEvent(this, Output));
}
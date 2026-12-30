using Godot;
using System;
using System.Diagnostics;
using Luminology.Game.Climate;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Game.Defense;
using Luminology.Game.Events;
using Luminology.Game.Movement;
using Luminology.Game.Power;
using Luminology.View;

namespace Luminology;

// The clock. It runs every tick, one at a time, even during a Skip, so every speed produces
// the same world. A slow CPU only makes the sim run behind real time.
public partial class Root : Node
{
    private const double StepSeconds = 1.0 / World.TicksPerSecond;

    // TimeSpan ticks in one sim tick. 10,000,000 / 64 is exactly 156,250, so Skip divides
    // without rounding.
    private const long TimeSpanTicksPerSimTick =
        TimeSpan.TicksPerSecond / World.TicksPerSecond;

    // Real milliseconds per frame the sim may use before the renderer gets the thread back.
    // TODO: The sim shares the main thread, so a skip uses at most this much per frame.
    // Move World.Step() to a worker thread if skip speed matters more than this.
    [Export] public double TickBudgetMs { get; set; } = 8.0;

    // Real seconds of lag the sim will catch up on. Lag beyond this is dropped,
    // otherwise a laptop that slept overnight fast-forwards for hours on wake.
    [Export] public double MaxBacklogSeconds { get; set; } = 5.0;

    // How many walkers the Horde spawns. 0 turns it off.
    [Export] public int HordeSize { get; set; } = 100_000;

    public World World { get; } = new() { Seed = 1 };
    public double TimeScale { get; private set; } = 1.0;
    public bool Paused { get; set; }

    // Ticks that a Skip still has to run. Normal time stops until this reaches zero.
    public ulong SkipTicksLeft { get; private set; }

    // True when the CPU cannot keep up with TimeScale.
    public bool IsBehind => _accumulator >= StepSeconds;

    // 0..1 between the previous and current tick, for render interpolation.
    public double Alpha => Math.Min(_accumulator / StepSeconds, 1.0);

    // World time in sim seconds, smoothed between ticks. World visuals use this instead
    // of delta, so they follow speed, pauses, skips and catch-up.
    public double SimSeconds => (World.Tick + Alpha) / World.TicksPerSecond;

    // Real milliseconds that the sim used in the last frame.
    public double SimMilliseconds { get; private set; }

    private double _accumulator;
    private long _frameStart;

    private bool HasFrameBudget =>
        Stopwatch.GetElapsedTime(_frameStart).TotalMilliseconds < TickBudgetMs;

    public override void _Ready()
    {
        // Godot caps delta at this many physics steps, which hides longer stalls.
        // As in, if the game stalled/choked for over some Godot-defined time, Godot
        // won't give you a perfectly accurate delta, it will give you a capped delta.
        //
        // This is bad for us because we want to simulate the exact amount of time that
        // has passed, even if it's a lot.
        //
        // To adjust as best as possible, we set Godot's cap to the same as our own max backlog.
        // This way, if the game stalls for a long time, we will still simulate the correct amount of time.
        var maxSteps = MaxBacklogSeconds * Engine.PhysicsTicksPerSecond;
        Engine.MaxPhysicsStepsPerFrame = (int)Math.Ceiling(maxSteps);

        World.Listen<AnnouncementEvent>(this, OnAnnouncement);

        // First, so the view hears every thing that joins.
        AddChild(new WorldView { Root = this });

        // A starter world until there is a build menu. Systems and things can join in any
        // order, because sticky events, like the sky and the grid's ready call, also reach
        // whoever listens later.
        World.Add(new PowerGrid());
        World.Add(new Weather());
        World.Add(new Generator { Tile = new Tile(0, 0, 4), Output = Rate.PerSecond(1000) });
        World.Add(new SolarPanel { Tile = new Tile(0, 0, -4), PeakOutput = Rate.PerSecond(300) });
        World.Add(new LaserTower { Tile = new Tile(0, 0, 0) });
        World.Add(new PressurePlate { Tile = new Tile(-12, 0, 0) });
        World.Add(new Walker
        {
            Position = Point.FloorCenterOf(new Tile(-30, 0, 0)),
            Destination = Point.FloorCenterOf(new Tile(30, 0, 0)),
        });

        // A crowd east of the plate, around the tower, so the tower always has a target.
        World.Add(new Horde { Count = HordeSize, Center = new Tile(156, 0, 0), Radius = 160 });
    }

    public override void _Process(double delta)
    {
        _frameStart = Stopwatch.GetTimestamp();
        Advance(delta);
        SimMilliseconds = Stopwatch.GetElapsedTime(_frameStart).TotalMilliseconds;
    }

    private void Advance(double delta)
    {
        // Drain the skip queue before normal time, then
        // return to avoid additional ticking past what is desired.
        if (SkipTicksLeft > 0)
        {
            RunSkip();
            return;
        }

        if (!Paused)
        {
            _accumulator += delta * TimeScale;
        }

        // Never cap below one step, or very slow speeds would never tick.
        var maxBacklog = Math.Max(MaxBacklogSeconds * TimeScale, StepSeconds);
        _accumulator = Math.Min(_accumulator, maxBacklog);

        // Run the ticks that are due until the frame budget runs out. The rest wait for the
        // next frame, so frames stay smooth while the sim catches up.
        while (_accumulator >= StepSeconds && HasFrameBudget)
        {
            World.Step();
            _accumulator -= StepSeconds;
        }
    }

    // Runs this much sim time as fast as the CPU allows, spread over frames.
    public void Skip(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(duration.Ticks);

        SkipTicksLeft += (ulong)(duration.Ticks / TimeSpanTicksPerSimTick);
    }

    public void SetSpeed(double multiplier) => TimeScale = Math.Max(0.0, multiplier);

    // TODO: Prints to the console. Group repeated messages here once there is a real UI,
    // because a hundred panels send a hundred copies of the same notice.
    private static void OnAnnouncement(AnnouncementEvent e) => GD.Print(e.Text);

    private void RunSkip()
    {
        while (SkipTicksLeft > 0 && HasFrameBudget)
        {
            World.Step();
            SkipTicksLeft--;
        }
    }
}
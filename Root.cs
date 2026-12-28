using Godot;
using System;
using System.Diagnostics;
using Luminology.Climate;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Defense;
using Luminology.Events;
using Luminology.Movement;
using Luminology.Power;

namespace Luminology;

// The clock. It never skips or merges ticks, so every speed produces the same world.
// A slow CPU only makes the sim run behind real time.
public partial class Root : Node
{
    private const double StepSeconds = 1.0 / WorldClock.TicksPerSecond;

    // Real milliseconds per frame the sim may use before the renderer gets the thread back.
    // ponytail: the sim shares the main thread, so a skip uses at most this much per frame.
    // Move World.Step() to a worker thread if skip speed matters more than this.
    [Export] public double TickBudgetMs { get; set; } = 8.0;

    // Real seconds of lag the sim will catch up on. Lag beyond this is dropped,
    // otherwise a laptop that slept overnight fast-forwards for hours on wake.
    [Export] public double MaxBacklogSeconds { get; set; } = 5.0;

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
    public double SimSeconds => (World.Tick + Alpha) / WorldClock.TicksPerSecond;

    private double _accumulator;
    private long _frameStart;

    private bool HasFrameBudget =>
        Stopwatch.GetElapsedTime(_frameStart).TotalMilliseconds < TickBudgetMs;

    public override void _Ready()
    {
        // Godot caps delta at this many physics steps, which hides longer stalls.
        // As in, if the game stalled/choked for over some Godot-defined time,
        //
        // Godot won't give you a perfectly accurate delta, it will give you a capped delta.
        // This is bad for us because we want to simulate the exact amount of time that
        // has passed, even if it's a lot.
        //
        // To adjust as best as possible, we set Godot's cap to the same as our own max backlog.
        // This way, if the game stalls for a long time, we will still simulate the correct amount of time.
        var maxSteps = MaxBacklogSeconds * Engine.PhysicsTicksPerSecond;
        Engine.MaxPhysicsStepsPerFrame = (int)Math.Ceiling(maxSteps);

        World.Listen<AnnouncementEvent>(this, announcement => Show(announcement.Text));

        // A starter world until there is a build menu. Systems and things can join in any
        // order, because sticky events, like the sky and the grid's ready call, also reach
        // whoever listens later.
        World.Add(new PowerGrid());
        World.Add(new Weather());
        World.Add(new Generator { Output = Rate.PerSecond(1000) });
        World.Add(new SolarPanel { PeakOutput = Rate.PerSecond(300) });
        World.Add(new LaserTower { Position = new Tile(0, 0) });
        World.Add(new PressurePlate { Position = new Tile(-12, 0) });
        World.Add(new Walker { Start = new Tile(-30, 0), Destination = new Tile(30, 0) });
    }

    public override void _Process(double delta)
    {
        _frameStart = Stopwatch.GetTimestamp();

        // Drain the skip queue before normal time, then
        // return to avoid additional ticking past what is desired.
        if (SkipTicksLeft > 0)
        {
            RunSkip();
            return;
        }

        // If the game is not paused, we accumulate real time scaled by TimeScale.
        // If the game is paused, we do not accumulate time.
        if (!Paused)
        {
            _accumulator += delta * TimeScale;
        }

        // Never cap below one step, or very slow speeds would never tick.
        var maxBacklog = Math.Max(MaxBacklogSeconds * TimeScale, StepSeconds);
        _accumulator = Math.Min(_accumulator, maxBacklog);

        // If we accumulated more than one tick over budget, we try to simulate as many ticks
        // as needed to catch up, but we stop if we run out of frame budget. This keeps the sim from
        // running too far behind, which would make the game feel unresponsive.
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

        Int128 durationTicks = duration.Ticks;
        var simTicks = durationTicks * WorldClock.TicksPerSecond / TimeSpan.TicksPerSecond;

        // On the next _Process, RunSkip() will run this many ticks as fast as the CPU allows
        // under the frame budget. The sim will pause normal time until this reaches zero.
        SkipTicksLeft += (ulong)simTicks;
    }

    public void SetSpeed(double multiplier) => TimeScale = Math.Max(0.0, multiplier);

    // ponytail: prints to the console. Group repeated messages here once there is a real UI,
    // because a hundred panels send a hundred copies of the same notice.
    private static void Show(string announcement) => GD.Print(announcement);

    private void RunSkip()
    {
        while (SkipTicksLeft > 0 && HasFrameBudget)
        {
            World.Step();
            SkipTicksLeft--;
        }
    }
}
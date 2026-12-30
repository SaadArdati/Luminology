using System;
using System.Collections.Generic;
using Godot;
using Luminology.Core;
using Luminology.Core.Things;
using Luminology.Game.Events;
using Luminology.View.Beams;

namespace Luminology.View;

// Draws the World. It listens for the things that join and leave, and draws each kind of thing
// in one batch. It only reads the sim, so the sim runs the same with or without it.
//
// - World objects never move, so their batches go to the GPU only when one joins or leaves.
// - Mobs go to the GPU once after every tick, with where each one was a tick before. The mob
//   shader draws each one between the two, so they move smoothly at any frame rate.
// - Beams come from LaserFiredEvent, and fade in sim time.
//
// TODO: A change to the Geometry or Material of a world object does not show until it leaves
// and joins again.
public partial class WorldView : Node3D
{
    // Every mob is an enemy for now, so they all wear the enemy red.
    private static readonly Color EnemyRed = new(0.72f, 0.2f, 0.16f);

    private readonly Dictionary<Type, Batch<Mob>> _mobs = [];
    private readonly Dictionary<Type, Batch<WorldObject>> _worldObjects = [];
    private Shader _mobShader = null!;
    private BeamRenderer _beams = null!;
    private RtsControls _controls = null!;
    private Label _hud = null!;
    private ulong _drawnTick = ulong.MaxValue;

    // The Root whose World this view draws. Set it before AddChild.
    public Root Root { get; set; } = null!;

    internal IEnumerable<Mob> Mobs => ItemsOf(_mobs);

    internal IEnumerable<WorldObject> WorldObjects => ItemsOf(_worldObjects);

    public override void _Ready()
    {
        var stage = new Stage();
        AddChild(stage);
        _mobShader = GD.Load<Shader>("res://View/mob.gdshader");

        _beams = new BeamRenderer();
        AddChild(_beams);

        var builder = new Builder { View = this, Camera = stage.Camera };
        AddChild(builder);
        _controls = new RtsControls { View = this, Camera = stage.Camera, Builder = builder };
        AddChild(_controls);

        _hud = new Label { Position = new Vector2(12, 8) };
        var layer = new CanvasLayer();
        layer.AddChild(_hud);
        AddChild(layer);

        var world = Root.World;
        world.Listen<WorldObjectAddedEvent>(this, e => BatchOf(e.WorldObject).Add(e.WorldObject));
        world.Listen<WorldObjectRemovedEvent>(this, OnWorldObjectRemoved);
        world.Listen<MobAddedEvent>(this, e => BatchOf(e.Mob).Add(e.Mob));
        world.Listen<MobRemovedEvent>(this, e => BatchOf(e.Mob).Remove(e.Mob));
        world.Listen<LaserFiredEvent>(this, OnLaserFired);
    }

    // Root is the parent, so it steps the sim before this runs, and every frame shows the
    // latest tick.
    public override void _Process(double delta)
    {
        RenderingServer.GlobalShaderParameterSet("sim_alpha", (float)Root.Alpha);
        var tick = Root.World.Tick;
        var moved = tick != _drawnTick;
        _drawnTick = tick;

        var worldObjectCount = 0;
        foreach (var batch in _worldObjects.Values)
        {
            batch.Draw(moved: false);
            worldObjectCount += batch.Count;
        }

        var mobCount = 0;
        foreach (var batch in _mobs.Values)
        {
            batch.Draw(moved);
            mobCount += batch.Count;
        }

        _beams.Update(Root.SimSeconds);
        _hud.Text =
            $"{Engine.GetFramesPerSecond()} FPS    tick {tick} ({Root.SimSeconds:F1} s)    " +
            $"sim {Root.SimMilliseconds:F1} ms per frame{(Root.IsBehind ? "    BEHIND" : "")}\n" +
            $"{mobCount:N0} mobs    {_controls.PickedCount:N0} picked    " +
            $"{worldObjectCount} world objects\n" +
            "Swipe two fingers, WASD, the arrows or the screen edge to scroll. " +
            "Pinch or the wheel zooms. Middle drag pans.\n" +
            "Left click or drag picks, and Shift adds. Right click sends the picked walkers. " +
            "Delete removes the picked building.";
    }

    // A material for things that move between ticks, drawn by the mob shader.
    internal ShaderMaterial MovingMaterial(Color tint, float glow)
    {
        var material = new ShaderMaterial { Shader = _mobShader };
        material.SetShaderParameter("tint", tint);
        material.SetShaderParameter("team_color", EnemyRed);
        material.SetShaderParameter("glow", glow);
        return material;
    }

    // A point packed into a Color, for INSTANCE_CUSTOM.
    internal static Color Packed(Vector3 point) => new(point.X, point.Y, point.Z, 0);

    private void OnWorldObjectRemoved(WorldObjectRemovedEvent e)
    {
        if (_worldObjects.TryGetValue(e.WorldObject.GetType(), out var batch))
        {
            batch.Remove(e.WorldObject);
        }
    }

    private void OnLaserFired(LaserFiredEvent e)
    {
        var points = new List<Vector3>(e.Beam.Points.Count);
        foreach (var point in e.Beam.Points)
        {
            points.Add(Looks.ToGodot(point));
        }

        _beams.Add(points, Root.SimSeconds);
    }

    private Batch<WorldObject> BatchOf(WorldObject worldObject)
    {
        var kind = worldObject.GetType();
        if (!_worldObjects.TryGetValue(kind, out var batch))
        {
            batch = new Batch<WorldObject>(this, Looks.MeshOf(worldObject), Looks.PlaceOf);
            _worldObjects[kind] = batch;
        }

        return batch;
    }

    // One batch for each kind of mob, made the first time one joins. A model stands on the
    // feet. A kind without a model is a unit cube, stretched to the mob and lifted by half its
    // height.
    private Batch<Mob> BatchOf(Mob mob)
    {
        var kind = mob.GetType();
        if (_mobs.TryGetValue(kind, out var batch))
        {
            return batch;
        }

        var model = Looks.ModelOf(kind);
        Vector3 Lift(Mob m) => model is null ? Vector3.Up * Looks.ToGodot(m.Size).Y / 2 : default;
        Basis Stretch(Mob m) =>
            model is null ? Basis.FromScale(Looks.ToGodot(m.Size)) : Looks.FacingOf(m.Heading);

        batch = new Batch<Mob>(
            this,
            model ?? new BoxMesh(),
            m => new Transform3D(Stretch(m), Looks.ToGodot(m.Position) + Lift(m)),
            custom: m => Packed(Looks.ToGodot(m.PreviousPosition) + Lift(m)),
            material: MovingMaterial(model is null ? EnemyRed : Colors.White, glow: 0));
        _mobs[kind] = batch;
        return batch;
    }

    private static IEnumerable<T> ItemsOf<T>(Dictionary<Type, Batch<T>> batches) where T : class
    {
        foreach (var batch in batches.Values)
        {
            foreach (var item in batch.Items)
            {
                yield return item;
            }
        }
    }
}

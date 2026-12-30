using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Luminology.View.Beams;

// Draws short-lived laser beams. Every segment of every beam is one instance of a single
// MultiMesh, so thousands of segments cost one draw call. The shader does the look.
// Points are in this node's local space. Keep the node at the origin to use world points.
// Nothing shows until the owner calls Update, which it must do every frame.
public partial class BeamRenderer : Node3D
{
    // Floats per instance: 12 for the transform and 4 for the custom data.
    private const int Stride = 16;
    private const int FirstFlag = 1;
    private const int LastFlag = 2;

    // TODO: The shader reads these three in _Ready only. Changes after that do nothing.
    // TODO: All beams share one color. A color per beam needs MultiMesh.UseColors, which
    // adds 4 floats per instance and COLOR in the shader.
    [Export] public Color Color { get; set; } = new(1.0f, 0.15f, 0.06f);
    [Export] public float Width { get; set; } = 1.0f;
    [Export] public float Lifetime { get; set; } = 0.35f;

    private readonly List<Segment> _segments = [];

    private readonly MultiMesh _multiMesh = new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
        UseCustomData = true,
        // The shader places every vertex, so the mesh bounds mean nothing. A huge box keeps
        // the beams from being culled.
        CustomAabb = new Aabb(-Vector3.One * 1e5f, Vector3.One * 2e5f),
    };

    private float[] _buffer = [];
    private float _seed;

    public override void _Ready()
    {
        var material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://View/Beams/beam.gdshader"),
        };
        material.SetShaderParameter("color", Color);
        material.SetShaderParameter("width", Width);
        material.SetShaderParameter("lifetime", Lifetime);

        _multiMesh.Mesh = new QuadMesh { Material = material };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _multiMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    // Adds one beam. Each pair of neighboring points is one straight segment.
    // now is sim time in seconds.
    public void Add(IReadOnlyList<Vector3> points, double now)
    {
        // Golden ratio steps spread the seeds evenly, so beams near each other flicker apart.
        _seed = (_seed + 0.618034f) % 1.0f;

        var last = points.Count - 2;
        var distance = 0.0f;
        for (var i = 0; i <= last; i++)
        {
            var flags = (i == 0 ? FirstFlag : 0) | (i == last ? LastFlag : 0);
            _segments.Add(new Segment(points[i], points[i + 1], now, distance, _seed, flags));
            distance += points[i].DistanceTo(points[i + 1]);
        }
    }

    // Called by the owner every frame with sim time in seconds. Fades beams and drops the
    // expired ones. Ages come from sim time, not from Godot's delta, so pause and speed-up
    // work.
    public void Update(double now)
    {
        EnsureCapacity(_segments.Count);

        // Keep the live segments at the front of the list, in place, and write each one
        // into the buffer on the way.
        var segments = CollectionsMarshal.AsSpan(_segments);
        var live = 0;
        for (var i = 0; i < segments.Length; i++)
        {
            var age = now - segments[i].Born;
            if (age < 0.0 || age >= Lifetime)
            {
                continue;
            }

            segments[live] = segments[i];
            segments[live].Write(_buffer.AsSpan(live * Stride, Stride), (float)age);
            live++;
        }

        _segments.RemoveRange(live, _segments.Count - live);

        if (live > 0)
        {
            RenderingServer.MultimeshSetBuffer(_multiMesh.GetRid(), _buffer);
        }

        _multiMesh.VisibleInstanceCount = live;
    }

    // Doubles the MultiMesh until it fits. Spare instances stay hidden.
    private void EnsureCapacity(int count)
    {
        var capacity = Math.Max(_buffer.Length / Stride, 64);
        while (capacity < count)
        {
            capacity *= 2;
        }

        if (capacity * Stride != _buffer.Length)
        {
            _multiMesh.InstanceCount = capacity;
            _buffer = new float[capacity * Stride];
        }
    }

    private readonly record struct Segment(
        Vector3 Start,
        Vector3 End,
        double Born,
        float Distance,
        float Seed,
        int Flags)
    {
        // The buffer stores the transform as three rows of a 3x4 matrix. The X column
        // holds the segment vector and the last column holds the start point. The shader
        // reads both back through MODELVIEW_MATRIX. The other cells stay zero.
        public void Write(Span<float> instance, float age)
        {
            var axis = End - Start;
            instance[0] = axis.X;
            instance[3] = Start.X;
            instance[4] = axis.Y;
            instance[7] = Start.Y;
            instance[8] = axis.Z;
            instance[11] = Start.Z;
            instance[12] = age;
            instance[13] = Distance;
            instance[14] = Seed;
            instance[15] = Flags;
        }
    }
}

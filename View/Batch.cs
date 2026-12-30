using System;
using System.Collections.Generic;
using Godot;

namespace Luminology.View;

// Draws many things that share one mesh, in one draw call, through a MultiMesh. Each thing has
// a slot in the MultiMesh. Removing a thing moves the last thing into its slot, so the slots
// stay packed and the draw never skips over holes.
//
// The buffer holds 12 floats for each transform, 4 more for each color, and 4 more for each
// custom value. Draw writes the whole buffer and sends it to the GPU in one call. That is the
// fast way to move 100,000 things every tick.
internal sealed class Batch<T> where T : class
{
    private const int TransformFloats = 12;
    private const int ColorFloats = 4;
    private const int CustomFloats = 4;

    private readonly MultiMesh _multiMesh;
    private readonly Func<T, Transform3D> _place;
    private readonly Func<T, Color>? _color;
    private readonly Func<T, Color>? _custom;
    private readonly int _stride;
    private readonly List<T> _items = [];
    private readonly Dictionary<T, int> _slots = [];
    private float[] _buffer = [];
    private bool _changed;

    // Custom is any 4 numbers a shader reads as INSTANCE_CUSTOM. Godot passes them as a Color.
    // Material, when given, replaces the materials of every surface of the mesh.
    public Batch(
        Node3D parent,
        Mesh mesh,
        Func<T, Transform3D> place,
        Func<T, Color>? color = null,
        Func<T, Color>? custom = null,
        Material? material = null)
    {
        _place = place;
        _color = color;
        _custom = custom;
        _stride = TransformFloats
            + (color is null ? 0 : ColorFloats)
            + (custom is null ? 0 : CustomFloats);
        _multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = color is not null,
            UseCustomData = custom is not null,
            Mesh = mesh,

            // A fixed box that holds the whole world, so Godot never measures 100,000
            // transforms to cull the batch.
            CustomAabb = new Aabb(new Vector3(-50_000, -50_000, -50_000), Vector3.One * 100_000),
        };
        parent.AddChild(new MultiMeshInstance3D
        {
            Multimesh = _multiMesh,
            MaterialOverride = material,
        });
    }

    public int Count => _items.Count;

    public IReadOnlyList<T> Items => _items;

    public bool Contains(T item) => _slots.ContainsKey(item);

    public void Add(T item)
    {
        _slots[item] = _items.Count;
        _items.Add(item);
        _changed = true;
    }

    public void Remove(T item)
    {
        if (!_slots.Remove(item, out var slot))
        {
            return;
        }

        var last = _items[^1];
        _items.RemoveAt(_items.Count - 1);
        if (slot < _items.Count)
        {
            _items[slot] = last;
            _slots[last] = slot;
        }

        _changed = true;
    }

    public void Clear()
    {
        _items.Clear();
        _slots.Clear();
        _changed = true;
    }

    // Sends every slot to the GPU, if a thing joined or left, or if moved is true.
    public void Draw(bool moved)
    {
        if (!_changed && !moved)
        {
            return;
        }

        _changed = false;
        MakeRoom();
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var at = i * _stride;
            Write(at, _place(item));
            at += TransformFloats;
            if (_color is not null)
            {
                Write(at, _color(item));
                at += ColorFloats;
            }

            if (_custom is not null)
            {
                Write(at, _custom(item));
            }
        }

        var rid = _multiMesh.GetRid();
        RenderingServer.MultimeshSetBuffer(rid, _buffer);
        RenderingServer.MultimeshSetVisibleInstances(rid, _items.Count);
    }

    // Grows the MultiMesh with a quarter to spare, so a growing crowd does not grow it every
    // frame. Godot takes only a buffer of the full size, spare slots included, and never an
    // empty one. So even an empty batch gets some room.
    private void MakeRoom()
    {
        if (_multiMesh.InstanceCount > 0 && _multiMesh.InstanceCount >= _items.Count)
        {
            return;
        }

        var size = Math.Max(64, _items.Count + _items.Count / 4);
        _multiMesh.InstanceCount = size;
        Array.Resize(ref _buffer, size * _stride);
    }

    private void Write(int at, Color value)
    {
        _buffer[at] = value.R;
        _buffer[at + 1] = value.G;
        _buffer[at + 2] = value.B;
        _buffer[at + 3] = value.A;
    }

    // The order that Godot reads a transform in. It is the 3 rows of the basis. Each row ends
    // with the part of the origin on that axis.
    private void Write(int at, Transform3D transform)
    {
        var basis = transform.Basis;
        var origin = transform.Origin;
        _buffer[at] = basis.X.X;
        _buffer[at + 1] = basis.Y.X;
        _buffer[at + 2] = basis.Z.X;
        _buffer[at + 3] = origin.X;
        _buffer[at + 4] = basis.X.Y;
        _buffer[at + 5] = basis.Y.Y;
        _buffer[at + 6] = basis.Z.Y;
        _buffer[at + 7] = origin.Y;
        _buffer[at + 8] = basis.X.Z;
        _buffer[at + 9] = basis.Y.Z;
        _buffer[at + 10] = basis.Z.Z;
        _buffer[at + 11] = origin.Z;
    }
}

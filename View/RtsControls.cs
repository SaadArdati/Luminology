using System;
using System.Linq;
using Godot;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Game.Defense;
using Luminology.Game.Movement;

namespace Luminology.View;

// Classic real-time strategy controls.
//
// - A left click on a building picks it. A panel shows what it is, with a button to remove
//   it. Delete or Backspace removes it too.
// - A left click on a mob picks it, and a left drag picks every mob inside the box. Shift
//   adds to the pick.
// - A right click on the floor sends every picked walker there, in a square. They share one
//   flow field, so they walk around walls.
//
// TODO: An order changes the sim between two ticks, straight from the input. That is fine for
// one player. A replay or a network game needs each order kept with the tick it belongs to.
public partial class RtsControls : Node
{
    // A drag shorter than this is a click.
    private const float ClickPixels = 6;

    // A click picks the nearest mob this close to the mouse.
    private const float PickPixels = 16;

    // How far an order's flow field reaches, at most. A walker further out heads straight
    // for its place until it gets inside.
    private const int MaxFieldRadius = 96;

    private static readonly Color Green = new(0.3f, 1f, 0.35f);

    private Batch<Mob> _rings = null!;
    private Panel _box = null!;
    private MeshInstance3D _marker = null!;
    private PanelContainer _info = null!;
    private Label _infoText = null!;
    private WorldObject? _building;
    private Vector2? _dragStart;
    private ulong _drawnTick = ulong.MaxValue;

    // Set these before AddChild.
    public WorldView View { get; set; } = null!;

    public RtsCamera Camera { get; set; } = null!;

    public Builder Builder { get; set; } = null!;

    public int PickedCount => _rings.Count;

    private World World => View.Root.World;

    public override void _Ready()
    {
        // A flat green ring at the feet of each picked mob. It moves between ticks like the
        // mob does.
        var ring = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.5f };
        _rings = new Batch<Mob>(
            View,
            ring,
            RingPlace,
            custom: m => WorldView.Packed(Feet(m.PreviousPosition)),
            material: View.MovingMaterial(Green, glow: 2));

        // A bigger ring around the picked building.
        _marker = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.7f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = Green,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        View.AddChild(_marker);

        var layer = new CanvasLayer();
        AddChild(layer);
        _box = SelectionBox();
        layer.AddChild(_box);
        _info = InfoPanel(out _infoText);
        var dock = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        dock.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
        dock.GrowVertical = Control.GrowDirection.Begin;
        dock.AddThemeConstantOverride("margin_left", 18);
        dock.AddThemeConstantOverride("margin_bottom", 18);
        dock.AddChild(_info);
        layer.AddChild(dock);

        World.Listen<MobRemovedEvent>(this, e => _rings.Remove(e.Mob));
        World.Listen<WorldObjectRemovedEvent>(this, e =>
        {
            if (e.WorldObject == _building)
            {
                PickBuilding(null);
            }
        });
    }

    public override void _Process(double delta)
    {
        var tick = World.Tick;
        _rings.Draw(moved: tick != _drawnTick);
        _drawnTick = tick;
        if (_building is not null)
        {
            _infoText.Text = Describe(_building);
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (Builder.IsPlacing)
        {
            return;
        }

        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _dragStart = press.Position;
                break;
            case InputEventMouseMotion motion when _dragStart is { } start:
                var rect = new Rect2(start, Vector2.Zero).Expand(motion.Position);
                _box.Position = rect.Position;
                _box.Size = rect.Size;
                _box.Visible = rect.Size.Length() >= ClickPixels;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release
                when _dragStart is { } from:
                _dragStart = null;
                _box.Visible = false;
                Pick(from, release.Position, Input.IsKeyPressed(Key.Shift));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } order:
                Order(order.Position);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Delete or Key.Backspace }:
                RemoveBuilding();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                _rings.Clear();
                PickBuilding(null);
                break;
        }
    }

    // A click picks the building under the mouse, or else the nearest mob. A drag picks every
    // mob in the box.
    private void Pick(Vector2 from, Vector2 to, bool add)
    {
        var box = new Rect2(from, Vector2.Zero).Expand(to);
        var isClick = box.Size.Length() < ClickPixels;
        if (isClick && BuildingAt(to) is { } building)
        {
            _rings.Clear();
            PickBuilding(building);
            return;
        }

        PickBuilding(null);
        if (!add)
        {
            _rings.Clear();
        }

        var toCamera = Camera.GlobalTransform.AffineInverse();
        var screen = Camera.GetViewport().GetVisibleRect().Size;
        Mob? nearest = null;
        var nearestDistance = PickPixels;
        foreach (var mob in View.Mobs)
        {
            var at = Camera.ToScreen(MiddleOf(mob), toCamera, screen);
            if (!isClick)
            {
                if (box.HasPoint(at) && !_rings.Contains(mob))
                {
                    _rings.Add(mob);
                }

                continue;
            }

            var distance = at.DistanceTo(to);
            if (distance < nearestDistance)
            {
                nearest = mob;
                nearestDistance = distance;
            }
        }

        if (nearest is not null && !_rings.Contains(nearest))
        {
            _rings.Add(nearest);
        }
    }

    // The nearest building that the ray under the mouse goes through, by its box.
    private WorldObject? BuildingAt(Vector2 mouse)
    {
        var origin = Camera.ProjectRayOrigin(mouse);
        var direction = Camera.ProjectRayNormal(mouse);
        WorldObject? nearest = null;
        var nearestTime = float.MaxValue;
        foreach (var worldObject in View.WorldObjects)
        {
            var (low, high) = BoundsOf(worldObject);
            if (EntryTime(origin, direction, low, high) is { } time && time < nearestTime)
            {
                nearest = worldObject;
                nearestTime = time;
            }
        }

        return nearest;
    }

    private void PickBuilding(WorldObject? building)
    {
        _building = building;
        _info.Visible = building is not null;
        _marker.Visible = building is not null;
        if (building is not null)
        {
            var corner = Looks.ToGodot(Point.CornerOf(building.Tile));
            _marker.Position = corner + new Vector3(0.5f, 0.03f, 0.5f);
            _infoText.Text = Describe(building);
        }
    }

    private void RemoveBuilding()
    {
        if (_building is not null)
        {
            World.Remove(_building);
        }
    }

    // Sends every picked walker to the floor under the mouse, in a square one tile apart. One
    // flow field, big enough to reach the furthest walker, takes them all around walls.
    private void Order(Vector2 screenPoint)
    {
        if (_rings.Count == 0 || Camera.FloorAt(screenPoint) is not { } floor)
        {
            return;
        }

        var center = ToPoint(floor);
        var goal = center.Tile;
        var furthest = _rings.Items.Max(m => Math.Max(
            Math.Abs(m.Tile.X - goal.X), Math.Abs(m.Tile.Z - goal.Z)));
        var field = new FlowField(World, goal, Math.Clamp(furthest + 4, 8, MaxFieldRadius));

        var side = (int)Math.Ceiling(Math.Sqrt(_rings.Count));
        for (var i = 0; i < _rings.Count; i++)
        {
            if (_rings.Items[i] is not Walker walker)
            {
                continue;
            }

            var column = i % side - side / 2;
            var row = i / side - side / 2;
            var place = new Point(
                center.X + column * Point.PerTile, center.Y, center.Z + row * Point.PerTile);
            walker.WalkTo(place, field);
        }
    }

    private static string Describe(WorldObject building)
    {
        var text = $"{Looks.NameOf(building.GetType())}\nTile {building.Tile}";
        if (building.Turning != Turning.None)
        {
            text += $"\nFacing {Mathf.RadToDeg(Looks.YawOf(building.Facing)):0.#}°";
        }

        if (building is LaserTower tower)
        {
            text += tower.HasPower ? "\nPowered" : "\nNo power. Build a generator.";
        }

        return text;
    }

    // The box of a world object in Godot units. A pane gets its whole tile.
    private static (Vector3 Low, Vector3 High) BoundsOf(WorldObject worldObject)
    {
        var corner = Looks.ToGodot(Point.CornerOf(worldObject.Tile));
        if (worldObject.Geometry is Geometry.Box box)
        {
            return (corner + Looks.ToGodot(box.Min), corner + Looks.ToGodot(box.Max));
        }

        return (corner, corner + Vector3.One);
    }

    // How far along the ray it goes into the box, or null if it misses. The slab method, like
    // Beam.Trace, in floats because this only picks with the mouse.
    private static float? EntryTime(Vector3 origin, Vector3 direction, Vector3 low, Vector3 high)
    {
        var enter = float.MinValue;
        var exit = float.MaxValue;
        for (var axis = 0; axis < 3; axis++)
        {
            if (MathF.Abs(direction[axis]) < 1e-9f)
            {
                if (origin[axis] < low[axis] || origin[axis] > high[axis])
                {
                    return null;
                }

                continue;
            }

            var toLow = (low[axis] - origin[axis]) / direction[axis];
            var toHigh = (high[axis] - origin[axis]) / direction[axis];
            enter = MathF.Max(enter, MathF.Min(toLow, toHigh));
            exit = MathF.Min(exit, MathF.Max(toLow, toHigh));
        }

        return enter <= exit && exit >= 0 ? enter : null;
    }

    private static Vector3 MiddleOf(Mob mob) => Looks.ToGodot(mob.Center);

    private static Vector3 Feet(Point position) => Looks.ToGodot(position) + Vector3.Up * 0.03f;

    // A point on the floor in sim units. The view makes it from floats, but the sim only ever
    // sees the whole numbers.
    private static Point ToPoint(Vector3 floor) => new(
        (long)Math.Round(floor.X * Point.PerTile),
        0,
        (long)Math.Round(floor.Z * Point.PerTile));

    private static Transform3D RingPlace(Mob mob)
    {
        var size = Looks.ToGodot(mob.Size);
        var scale = new Vector3(size.X * 1.8f, 0.4f, size.Z * 1.8f);
        return new Transform3D(Basis.FromScale(scale), Feet(mob.Position));
    }

    private Panel SelectionBox()
    {
        var box = new Panel { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = Green with { A = 0.08f },
            BorderColor = Green,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
        });
        return box;
    }

    // A panel at the bottom left, with the name of the picked building and a Remove button.
    private PanelContainer InfoPanel(out Label text)
    {
        text = new Label();
        var remove = new Button
        {
            Text = "Remove (Delete)",
            FocusMode = Control.FocusModeEnum.None,
        };
        remove.Pressed += RemoveBuilding;
        var column = new VBoxContainer();
        column.AddChild(text);
        column.AddChild(remove);
        var panel = new PanelContainer { Visible = false };
        panel.AddChild(column);
        return panel;
    }
}

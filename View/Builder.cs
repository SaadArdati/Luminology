using System;
using System.Linq;
using Godot;
using Luminology.Core;
using Luminology.Core.Map;
using Luminology.Core.Things;
using Luminology.Game.Defense;
using Luminology.Game.Optics;
using Luminology.Game.Power;

namespace Luminology.View;

// The build bar at the bottom of the screen, and the ghost of the building you place.
//
// Press a button on the bar, or a number key. Then drag onto the map and let go, or click on
// the map. The ghost shows where the building goes. It is green on a free tile and red on a
// tile that holds a building already. Hold Shift to place more than one. A right click or
// Escape stops.
//
// To turn the building, hold the mouse button down on the map and move the mouse around the
// tile. The building faces the mouse, as its Turning allows. A reflector turns freely, most
// buildings turn by quarters, and a wall does not turn. R turns it a quarter.
//
// TODO: Building changes the sim between two ticks, straight from the input. A replay or a
// network game needs each change kept with the tick it belongs to.
public partial class Builder : Node
{
    private static readonly Buildable[] Buildables =
    [
        new(typeof(LaserTower), (tile, facing) => new LaserTower
        {
            Tile = tile,
            Facing = facing,
        }),
        new(typeof(Generator), (tile, facing) => new Generator
        {
            Tile = tile,
            Facing = facing,
            Output = Rate.PerSecond(1000),
        }),
        new(typeof(SolarPanel), (tile, facing) => new SolarPanel
        {
            Tile = tile,
            Facing = facing,
            PeakOutput = Rate.PerSecond(300),
        }),
        new(typeof(Wall), (tile, _) => new Wall { Tile = tile }),
        new(typeof(Reflector), (tile, facing) => new Reflector { Tile = tile, Facing = facing }),
        new(typeof(PressurePlate), (tile, _) => new PressurePlate { Tile = tile }),
    ];

    // Closer to the middle of the tile than this, in tiles, the mouse does not turn the
    // building. There the angle jumps with each small move.
    private const float DeadZone = 0.3f;

    private readonly StandardMaterial3D _free = Ghostly(new Color(0.3f, 1f, 0.4f));
    private readonly StandardMaterial3D _taken = Ghostly(new Color(1f, 0.3f, 0.25f));
    private MeshInstance3D _ghost = null!;
    private Buildable? _placing;
    private Turning _turning = Turning.None;
    private Tile _tile;
    private bool _isFree;

    // The facing that the player picked last, before the snap. It carries over to the next
    // building, so a row of buildings faces one way.
    private Angle _aim;

    // True while the mouse button is down on the map. The tile stays, and the mouse turns the
    // building.
    private bool _isAiming;

    // Set these before AddChild.
    public WorldView View { get; set; } = null!;

    public RtsCamera Camera { get; set; } = null!;

    public bool IsPlacing => _placing is not null;

    public override void _Ready()
    {
        _ghost = new MeshInstance3D
        {
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        View.AddChild(_ghost);

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 6);
        for (var i = 0; i < Buildables.Length; i++)
        {
            var buildable = Buildables[i];
            var button = new Button
            {
                Text = $"{i + 1}  {Looks.NameOf(buildable.Kind)}",
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(96, 0),
                IconAlignment = HorizontalAlignment.Center,
                VerticalIconAlignment = VerticalAlignment.Top,
            };
            if (Looks.ModelOf(buildable.Kind) is { } model)
            {
                var icon = new ModelIcon(model, 56);
                AddChild(icon);
                button.Icon = icon.Texture;
            }

            button.ButtonDown += () => Begin(buildable);
            bar.AddChild(button);
        }

        var panel = new PanelContainer();
        panel.AddChild(bar);
        var dock = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        dock.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        dock.GrowHorizontal = Control.GrowDirection.Both;
        dock.GrowVertical = Control.GrowDirection.Begin;
        dock.AddThemeConstantOverride("margin_bottom", 18);
        dock.AddChild(panel);
        var layer = new CanvasLayer();
        layer.AddChild(dock);
        AddChild(layer);
    }

    // _Input sees every event before the buttons do, so a drag that starts on a button still
    // moves the ghost.
    public override void _Input(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            var number = (int)key.Keycode - (int)Key.Key1;
            if (number >= 0 && number < Buildables.Length)
            {
                Begin(Buildables[number]);
                Hover(GetViewport().GetMousePosition());
                return;
            }
        }

        if (_placing is null)
        {
            return;
        }

        var overBar = GetViewport().GuiGetHoveredControl() is not null;
        switch (input)
        {
            case InputEventMouseMotion motion when _isAiming:
                Aim(motion.Position);
                break;
            case InputEventMouseMotion motion:
                Hover(motion.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press
                when !overBar:
                Hover(press.Position);
                _isAiming = _ghost.Visible && _turning != Turning.None;
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release:
            {
                var wasAiming = _isAiming;
                _isAiming = false;
                if (overBar)
                {
                    break;
                }

                // A drag from the bar, or a building that does not turn, goes to the tile
                // under the mouse when it lets go.
                if (!wasAiming)
                {
                    Hover(release.Position);
                }

                Place(keepGoing: Input.IsKeyPressed(Key.Shift));
                GetViewport().SetInputAsHandled();
                break;
            }
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }:
            case InputEventKey { Pressed: true, Keycode: Key.Escape }:
                Stop();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.R }:
                _aim = new Angle((_aim.Steps + Angle.PerTurn / 4) & (Angle.PerTurn - 1));
                if (_isAiming)
                {
                    ShowGhost();
                }
                else
                {
                    Hover(GetViewport().GetMousePosition());
                }

                GetViewport().SetInputAsHandled();
                break;
        }
    }

    private Angle Facing => _turning.Snap(_aim);

    private void Begin(Buildable buildable)
    {
        var sample = buildable.Make(default, default);
        _placing = buildable;
        _turning = sample.Turning;
        _isAiming = false;
        _ghost.Mesh = Looks.MeshOf(sample);
        _ghost.Visible = false;
    }

    private void Stop()
    {
        _placing = null;
        _isAiming = false;
        _ghost.Visible = false;
    }

    // Moves the ghost to the free tile under the mouse, on the floor at Y 0.
    private void Hover(Vector2 mouse)
    {
        if (_placing is null || Camera.FloorAt(mouse) is not { } floor)
        {
            _ghost.Visible = false;
            return;
        }

        _tile = new Tile((int)MathF.Floor(floor.X), 0, (int)MathF.Floor(floor.Z));
        ShowGhost();
    }

    // Turns the building on its tile to face the mouse. The yaw that faces a way is
    // atan2(-x, -z), because yaw 0 faces -Z and a quarter turn faces -X.
    private void Aim(Vector2 mouse)
    {
        if (Camera.FloorAt(mouse) is not { } floor)
        {
            return;
        }

        var x = floor.X - (_tile.X + 0.5f);
        var z = floor.Z - (_tile.Z + 0.5f);
        if (x * x + z * z > DeadZone * DeadZone)
        {
            _aim = Looks.AngleOf(MathF.Atan2(-x, -z));
            ShowGhost();
        }
    }

    private void ShowGhost()
    {
        if (_placing is null)
        {
            return;
        }

        _isFree = !View.Root.World.WorldObjectsAt(_tile).Any();
        _ghost.Transform = Looks.PlaceOf(_placing.Make(_tile, Facing));
        _ghost.MaterialOverride = _isFree ? _free : _taken;
        _ghost.Visible = true;
    }

    private void Place(bool keepGoing)
    {
        if (_placing is not null && _isFree)
        {
            View.Root.World.Add(_placing.Make(_tile, Facing));
            _isFree = false;
            _ghost.MaterialOverride = _taken;
        }

        if (!keepGoing)
        {
            Stop();
        }
    }

    private static StandardMaterial3D Ghostly(Color color) => new()
    {
        AlbedoColor = color with { A = 0.45f },
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
    };

    // One thing on the bar. Make builds it on a tile, with a facing that its Turning allows.
    private sealed record Buildable(Type Kind, Func<Tile, Angle, WorldObject> Make);
}

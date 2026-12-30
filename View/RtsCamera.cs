using System;
using Godot;

namespace Luminology.View;

// A classic isometric real-time strategy camera. It looks down at 30 degrees, turned 45
// degrees from the grid, so tiles show as 2:1 diamonds. It never turns. It is orthographic, so
// a tile is the same size anywhere on the screen.
//
// - A two-finger swipe on a trackpad drags the map, and a pinch zooms, like a map app.
// - WASD, the arrow keys, or the mouse at the edge of the window scroll the map.
// - The mouse wheel zooms, and the middle mouse button drags the map.
// - A zoom keeps the floor under the mouse where it is.
//
// It uses real time, not sim time, so it still moves while the sim is paused.
public partial class RtsCamera : Camera3D
{
    private const float Pitch = -30 * MathF.PI / 180;
    private const float Yaw = 45 * MathF.PI / 180;
    private const float EdgeMargin = 12;
    private const float MinZoom = 6;
    private const float MaxZoom = 300;

    // The point on the floor in the middle of the screen.
    private Vector3 _focus;

    // The text of the last trackpad gesture that the camera used. See IsCopy.
    private string? _lastGesture;

    public RtsCamera(Vector3 focus)
    {
        _focus = focus;
    }

    // Godot makes nodes again from a script without arguments, for example after a reload.
    public RtsCamera()
    {
    }

    // The height of the view, in tiles.
    public float Zoom { get; private set; } = 30;

    // How far the camera sits from the focus. It grows with the zoom, so the whole view stays
    // in front of the camera. The shadows of the sun cover this much and a bit more.
    public float Distance => Zoom * 1.5f + 20;

    public override void _Ready()
    {
        Projection = ProjectionType.Orthogonal;
        Rotation = new Vector3(Pitch, Yaw, 0);
        Place();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventGesture gesture && IsCopy(gesture))
        {
            return;
        }

        switch (input)
        {
            // On macOS the delta already follows the natural scrolling setting. Godot also
            // sends the momentum events after the fingers lift, so the map glides to a stop.
            case InputEventPanGesture swipe:
                Pan(PointsToUnits(swipe.Delta) * TilesPerUnit());
                break;

            // The factor is the change since the last pinch event, so the factors multiply.
            case InputEventMagnifyGesture pinch:
                ZoomAround(pinch.Position, Zoom / pinch.Factor);
                break;

            // On macOS a trackpad never sends wheel events, only pan gestures.
            // TODO: A mouse with smooth scrolling sends many small wheel events, and each one
            // zooms a full step. Use wheel.Factor if that feels too fast.
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } wheel:
                ZoomAround(wheel.Position, Zoom / 1.15f);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } wheel:
                ZoomAround(wheel.Position, Zoom * 1.15f);
                break;
            case InputEventMouseMotion motion when Input.IsMouseButtonPressed(MouseButton.Middle):
                Pan(-motion.Relative * TilesPerUnit());
                break;
        }
    }

    public override void _Process(double delta)
    {
        var scroll = Vector2.Zero;
        scroll.X += Pressed(Key.D) + Pressed(Key.Right) - Pressed(Key.A) - Pressed(Key.Left);
        scroll.Y += Pressed(Key.S) + Pressed(Key.Down) - Pressed(Key.W) - Pressed(Key.Up);
        scroll += EdgeScroll();
        if (scroll != Vector2.Zero)
        {
            Pan(scroll.Normalized() * Zoom * 1.2f * (float)delta);
        }
    }

    // Where a point in the world is on the screen, in pixels. It is plain math on the camera,
    // so it can run for 100,000 mobs without a call into the engine for each one.
    public Vector2 ToScreen(Vector3 point, Transform3D toCamera, Vector2 screen)
    {
        var local = toCamera * point;
        var width = Zoom * screen.X / screen.Y;
        return new Vector2(
            (local.X / width + 0.5f) * screen.X,
            (0.5f - local.Y / Zoom) * screen.Y);
    }

    // The point on the floor under a point on the screen, or null if the screen point looks
    // above the horizon.
    public Vector3? FloorAt(Vector2 screenPoint)
    {
        var origin = ProjectRayOrigin(screenPoint);
        var direction = ProjectRayNormal(screenPoint);
        if (direction.Y >= 0)
        {
            return null;
        }

        return origin + direction * (-origin.Y / direction.Y);
    }

    // Moves the view by an amount in screen tiles: X to the right, Y down. A tile up the screen
    // covers more floor than a tile across it, because the camera looks at the floor at a
    // slant.
    private void Pan(Vector2 screenTiles)
    {
        var right = Basis.X with { Y = 0 };
        var down = Basis.Z with { Y = 0 };
        var slant = MathF.Sin(-Pitch);
        _focus += right.Normalized() * screenTiles.X + down.Normalized() * screenTiles.Y / slant;
        Place();
    }

    // Zooms, and keeps the floor under the mouse where it was on the screen.
    private void ZoomAround(Vector2 mouse, float zoom)
    {
        var before = FloorAt(mouse);
        Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        Place();
        if (before is { } from && FloorAt(mouse) is { } to)
        {
            _focus += from - to;
            Place();
        }
    }

    // How many screen tiles one viewport unit covers. Mouse positions and motion use these
    // units. With the canvas_items stretch, they can differ from window pixels.
    private float TilesPerUnit() => Zoom / GetViewport().GetVisibleRect().Size.Y;

    // Turns a trackpad swipe into viewport units. macOS sends a swipe in points, and a native
    // scroll view moves its content by that many points. Godot puts ScreenGetMaxScale window
    // pixels in a point, and the stretch transform turns window pixels into viewport units.
    // The stretch can differ a little between X and Y, so each axis uses its own scale.
    // TODO: Other platforms can send a swipe in other units. Check them before a port.
    private Vector2 PointsToUnits(Vector2 points)
    {
        var pixels = points * DisplayServer.ScreenGetMaxScale();
        return pixels / GetViewport().GetFinalTransform().Scale;
    }

    // Godot 4.8 sends each trackpad gesture to the camera twice in a row. Without this, a
    // swipe pans twice as far, and a pinch zooms by the square of the spread. The copy has
    // the same text as the event before it. After a skipped copy, the next event always
    // counts, even if it is the same as the last one.
    // TODO: Remove this when Godot fixes https://github.com/godotengine/godot/issues/126378.
    // After that fix, this would skip a real event that is the same as the one before it.
    private bool IsCopy(InputEventGesture gesture)
    {
        var text = gesture.AsText();
        var copy = text == _lastGesture;
        _lastGesture = copy ? null : text;
        return copy;
    }

    // Scrolls when the mouse is inside the focused window and near its edge.
    private Vector2 EdgeScroll()
    {
        var mouse = GetViewport().GetMousePosition();
        var size = GetViewport().GetVisibleRect().Size;
        var inside = mouse.X >= 0 && mouse.Y >= 0 && mouse.X < size.X && mouse.Y < size.Y;
        if (!inside || !DisplayServer.WindowIsFocused())
        {
            return Vector2.Zero;
        }

        var scroll = Vector2.Zero;
        scroll.X += mouse.X < EdgeMargin ? -1 : mouse.X >= size.X - EdgeMargin ? 1 : 0;
        scroll.Y += mouse.Y < EdgeMargin ? -1 : mouse.Y >= size.Y - EdgeMargin ? 1 : 0;
        return scroll;
    }

    // Puts the camera up its line of sight to the focus, at Distance.
    private void Place()
    {
        Size = Zoom;
        Position = _focus + Basis.Z * Distance;
        Near = 1;
        Far = Distance * 2 + Zoom * 2;
    }

    private static float Pressed(Key key) => Input.IsKeyPressed(key) ? 1 : 0;
}

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Godot;
using Luminology.Core.Map;
using Luminology.Core.Physics;
using Luminology.Core.Things;
using Luminology.Game.Defense;
using Luminology.Game.Movement;
using Luminology.Game.Optics;
using Luminology.Game.Power;

namespace Luminology.View;

// How each kind of thing looks. A kind with a model shows the model, standing in the middle of
// its tile. A kind without one shows its exact box from the sim, in its own color.
internal static partial class Looks
{
    private static readonly Dictionary<Type, Mesh> ModelsByKind = new()
    {
        [typeof(LaserTower)] = Meshes.LaserTower,
        [typeof(Generator)] = Meshes.Generator,
        [typeof(SolarPanel)] = Meshes.SolarPanel,
        [typeof(PressurePlate)] = Meshes.PressurePlate,
        [typeof(Wall)] = Meshes.Wall,
        [typeof(Reflector)] = Meshes.Reflector,
        [typeof(Walker)] = Meshes.Walker,
    };

    // The model of a kind, or null.
    public static Mesh? ModelOf(Type kind) => ModelsByKind.GetValueOrDefault(kind);

    // A turn around Y that makes -Z face the heading, the way the models face. It needs no
    // angle. The basis is built straight from the heading.
    public static Basis FacingOf(Direction heading)
    {
        var forward = new Vector3(heading.X, 0, heading.Z).Normalized();
        if (!forward.IsFinite() || forward == Vector3.Zero)
        {
            return Basis.Identity;
        }

        var right = new Vector3(-forward.Z, 0, forward.X);
        return new Basis(right, Vector3.Up, -forward);
    }

    // The mesh to draw every world object of a kind with, from the first one that joins.
    public static Mesh MeshOf(WorldObject first)
    {
        if (ModelOf(first.GetType()) is { } model)
        {
            return model;
        }

        var material = new StandardMaterial3D
        {
            AlbedoColor = ColorOf(first.GetType()),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return first.Geometry is Geometry.Pane
            ? new QuadMesh { Material = material }
            : new BoxMesh { Material = material };
    }

    // Where to draw a world object. A model stands on the middle of the floor of the tile and
    // turns to its Facing. The sim turns a box or a pane itself, so it needs no turn here.
    public static Transform3D PlaceOf(WorldObject worldObject)
    {
        var corner = ToGodot(Point.CornerOf(worldObject.Tile));
        if (ModelOf(worldObject.GetType()) is not null)
        {
            return new Transform3D(
                new Basis(Vector3.Up, YawOf(worldObject.Facing)),
                corner + new Vector3(0.5f, 0, 0.5f));
        }

        return worldObject.Geometry switch
        {
            Geometry.Box box => BoxPlace(corner, box),
            Geometry.Pane pane => PanePlace(corner, pane),
            _ => new Transform3D(Basis.Identity, corner),
        };
    }

    // An angle in radians, for Godot.
    public static float YawOf(Angle angle) => angle.Steps * MathF.Tau / Angle.PerTurn;

    // The nearest angle to a yaw in radians.
    public static Angle AngleOf(float yaw) =>
        new((int)MathF.Round(yaw / MathF.Tau * Angle.PerTurn));

    // A point in tiles, the Godot unit.
    public static Vector3 ToGodot(Point point) => new(
        (float)point.X / Point.PerTile,
        (float)point.Y / Point.PerTile,
        (float)point.Z / Point.PerTile);

    // "LaserTower" becomes "Laser Tower".
    public static string NameOf(Type kind) => Words().Replace(kind.Name, " $1");

    // A steady color for each kind of thing, from a hash of its name. string.GetHashCode
    // changes on every run, so this uses its own hash.
    public static Color ColorOf(Type kind)
    {
        uint hash = 2166136261;
        foreach (var letter in kind.Name)
        {
            hash = unchecked((hash ^ letter) * 16777619);
        }

        return Color.FromHsv(hash % 360 / 360f, 0.55f, 0.9f);
    }

    // A unit cube, stretched over the box.
    private static Transform3D BoxPlace(Vector3 corner, Geometry.Box box)
    {
        var low = corner + ToGodot(box.Min);
        var high = corner + ToGodot(box.Max);
        return new Transform3D(Basis.FromScale(high - low), (low + high) / 2);
    }

    // A unit square, turned so that its sides run along the two edges of the panel.
    private static Transform3D PanePlace(Vector3 corner, Geometry.Pane pane)
    {
        var start = corner + ToGodot(pane.Corner);
        var edgeA = ToGodot(pane.EdgeA);
        var edgeB = ToGodot(pane.EdgeB);
        var basis = new Basis(edgeA, edgeB, edgeA.Cross(edgeB).Normalized());
        return new Transform3D(basis, start + (edgeA + edgeB) / 2);
    }

    // A capital letter that follows a small one starts a new word.
    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex Words();
}

using Godot;

namespace Luminology.View;

// The meshes of the 3D models of the game, from View/Models/. Blender makes them with
// Tools/build_models.py, and Godot imports each .glb file. The first use of this class loads
// all of them once.
//
// Each mesh has its materials on its surfaces, so a MultiMesh draws it with them.
public static class Meshes
{
    public static Mesh LaserTower { get; } = Load("laser_tower");

    public static Mesh Generator { get; } = Load("generator");

    public static Mesh SolarPanel { get; } = Load("solar_panel");

    public static Mesh PressurePlate { get; } = Load("pressure_plate");

    public static Mesh Wall { get; } = Load("wall");

    public static Mesh Reflector { get; } = Load("reflector");

    public static Mesh Walker { get; } = Load("walker");

    // Takes the mesh out of an imported scene. A MultiMesh ignores the materials of a
    // MeshInstance3D, so a material there moves onto the surface of the mesh.
    private static Mesh Load(string name)
    {
        var scene = GD.Load<PackedScene>($"res://View/Models/{name}.glb");
        var root = scene.Instantiate();
        var instance = (MeshInstance3D)root.FindChildren("*", nameof(MeshInstance3D))[0];
        var mesh = instance.Mesh;
        for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            var material = instance.GetSurfaceOverrideMaterial(surface);
            if (material is not null)
            {
                mesh.SurfaceSetMaterial(surface, material);
            }
        }

        root.Free();
        return mesh;
    }
}

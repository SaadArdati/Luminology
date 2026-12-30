using Godot;

namespace Luminology.View;

// A SubViewport that renders one mesh once, from the game's isometric angle, on a
// transparent background. Add it to the scene tree, then use Texture in a TextureRect.
//
// It has its own world, so it never shows the game. The light comes from the front left,
// so the sides that face the camera are lit. The camera fits the box of the mesh.
public partial class ModelIcon : SubViewport
{
    private const float Margin = 1.1f;
    private const float CameraDistance = 10;

    private readonly Mesh? _mesh;

    public ModelIcon(Mesh mesh, int size = 96)
    {
        _mesh = mesh;
        Size = new Vector2I(size, size);
    }

    // Godot needs a constructor without arguments. An icon made with it shows nothing.
    public ModelIcon()
    {
    }

    public Texture2D Texture => GetTexture();

    public override void _Ready()
    {
        OwnWorld3D = true;
        TransparentBg = true;
        Msaa3D = Msaa.Msaa4X;
        RenderTargetUpdateMode = UpdateMode.Once;
        if (_mesh is null)
        {
            return;
        }

        AddChild(new WorldEnvironment { Environment = Lighting() });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 10, 0) });
        AddChild(new MeshInstance3D { Mesh = _mesh });
        AddChild(Fit(_mesh.GetAabb()));
    }

    // The sky lights the model and shows in the mirror, but the background stays clear.
    private static Environment Lighting()
    {
        return new Environment
        {
            BackgroundMode = Environment.BGMode.ClearColor,
            Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() },
            AmbientLightSource = Environment.AmbientSource.Sky,
            ReflectedLightSource = Environment.ReflectionSource.Sky,
            TonemapMode = Environment.ToneMapper.Agx,
            GlowEnabled = true,
            GlowHdrThreshold = 1,
        };
    }

    // An orthographic camera at the game's angle. Its view holds every corner of the box.
    private static Camera3D Fit(Aabb box)
    {
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            RotationDegrees = new Vector3(-30, 45, 0),
        };
        var basis = camera.Basis;
        var center = box.GetCenter();
        var halfWidth = 0f;
        var halfHeight = 0f;
        for (var corner = 0; corner < 8; corner++)
        {
            var offset = box.GetEndpoint(corner) - center;
            halfWidth = Mathf.Max(halfWidth, Mathf.Abs(offset.Dot(basis.X)));
            halfHeight = Mathf.Max(halfHeight, Mathf.Abs(offset.Dot(basis.Y)));
        }

        camera.Size = 2 * Mathf.Max(halfWidth, halfHeight) * Margin;
        camera.Position = center + basis.Z * CameraDistance;
        return camera;
    }
}

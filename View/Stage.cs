using Godot;

namespace Luminology.View;

// The sky, the sun, the floor and the camera. Nothing here reads the sim.
public partial class Stage : Node3D
{
    private DirectionalLight3D _sun = null!;

    // Made in _Ready.
    public RtsCamera Camera { get; private set; } = null!;

    public override void _Ready()
    {
        var environment = new Environment
        {
            BackgroundMode = Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() },
            AmbientLightSource = Environment.AmbientSource.Sky,
            TonemapMode = Environment.ToneMapper.Agx,

            // Only light above 1, like the core of a beam, glows. The sunlit ground does not.
            GlowEnabled = true,
            GlowBlendMode = Environment.GlowBlendModeEnum.Screen,
            GlowIntensity = 0.8f,
            GlowBloom = 0,
            GlowHdrThreshold = 1,
            GlowHdrScale = 2,
            GlowNormalized = false,
        };
        environment.SetGlowLevel(1, 0.8f);
        environment.SetGlowLevel(2, 0.6f);
        environment.SetGlowLevel(3, 0.3f);
        AddChild(new WorldEnvironment { Environment = environment });

        // A sun from the left of the screen. The left faces that the camera sees are lit, the
        // right faces are in shade, and shadows fall to the right. The camera is orthographic,
        // so every part of the view is as close to it as any other. One shadow map over the
        // whole view beats splits by distance, and a big soft map keeps the edges crisp.
        RenderingServer.DirectionalShadowAtlasSetSize(8192, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(
            RenderingServer.ShadowQuality.SoftHigh);
        _sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-50, -45, 0),
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowFadeStart = 1,

            // Godot multiplies the depth bias by the depth range of the shadow map, and the
            // range grows as the camera zooms out. At the default bias, a zoomed out view
            // lost the bottom of each shadow. Small shadows came loose from their mobs and
            // shrank to a point. The normal bias grows with the texel size only, and it alone
            // keeps the floor free of shadow acne.
            ShadowBias = 0,
        };
        AddChild(_sun);

        // One tile is one Godot unit. The floor is at the bottom of the tiles at Y 0.
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(2048, 2048) },
            MaterialOverride = Ground(),
        });

        Camera = new RtsCamera(focus: new Vector3(4, 0, 0));
        AddChild(Camera);
    }

    // The shadows cover what the camera sees, no more. Zoomed in, each shadow texel is
    // smaller, so the shadows get sharper.
    public override void _Process(double delta)
    {
        _sun.DirectionalShadowMaxDistance = Camera.Distance + Camera.Zoom * 1.2f;
    }

    // The grid shader in the colors of dry grass and dirt.
    private static ShaderMaterial Ground()
    {
        var ground = new ShaderMaterial { Shader = GD.Load<Shader>("res://View/grid.gdshader") };
        ground.SetShaderParameter("floor_color", new Color(0.30f, 0.33f, 0.19f));
        ground.SetShaderParameter("tile_color", new Color(0.26f, 0.29f, 0.16f));
        ground.SetShaderParameter("chunk_color", new Color(0.40f, 0.38f, 0.24f));
        return ground;
    }
}

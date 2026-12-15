using Godot;

namespace OpenCity.Game;

/// <summary>Small pictures of a model, rendered once in a world of their own (for the build menus).</summary>
public static class Thumbs
{
    /// <summary>A picture of <paramref name="mesh"/>, which is about <paramref name="span"/> metres across with its front on +Z.</summary>
    public static Texture2D Of(Node host, Mesh mesh, float span, Vector2I size) => Of(host, new MeshInstance3D { Mesh = mesh }, span, size);

    public static Texture2D Of(Node host, Node3D model, float span, Vector2I size)
    {
        var vp = new SubViewport
        {
            Size = size,
            OwnWorld3D = true,
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
        };
        host.AddChild(vp);
        vp.AddChild(model);
        var aim = new Vector3(0, span * 0.12f, 0);
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = span * 1.12f, Near = 1, Far = 2000 };
        vp.AddChild(cam);
        cam.LookAtFromPosition(aim + new Vector3(0.75f, 0.8f, 1f).Normalized() * 600, aim, Vector3.Up);
        var sun = new DirectionalLight3D { LightEnergy = 1.25f, ShadowEnabled = true };
        vp.AddChild(sun);
        sun.LookAtFromPosition(new Vector3(-0.6f, 1.2f, 0.9f) * 100, Vector3.Zero, Vector3.Up);
        vp.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.78f, 0.84f, 0.95f),
                AmbientLightEnergy = 0.75f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
        return vp.GetTexture();
    }
}

using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Sun, moon, sky, fog and the global "night" uniform, all driven by the sim calendar.</summary>
public partial class DayNight : Node3D
{
    private DirectionalLight3D _sun = null!, _moon = null!;
    private ProceduralSkyMaterial _sky = null!;
    private Godot.Environment _env = null!;

    public float Night { get; private set; }

    public override void _Ready()
    {
        _sky = new ProceduralSkyMaterial { SunAngleMax = 20, SunCurve = 0.1f };
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.0f,
            TonemapWhite = 6f,
            GlowEnabled = true,
            GlowIntensity = 0.55f,
            GlowBloom = 0.05f,
            GlowHdrThreshold = 1.1f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight,
            FogEnabled = true,
            FogDensity = 0.000035f,
            FogAerialPerspective = 0.1f,
            FogSkyAffect = 0.0f,
            SsaoEnabled = true,
            SsaoRadius = 2.5f,
            SsaoIntensity = 1.6f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.2f,
            AdjustmentContrast = 1.12f,
        };
        AddChild(new WorldEnvironment { Environment = _env });

        _sun = new DirectionalLight3D
        {
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 1500,
            ShadowBlur = 1.5f,
        };
        AddChild(_sun);
        _moon = new DirectionalLight3D { LightColor = new Color(0.55f, 0.65f, 1f), ShadowEnabled = false };
        AddChild(_moon);
        _moon.RotationDegrees = new Vector3(-55, 140, 0);
        ApplyQuality();
        Settings.Changed += ApplyQuality;
    }

    public override void _ExitTree() => Settings.Changed -= ApplyQuality;

    /// <summary>Low drops to a lean renderer; ultra adds full global illumination.</summary>
    private void ApplyQuality()
    {
        var q = Settings.Quality;
        _env.SsaoEnabled = q >= 1;
        _env.SsilEnabled = q >= 2;
        _env.SsilRadius = 6;
        _env.SsilIntensity = 1.2f;
        _env.SdfgiEnabled = q >= 3;
        _env.SdfgiUseOcclusion = true;
        _env.SdfgiCascades = 6;
        _env.SdfgiMinCellSize = 0.8f;
        _env.GlowEnabled = q >= 1;
        _sun.DirectionalShadowMode = q == 0 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Parallel4Splits;
        _sun.ShadowBlur = q >= 2 ? 1.5f : 1f;
        RenderingServer.DirectionalShadowAtlasSetSize(q switch { 0 => 2048, 1 => 4096, _ => 8192 }, true);
        var vp = GetViewport();
        vp.Scaling3DScale = q == 0 ? 0.75f : 1f;
        vp.Msaa3D = q switch { 0 => Viewport.Msaa.Disabled, 1 or 2 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Msaa4X };
    }

    public void Apply(double hourOfDay, float cameraDistance)
    {
        var elev = (float)DayCycle.SunElevationDegrees(hourOfDay);
        Night = DayCycle.NightFactor(hourOfDay);
        RenderingServer.GlobalShaderParameterSet("night", Night);

        var azimuth = (float)((hourOfDay - 12) / 13 * 180) + 25;
        _sun.RotationDegrees = new Vector3(-Mathf.Max(elev, 2), azimuth, 0);
        var dusk = Mathf.Clamp(1 - Mathf.Abs(elev) / 18f, 0, 1);
        var day = Mathf.Clamp(elev / 12f, 0, 1);
        _sun.LightEnergy = day * 1.2f;
        _sun.LightColor = new Color(1, 0.96f, 0.9f).Lerp(new Color(1f, 0.55f, 0.3f), dusk * 0.85f);
        _sun.Visible = elev > -2;
        _sun.DirectionalShadowMaxDistance = Mathf.Clamp(cameraDistance * 3.2f, 250, 2600);
        _moon.LightEnergy = Night * 0.1f;

        var dayTop = new Color(0.30f, 0.52f, 0.86f);
        var dayHorizon = new Color(0.66f, 0.76f, 0.86f);
        var duskTop = new Color(0.28f, 0.30f, 0.55f);
        var duskHorizon = new Color(1.0f, 0.55f, 0.32f);
        var nightTop = new Color(0.02f, 0.025f, 0.06f);
        var nightHorizon = new Color(0.10f, 0.08f, 0.12f);

        var top = dayTop.Lerp(duskTop, dusk).Lerp(nightTop, Night);
        var hor = dayHorizon.Lerp(duskHorizon, dusk).Lerp(nightHorizon, Night);
        _sky.SkyTopColor = top;
        _sky.SkyHorizonColor = hor;
        _sky.GroundHorizonColor = hor;
        _sky.GroundBottomColor = top * 0.5f;
        _env.AmbientLightEnergy = Mathf.Lerp(0.65f, 0.4f, Night);
        _env.FogLightColor = hor;
        _env.TonemapExposure = Mathf.Lerp(1.0f, 1.25f, Night);
    }
}

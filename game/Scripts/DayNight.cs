using System;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>Sun, moon, sky, fog and the global "night" uniform, all driven by the sim calendar.</summary>
public partial class DayNight : Node3D
{
    private DirectionalLight3D _sun = null!, _moon = null!;
    private ShaderMaterial _sky = null!;
    private Godot.Environment _env = null!;

    public float Night { get; private set; }
    private double _hour = 12;
    private int _settle;

    public override void _Ready()
    {
        _sky = new ShaderMaterial { Shader = new Shader { Code = Shaders.Sky } };
        _sky.SetShaderParameter("panorama", GD.Load<Texture2D>("res://assets/sky.hdr"));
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
            GlowBloom = 0.08f,
            GlowHdrThreshold = 1.1f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Softlight,
            FogEnabled = true,
            FogDensity = 0.000035f,
            FogAerialPerspective = 0.0f,
            FogSkyAffect = 0.0f,
            SsaoEnabled = true,
            SsaoRadius = 3f,
            SsaoIntensity = 2.2f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.3f,
            AdjustmentContrast = Contrast,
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
        if (Web.On) (_env.AdjustmentEnabled, _env.AdjustmentSaturation) = (true, WebSaturation);
        ApplyQuality();
        Settings.Changed += ApplyQuality;
    }

    /// <summary>A browser's renderer has no light thrown back between buildings, and shows colours stronger.</summary>
    private const float WebAmbient = 3f, WebSaturation = 0.8f;

    /// <summary>
    /// By day a browser lights what the sun misses evenly instead of by the sky, which leaves walls against the sun black.
    /// </summary>
    private const float WebFill = 1f, WebContrast = 1.08f, Contrast = 1.16f;
    private static readonly Color WebFillColor = new(0.6f, 0.68f, 0.85f);

    public override void _ExitTree() => Settings.Changed -= ApplyQuality;

    /// <summary>How much of a phone's resolution the city is drawn at; the interface keeps all of it.</summary>
    private const float PhoneScale = 0.5f;

    /// <summary>Low drops to a lean renderer; high adds full global illumination.</summary>
    private void ApplyQuality()
    {
        var q = Settings.Quality;
        _env.SsaoEnabled = q >= 1;
        _env.SsilEnabled = q >= 2;
        _env.SsilRadius = 6;
        _env.SsilIntensity = 1.2f;
        _env.SdfgiEnabled = q >= 2;
        _env.SdfgiUseOcclusion = true;
        _env.SdfgiCascades = 6;
        _env.SdfgiMinCellSize = 0.8f;
        _env.GlowEnabled = q >= 1;
        _sun.DirectionalShadowMode = q == 0 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Parallel4Splits;
        _sun.ShadowBlur = q >= 2 ? 1.5f : 1f;
        RenderingServer.DirectionalShadowAtlasSetSize(q switch { 0 => 2048, 1 => 4096, _ => 8192 }, true);
        var vp = GetViewport();
        vp.Scaling3DScale = TouchMode.On ? PhoneScale : q == 0 ? 0.75f : 1f;
        vp.Msaa3D = q switch { 0 => Viewport.Msaa.Disabled, 1 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Msaa4X };
    }

    /// <param name="pale">How far the city is into its domain-map look: near-white surfaces need much less light to keep their shape.</param>
    public void Apply(double hourOfDay, float cameraDistance, float pale = 0)
    {
        var elev = (float)DayCycle.SunElevationDegrees(hourOfDay);
        Night = DayCycle.NightFactor(hourOfDay);
        // the light the sky gives is worked out a bit per frame, and after a leap to another hour that would take seconds to show
        if (Math.Abs(hourOfDay - _hour) > 0.02) _settle = 20;
        _hour = hourOfDay;
        var mode = _settle > 0 ? Sky.ProcessModeEnum.Realtime : Sky.ProcessModeEnum.Automatic;
        if (_env.Sky.ProcessMode != mode) _env.Sky.ProcessMode = mode;
        _settle = Math.Max(0, _settle - 1);
        RenderingServer.GlobalShaderParameterSet("night", Night);
        // counted from noon to noon, so an evening and the small hours after it are one stretch
        RenderingServer.GlobalShaderParameterSet("clock", (float)(hourOfDay < 12 ? hourOfDay + 24 : hourOfDay));

        var azimuth = (float)((hourOfDay - 12) / 13 * 180) + 25;
        _sun.RotationDegrees = new Vector3(-Mathf.Max(elev, 2), azimuth, 0);
        var dusk = Mathf.Clamp(1 - Mathf.Abs(elev) / 18f, 0, 1);
        var day = Mathf.Clamp(elev / 12f, 0, 1);
        _sun.LightEnergy = day * Mathf.Lerp(1.8f, 1.05f, pale);
        _sun.LightColor = new Color(1, 0.95f, 0.86f).Lerp(new Color(1f, 0.55f, 0.3f), dusk * 0.85f);
        _sun.Visible = elev > -2;
        _sun.DirectionalShadowMaxDistance = Mathf.Clamp(cameraDistance * 3.2f, 250, 2600);
        // brighter nights are the moon's and the sky's doing: lamps and windows keep their own light and do not burn out.
        // global illumination does without most of the sky's share, so there the moon does more
        var lit = Settings.NightLight * Night;
        _moon.LightEnergy = Night * 0.1f + lit * (Settings.Quality == 2 ? 0.75f : 0.45f);

        var dayTop = new Color(0.30f, 0.52f, 0.86f);
        var dayHorizon = new Color(0.66f, 0.76f, 0.86f);
        var duskTop = new Color(0.28f, 0.30f, 0.55f);
        var duskHorizon = new Color(1.0f, 0.55f, 0.32f);
        var nightTop = new Color(0.02f, 0.025f, 0.06f);
        var nightHorizon = new Color(0.10f, 0.08f, 0.12f);

        var top = dayTop.Lerp(duskTop, dusk).Lerp(nightTop, Night);
        var hor = dayHorizon.Lerp(duskHorizon, dusk).Lerp(nightHorizon, Night);
        _sky.SetShaderParameter("tint", Colors.White.Lerp(new Color(1f, 0.6f, 0.42f), dusk * 0.9f));
        _sky.SetShaderParameter("energy", Mathf.Lerp(1f, 0.45f, dusk));
        _sky.SetShaderParameter("night_mix", Night);
        _sky.SetShaderParameter("night_top", new Vector3(nightTop.R, nightTop.G, nightTop.B));
        _sky.SetShaderParameter("night_horizon", new Vector3(nightHorizon.R, nightHorizon.G, nightHorizon.B));
        // low daytime ambient keeps shadow sides readable: the city should look lit, not flat
        _env.AmbientLightEnergy = (Mathf.Lerp(0.22f, 0.4f, Night) + 0.35f * lit) * (Web.On ? WebAmbient : 1);
        _env.AmbientLightSkyContribution = 1 - 0.4f * lit;
        _env.AmbientLightColor = new Color(0.45f, 0.55f, 0.8f);
        if (Web.On)
        {
            var fill = (1 - Night) * (1 - pale);
            _env.AmbientLightEnergy = Mathf.Lerp(_env.AmbientLightEnergy, WebFill, fill);
            _env.AmbientLightSkyContribution = Mathf.Lerp(_env.AmbientLightSkyContribution, 0, fill);
            _env.AmbientLightColor = _env.AmbientLightColor.Lerp(WebFillColor, fill);
            _env.AdjustmentContrast = Mathf.Lerp(Contrast, WebContrast, fill);
        }
        _env.FogLightColor = hor.Darkened(0.25f);
        _env.TonemapExposure = Mathf.Lerp(0.85f, 1.25f, Night) * Mathf.Lerp(1f, 0.86f, pale);
    }
}

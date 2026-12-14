using System;
using Godot;

namespace OpenCity.Game;

/// <summary>Player preferences kept in user://settings.cfg; missing or broken values fall back to defaults.</summary>
public static class Settings
{
    private const string FilePath = "user://settings.cfg";
    public const float PanMin = 0.1f, PanMax = 2f, PanDefault = 0.5f;
    public const int QualityDefault = 2;

    public static float PanSensitivity { get; private set; } = PanDefault;
    /// <summary>0 low, 1 medium, 2 high, 3 ultra.</summary>
    public static int Quality { get; private set; } = QualityDefault;

    public static event Action? Changed;

    public static void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) != Error.Ok) return;
        var pan = cfg.GetValue("input", "pan", PanDefault);
        var q = cfg.GetValue("video", "quality", QualityDefault);
        PanSensitivity = pan.VariantType is Variant.Type.Float or Variant.Type.Int ? Mathf.Clamp((float)pan.AsDouble(), PanMin, PanMax) : PanDefault;
        Quality = q.VariantType is Variant.Type.Int or Variant.Type.Float ? Mathf.Clamp((int)q.AsDouble(), 0, 3) : QualityDefault;
    }

    public static void SetPan(float v)
    {
        PanSensitivity = Mathf.Clamp(v, PanMin, PanMax);
        Save();
    }

    public static void SetQuality(int q)
    {
        Quality = Mathf.Clamp(q, 0, 3);
        Save();
    }

    private static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("input", "pan", PanSensitivity);
        cfg.SetValue("video", "quality", Quality);
        cfg.Save(FilePath);
        Changed?.Invoke();
    }
}

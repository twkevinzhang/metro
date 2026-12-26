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

    public const float VolumeDefault = 0.7f;
    /// <summary>Master sound volume, 0 (off) to 1.</summary>
    public static float Volume { get; private set; } = VolumeDefault;
    /// <summary>Silent whatever the volume is; the slider keeps its place for when the sound comes back.</summary>
    public static bool Muted { get; private set; }
    /// <summary>What is to be heard: the volume, or nothing.</summary>
    public static float Loudness => Muted ? 0 : Volume;

    /// <summary>0 Taiwanese Mandarin, 1 English; a fresh install follows the system language.</summary>
    public static int Language { get; private set; } = OS.GetLocale().StartsWith("zh") ? 0 : 1;

    /// <summary>The clock can be clicked to jump ahead in time.</summary>
    public static bool TimeJump { get; private set; }

    /// <summary>Junctions keep to fixed traffic lights, which are drawn; off, they give green to whoever waits and show no lights.</summary>
    public static bool Signals { get; private set; } = true;

    /// <summary>A station or bus stop goes on a line as it is built.</summary>
    public static bool AutoLink { get; private set; } = true;

    /// <summary>Derelict buildings that are past saving come down by themselves.</summary>
    public static bool ClearDerelicts { get; private set; }

    /// <summary>The city is saved by itself at midnight and before it is left.</summary>
    public static bool Autosave { get; private set; } = true;

    /// <summary>The frame rate is shown at the top right.</summary>
    public static bool ShowFps { get; private set; }

    /// <summary>How much brighter the night is than it would be, 0 (not at all) to 1; days stay the same.</summary>
    public static float NightLight { get; private set; }

    public static event Action? Changed;

    public static void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) != Error.Ok) return;
        var pan = cfg.GetValue("input", "pan", PanDefault);
        var q = cfg.GetValue("video", "quality", QualityDefault);
        var vol = cfg.GetValue("audio", "volume", VolumeDefault);
        var lang = cfg.GetValue("ui", "language", Language);
        if (lang.VariantType == Variant.Type.Int) Language = Mathf.Clamp(lang.AsInt32(), 0, 1);
        var jump = cfg.GetValue("game", "time_jump", false);
        TimeJump = jump.VariantType == Variant.Type.Bool && jump.AsBool();
        var signals = cfg.GetValue("game", "signals", true);
        Signals = signals.VariantType != Variant.Type.Bool || signals.AsBool();
        var link = cfg.GetValue("game", "auto_link", true);
        AutoLink = link.VariantType != Variant.Type.Bool || link.AsBool();
        var clear = cfg.GetValue("game", "clear_derelicts", false);
        ClearDerelicts = clear.VariantType == Variant.Type.Bool && clear.AsBool();
        var autosave = cfg.GetValue("game", "autosave", true);
        Autosave = autosave.VariantType != Variant.Type.Bool || autosave.AsBool();
        var fps = cfg.GetValue("video", "fps", false);
        ShowFps = fps.VariantType == Variant.Type.Bool && fps.AsBool();
        var night = cfg.GetValue("video", "night_light", 0f);
        NightLight = night.VariantType is Variant.Type.Float or Variant.Type.Int ? Mathf.Clamp((float)night.AsDouble(), 0, 1) : 0;
        var muted = cfg.GetValue("audio", "muted", false);
        Muted = muted.VariantType == Variant.Type.Bool && muted.AsBool();
        Volume = vol.VariantType is Variant.Type.Float or Variant.Type.Int ? Mathf.Clamp((float)vol.AsDouble(), 0, 1) : VolumeDefault;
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

    public static void SetVolume(float v)
    {
        Volume = Mathf.Clamp(v, 0, 1);
        Save();
    }

    public static void SetNightLight(float v)
    {
        NightLight = Mathf.Clamp(v, 0, 1);
        Save();
    }

    public static void SetMuted(bool on)
    {
        Muted = on;
        Save();
    }

    public static void SetTimeJump(bool on)
    {
        TimeJump = on;
        Save();
    }

    public static void SetSignals(bool on)
    {
        Signals = on;
        Save();
    }

    public static void SetAutoLink(bool on)
    {
        AutoLink = on;
        Save();
    }

    public static void SetClearDerelicts(bool on)
    {
        ClearDerelicts = on;
        Save();
    }

    public static void SetAutosave(bool on)
    {
        Autosave = on;
        Save();
    }

    public static void SetShowFps(bool on)
    {
        ShowFps = on;
        Save();
    }

    public static void SetLanguage(int l)
    {
        Language = Mathf.Clamp(l, 0, 1);
        Save();
    }

    private static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("input", "pan", PanSensitivity);
        cfg.SetValue("video", "quality", Quality);
        cfg.SetValue("video", "fps", ShowFps);
        cfg.SetValue("video", "night_light", NightLight);
        cfg.SetValue("audio", "volume", Volume);
        cfg.SetValue("audio", "muted", Muted);
        cfg.SetValue("ui", "language", Language);
        cfg.SetValue("game", "time_jump", TimeJump);
        cfg.SetValue("game", "signals", Signals);
        cfg.SetValue("game", "auto_link", AutoLink);
        cfg.SetValue("game", "clear_derelicts", ClearDerelicts);
        cfg.SetValue("game", "autosave", Autosave);
        cfg.Save(FilePath);
        Changed?.Invoke();
    }
}

using System.IO.Compression;

namespace OpenCity.Sim;

/// <summary>The cities on the start screen. Both were played from an empty map by the commands and the money a player has; tools/bench plays them again.</summary>
public enum DemoSize
{
    /// <summary>A factory town on a Friday morning: the works that went up overnight will jam its only way in from Saturday on.</summary>
    Small,
    /// <summary>A city with every kind of industry, up to headquarters, whose streets keep moving.</summary>
    Large,
}

public static class DemoSave
{
    public static SimWorld Load(DemoSize size)
    {
        var name = size == DemoSize.Small ? "small.city.gz" : "large.city.gz";
        using var packed = typeof(DemoSave).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var save = new GZipStream(packed, CompressionMode.Decompress);
        return SaveGame.Load(save);
    }
}

using System.IO.Compression;

namespace OpenCity.Sim;

/// <summary>The cities on the start screen. All were played from an empty map by the commands and the money a player has; tools/bench plays them again.</summary>
public enum DemoSize
{
    /// <summary>A factory town on a Saturday morning: the works that went up on Thursday night have grown, and from Sunday on their staff from out of town jam its streets.</summary>
    Small,
    /// <summary>A city with every kind of industry, up to headquarters, that put all it had into roads: no bus and no metro.</summary>
    Roads,
    /// <summary>The same city, by a player who built buses and metro lines in place of more ways in.</summary>
    Transit,
}

public static class DemoSave
{
    public static SimWorld Load(DemoSize size)
    {
        var name = size switch { DemoSize.Small => "small.city.gz", DemoSize.Roads => "roads.city.gz", _ => "transit.city.gz" };
        using var packed = typeof(DemoSave).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var save = new GZipStream(packed, CompressionMode.Decompress);
        return SaveGame.Load(save);
    }
}

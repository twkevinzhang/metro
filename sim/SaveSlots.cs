using System.Globalization;
using System.Text.Json;

namespace OpenCity.Sim;

/// <summary>Many saves in one folder: each is a city file, a small summary for the list and an optional picture.
/// The summary is written last, so a save cut short never shows up.</summary>
public sealed class SaveSlots(string dir)
{
    public sealed record Slot(string Id, DateTime SavedAt, int Day, int Population, long Money)
    {
        public string? Thumbnail { get; init; }
        /// <summary>Made by the game, not by the player.</summary>
        public bool Auto { get; init; }
    }

    private sealed record Meta(DateTime SavedAt, int Day, int Population, long Money, bool Auto = false);

    /// <summary>A city as it was at one moment. Taking it is quick and needs the world to hold still; writing it does not.</summary>
    public sealed class Snapshot
    {
        internal readonly SaveGame.Data City;
        internal readonly int Day, Population;

        public Snapshot(SimWorld w) => (City, Day, Population) = (SaveGame.Capture(w), w.Clock.Day + 1, w.Population);
    }

    /// <summary>How many saves the game keeps of its own.</summary>
    public const int AutosKept = 3;

    private readonly Lock _writing = new();

    private string CityPath(string id) => Path.Combine(dir, id + ".json");
    private string MetaPath(string id) => Path.Combine(dir, id + ".meta");
    private string PicturePath(string id) => Path.Combine(dir, id + ".png");

    /// <summary>Newest first.</summary>
    public List<Slot> List()
    {
        var list = new List<Slot>();
        if (!Directory.Exists(dir)) return list;
        foreach (var metaFile in Directory.EnumerateFiles(dir, "*.meta"))
        {
            var id = Path.GetFileNameWithoutExtension(metaFile);
            if (!File.Exists(CityPath(id))) continue;
            Meta? m;
            try { m = JsonSerializer.Deserialize<Meta>(File.ReadAllText(metaFile)); }
            catch (JsonException) { continue; }
            if (m is null) continue;
            list.Add(new Slot(id, m.SavedAt, m.Day, m.Population, m.Money) { Thumbnail = File.Exists(PicturePath(id)) ? PicturePath(id) : null, Auto = m.Auto });
        }
        list.Sort((a, b) => b.SavedAt != a.SavedAt ? b.SavedAt.CompareTo(a.SavedAt) : string.CompareOrdinal(b.Id, a.Id));
        return list;
    }

    /// <summary>Writes <paramref name="w"/> as a new save; the caller holds the world still while this runs.</summary>
    public Slot Add(SimWorld w, DateTime now, byte[]? picture = null) => Write(new(w), now, picture, auto: false);

    /// <summary>Writes a save of the game's own, from any thread, and then drops the oldest of those beyond <see cref="AutosKept"/>. The player's saves are left alone.</summary>
    public Slot AddAuto(Snapshot city, DateTime now, byte[]? picture = null)
    {
        lock (_writing)
        {
            var slot = Write(city, now, picture, auto: true);
            foreach (var old in List().Where(s => s.Auto && s.Id != slot.Id).Skip(AutosKept - 1)) Delete(old.Id);
            return slot;
        }
    }

    private Slot Write(Snapshot city, DateTime now, byte[]? picture, bool auto)
    {
        lock (_writing)
        {
            Directory.CreateDirectory(dir);
            var id = NewId(now);
            try
            {
                using (var f = File.Create(CityPath(id))) SaveGame.Save(city.City, f);
                if (picture is not null) File.WriteAllBytes(PicturePath(id), picture);
                var meta = new Meta(now, city.Day, city.Population, city.City.Money, auto);
                File.WriteAllText(MetaPath(id), JsonSerializer.Serialize(meta));
                return new Slot(id, meta.SavedAt, meta.Day, meta.Population, meta.Money) { Thumbnail = picture is null ? null : PicturePath(id), Auto = auto };
            }
            catch
            {
                // a full disk: half a save is of no use to anybody
                Delete(id);
                throw;
            }
        }
    }

    public SimWorld Load(string id)
    {
        using var f = File.OpenRead(CityPath(id));
        return SaveGame.Load(f);
    }

    public void Delete(string id)
    {
        File.Delete(MetaPath(id));
        File.Delete(CityPath(id));
        File.Delete(PicturePath(id));
    }

    /// <summary>The single save from before there were many joins the list, keeping the time it was made; a file that does not read stays where it is.</summary>
    public void Adopt(string oldPath)
    {
        if (!File.Exists(oldPath)) return;
        SimWorld w;
        try
        {
            using var f = File.OpenRead(oldPath);
            w = SaveGame.Load(f);
        }
        catch (Exception) { return; }
        Directory.CreateDirectory(dir);
        var at = File.GetLastWriteTime(oldPath);
        var id = NewId(at);
        File.Move(oldPath, CityPath(id));
        File.WriteAllText(MetaPath(id), JsonSerializer.Serialize(new Meta(at, w.Clock.Day + 1, w.Population, w.Budget.Money)));
    }

    private string NewId(DateTime at)
    {
        var id = at.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var n = 1;
        var unique = id;
        while (File.Exists(CityPath(unique)) || File.Exists(MetaPath(unique))) unique = $"{id}-{++n}";
        return unique;
    }
}

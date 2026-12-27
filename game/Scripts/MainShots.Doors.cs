using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using OpenCity.Sim;

namespace OpenCity.Game;

public partial class Main
{
    /// <summary>
    /// Buildings with a street on one, two, three and four sides and one with the highway behind it, each from the front and from the
    /// back, by day and by night (<c>--doors=folder</c>); and the dead end at (42, 77) of a saved city, with <c>--save=file</c>.
    /// </summary>
    private async Task DoorShots(string dir)
    {
        Directory.CreateDirectory(dir);
        DisplayServer.WindowSetSize(new Vector2I(960, 640));
        _hud.HideStart();
        _hud.Visible = false;
        var sites = new System.Collections.Generic.List<(string Name, Int2 At, int Size)>();
        var field = SimWorld.CreateEmpty(1);
        field.Budget.Money += 100_000_000;
        var build = typeof(SimWorld).GetMethod("Build", BindingFlags.NonPublic | BindingFlags.Instance, [typeof(Int2)])!;
        var kinds = new System.Collections.Generic.List<(string Name, ZoneType Zone, IndustryKind Industry, int Level, int Design, int Designs, BuildingKind Kind)>();
        for (var i = 0; i < ZonedLot.MallDesigns; i++) kinds.Add(($"mall{i}", ZoneType.Commercial, IndustryKind.None, 2, i, ZonedLot.MallDesigns, BuildingKind.Zoned));
        foreach (var i in new[] { 2, 4 }) kinds.Add(($"flats{i}", ZoneType.Residential, IndustryKind.None, 2, i, 5, BuildingKind.Zoned));
        foreach (var i in new[] { 0, 3 }) kinds.Add(($"tower{i}", ZoneType.Residential, IndustryKind.None, 3, i, 4, BuildingKind.Zoned));
        for (var i = 0; i < 3; i++) kinds.Add(($"shop{i}", ZoneType.Commercial, IndustryKind.None, 1, i, 3, BuildingKind.Zoned));
        kinds.Add(("house", ZoneType.Residential, IndustryKind.None, 1, 0, 1, BuildingKind.Zoned));
        foreach (var industry in new[] { IndustryKind.Manufacturing, IndustryKind.Logistics, IndustryKind.Electronics, IndustryKind.Headquarters })
            for (var level = 1; level <= 3; level++) kinds.Add(($"{industry}{level}", ZoneType.Industrial, industry, level, 0, 1, BuildingKind.Zoned));
        foreach (var kind in Enum.GetValues<BuildingKind>())
            if (kind != BuildingKind.Zoned) kinds.Add(($"{kind}", ZoneType.None, IndustryKind.None, 1, 0, 1, kind));
        kinds.RemoveAll(k => _only.Length > 0 && !Array.Exists(_only.Split(','), k.Name.StartsWith));
        for (var row = 0; row < kinds.Count; row++)
        for (var n = 0; n < 5; n++)
        {
            var k = kinds[row];
            var size = Specs.Size(k.Kind);
            var at = new Int2(20 + n * 12, k.Kind == BuildingKind.MetroPortal ? 0 : 14 + row * 10);
            int x0 = at.X - 1, y0 = at.Y - 1, x1 = at.X + size, y1 = at.Y + size;
            field.PlaceRoad(new(x0 - 2, y1), new(x1 + 2, y1), (byte)(n == 2 ? 4 : 2));
            if (n is 1 or 2 or 3) field.PlaceRoad(new(x1, y0 - 2), new(x1, y1 + 2), 2);
            if (y0 >= 0 && n is (2 or 3)) field.PlaceRoad(new(x0 - 2, y0), new(x1 + 2, y0), 2);
            if (n == 3) field.PlaceRoad(new(x0, y0 - 2), new(x0, y1 + 2), 2);
            if (y0 >= 0 && n == 4)
            {
                field.PlaceRoad(new(x0 - 2, y0), new(x1 + 2, y0), 4);
                for (var x = x0 - 2; x <= x1 + 2; x++) field.Roads.Highway[Grid.Index(x, y0)] = true;
            }
            if (k.Kind == BuildingKind.Zoned)
            {
                if (k.Industry != IndustryKind.None) field.PaintIndustry(at, at, k.Industry);
                else field.PaintZone(at, at, k.Zone, false);
                var b = (Building)build.Invoke(field, [at])!;
                var seed = 40 + n * 60;
                while ((int)(BuildingRenderer.Rand(seed, 17) * k.Designs) != k.Design) seed++;
                (b.Level, b.Powered, b.Watered) = ((byte)(k.Name.StartsWith("mall") ? 2 + n % 2 : k.Level), true, true);
                typeof(Building).GetField("Seed")!.SetValue(b, seed);
            }
            else if (!(k.Kind == BuildingKind.MetroStation ? field.PlaceStation(at) : field.PlaceUtility(at, k.Kind))) GD.Print($"DOORS {k.Name} {n}: not built");
            sites.Add(($"{k.Name}-{n}", at, size));
        }
        if (_only.StartsWith("ends")) Ends(field, sites, build);
        Host.Replace(field);
        SetSpeed(GameSpeed.Paused);
        _scenery.Visible = false;
        await Wait(1);
        foreach (var (tag, hour) in new[] { ("day", 11.0), ("night", 20.0) })
        {
            if (Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--time=")) is { } time && !time.EndsWith(tag)) continue;
            JumpToHour(hour);
            await Wait(1);
            foreach (var (name, at, size) in sites)
            {
                foreach (var (side, yaw) in new[] { ("front", 30), ("back", 210) })
                {
                    var tall = name.StartsWith("tower") || name.StartsWith("flats");
                    (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (new Vector3((at.X + size / 2f) * 24, 4, (at.Y + size / 2f) * 24), name.StartsWith("ends") ? 58 : size == 3 ? 140 : size == 2 ? 105 : name.StartsWith("tower") || name.StartsWith("Headquarters3") ? 120 : tall ? 85 : 80, Mathf.DegToRad(32), Mathf.DegToRad(yaw));
                    await Wait(side == "front" ? 0.9 : 0.6);
                    Snap(dir, $"{name}-{side}-{tag}");
                }
            }
        }
        _scenery.Visible = true;
        if (Array.Find(OS.GetCmdlineUserArgs(), a => a.StartsWith("--save=")) is { } save)
        {
            using (var file = File.OpenRead(save["--save=".Length..])) Host.Replace(SaveGame.Load(file));
            SetSpeed(GameSpeed.Paused);
            foreach (var (tag, hour) in new[] { ("day", 11.0), ("night", 20.0) })
            {
                JumpToHour(hour);
                foreach (var yaw in new[] { 0, 90, 180, 270 })
                {
                    (Rig.Target, Rig.Distance, Rig.Pitch, Rig.Yaw) = (new Vector3(42.7f * 24, 0, 77.5f * 24), 95, Mathf.DegToRad(42), Mathf.DegToRad(yaw + 20));
                    await Wait(1);
                    Snap(dir, $"save-{yaw}-{tag}");
                }
            }
        }
        GetTree().Quit();
    }

    /// <summary>
    /// Dead ends: one in each style with empty land and with buildings around, of two and of four lanes, and one with a style of its
    /// own on each side.
    /// </summary>
    private static void Ends(SimWorld field, System.Collections.Generic.List<(string, Int2, int)> sites, MethodInfo build)
    {
        (string Name, ZoneType Zone, bool Low, IndustryKind Industry)[] styles =
        [
            ("homes", ZoneType.Residential, false, IndustryKind.None), ("shops", ZoneType.Commercial, true, IndustryKind.None), ("high", ZoneType.Commercial, false, IndustryKind.None),
            ("works", ZoneType.Industrial, false, IndustryKind.Manufacturing), ("depots", ZoneType.Industrial, false, IndustryKind.Logistics),
            ("labs", ZoneType.Industrial, false, IndustryKind.Electronics), ("offices", ZoneType.Industrial, false, IndustryKind.Headquarters),
        ];
        for (var row = 0; row < 8; row++)
        for (var n = 0; n < 4; n++)
        {
            var at = new Int2(20 + n * 12, 14 + row * 10);
            field.PlaceRoad(new(at.X, at.Y + 4), at, (byte)(n == 2 ? 4 : 2));
            // nothing built; a building straight ahead; four lanes; zoned on the right alone
            foreach (var (k, d) in new[] { Dir4.N, Dir4.E, Dir4.W }.Select((d, k) => (k, d)))
            {
                if (n == 3 && d != Dir4.E) continue;
                var s = styles[row < 7 ? row : (k * 2 + n) % 7];
                var c = at + Dirs.Offsets[(int)d];
                if (s.Industry != IndustryKind.None) field.PaintIndustry(c, c, s.Industry);
                else field.PaintZone(c, c, s.Zone, s.Low);
                if (n == 1 && d == Dir4.N && build.Invoke(field, [c]) is Building b) (b.Powered, b.Watered) = (true, true);
            }
            sites.Add(($"ends{(row < 7 ? styles[row].Name : "mixed")}-{n}", at, 1));
        }
    }
}
